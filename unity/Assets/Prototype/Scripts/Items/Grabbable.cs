using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace TownProto
{
    /// <summary>能被锅打到的东西。服务器上调用。</summary>
    public interface IPanHittable
    {
        SurfaceKind Surface { get; }
        void ServerOnPanHit(Vector3 point, Vector3 direction, NetworkConnection attacker);
    }

    /// <summary>
    /// 所有能 E 拿起来的东西的基类。
    ///
    /// 联网规则（刻意保持简单）：
    /// - 没人拿时：服务器模拟物理，客户端只跟随位置（刚体设为 kinematic）。
    /// - 有人拿时：服务器把所有权交给拿的人，由他本机每帧把东西摆到手上，NetworkTransform 同步给别人。
    /// - 松手时：拿的人把位置、朝向、速度发给服务器，服务器收回所有权并继续模拟。
    /// 这样同一时刻每件东西只有一个人说了算，两个人同时抢最后一桶水，服务器先收到谁的就给谁。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Grabbable : NetworkBehaviour, IPanHittable
    {
        public static readonly List<Grabbable> All = new List<Grabbable>();

        [Header("物件")]
        [Tooltip("准星提示里显示的名字")] public string displayName = "东西";
        [Tooltip("大件占双手，不能挂腰上，切换前必须先放下")] public bool twoHanded;
        [Tooltip("长按右键能不能扔")] public bool throwable = true;
        [Tooltip("左键做什么，显示在准星提示里")] public string useHint = "";
        [Tooltip("被锅敲到时是什么声")] public SurfaceKind surface = SurfaceKind.Metal;

        [Header("拿在手上的姿势（相对手的锚点）")]
        public Vector3 holdOffset;
        public Vector3 holdEuler;

        readonly SyncVar<int> _holderId = new SyncVar<int>(-1);

        public int HolderId => _holderId.Value;
        public bool IsHeld => _holderId.Value >= 0;
        public bool IsSmall => !twoHanded;
        public SurfaceKind Surface => surface;

        protected Rigidbody Rb;
        Collider[] _colliders;
        Renderer[] _renderers;

        protected virtual void Awake()
        {
            Rb = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _renderers = GetComponentsInChildren<Renderer>(true);
            _holderId.OnChange += OnHolderChanged;
        }

        protected virtual void OnEnable() => All.Add(this);
        protected virtual void OnDisable() => All.Remove(this);

        public override void OnStartServer()
        {
            base.OnStartServer();
            ApplyPhysicsState();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyPhysicsState();
        }

        void OnHolderChanged(int prev, int next, bool asServer) => ApplyPhysicsState();

        /// <summary>只有服务器、且没人拿时才真正模拟物理；拿在手上时关掉碰撞，免得挡住自己。</summary>
        protected void ApplyPhysicsState()
        {
            bool held = IsHeld;
            for (int i = 0; i < _colliders.Length; i++)
                if (_colliders[i] != null) _colliders[i].enabled = !held;

            bool simulate = IsServerInitialized && !held;
            Rb.isKinematic = !simulate;
            Rb.interpolation = simulate ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
        }

        /// <summary>用渲染包围盒估算东西底部到中心的高度，放到表面上时用。</summary>
        public float HalfHeight
        {
            get
            {
                if (_renderers == null || _renderers.Length == 0) return 0.25f;
                Bounds b = _renderers[0].bounds;
                for (int i = 1; i < _renderers.Length; i++) b.Encapsulate(_renderers[i].bounds);
                return b.extents.y;
            }
        }

        public Bounds RenderBounds
        {
            get
            {
                if (_renderers == null || _renderers.Length == 0) return new Bounds(transform.position, Vector3.one * 0.3f);
                Bounds b = _renderers[0].bounds;
                for (int i = 1; i < _renderers.Length; i++) b.Encapsulate(_renderers[i].bounds);
                return b;
            }
        }

        // ───────────── 服务器 ─────────────

        public bool ServerTryPickup(NetworkConnection conn)
        {
            if (!IsServerInitialized || IsHeld || conn == null || !conn.IsValid) return false;
            if (!Rb.isKinematic)
            {
                Rb.linearVelocity = Vector3.zero;
                Rb.angularVelocity = Vector3.zero;
            }
            _holderId.Value = conn.ClientId;
            GiveOwnership(conn);
            ApplyPhysicsState();
            return true;
        }

        public void ServerRelease(Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            if (!IsServerInitialized) return;
            _holderId.Value = -1;
            RemoveOwnership();
            transform.SetPositionAndRotation(position, rotation);
            ApplyPhysicsState();
            Rb.position = position;
            Rb.rotation = rotation;
            Rb.linearVelocity = velocity;
            Rb.angularVelocity = velocity.sqrMagnitude > 4f ? Random.insideUnitSphere * 3f : Vector3.zero;
            OnServerReleased();
        }

        protected virtual void OnServerReleased() { }

        public void ServerKick(Vector3 impulse)
        {
            if (!IsServerInitialized || IsHeld || Rb.isKinematic) return;
            Rb.AddForce(impulse, ForceMode.Impulse);
        }

        public virtual bool Kickable => Rb != null && Rb.mass < 3f;

        public virtual void ServerOnPanHit(Vector3 point, Vector3 direction, NetworkConnection attacker)
        {
            if (IsHeld || Rb.isKinematic) return;
            Rb.AddForceAtPosition(direction.normalized * ProtoTuning.I.panHitImpulse, point, ForceMode.Impulse);
        }

        /// <summary>在服务器上发出一声：丧尸听见，所有人听见并看到一圈。</summary>
        protected void ServerEmit(ProtoSound sound, Vector3 position, float noiseRadius, SurfaceKind ringKind)
        {
            if (!IsServerInitialized) return;
            if (noiseRadius > 0f) NoiseBus.Emit(position, noiseRadius);
            ObserversSound((byte)sound, position, noiseRadius, (byte)ringKind);
        }

        [ObserversRpc]
        protected void ObserversSound(byte sound, Vector3 position, float ringRadius, byte ringKind)
        {
            ProtoAudio.PlayAt((ProtoSound)sound, position);
            Color c = (ProtoSound)sound == ProtoSound.Honk
                ? new Color(1f, 0.25f, 0.2f, 1f)
                : SurfaceSound.RingColorFor((SurfaceKind)ringKind);
            NoiseRing.Spawn(position, ringRadius, c);
        }

        /// <summary>只告诉拿着它的人一句话（比如「这里没水」）。</summary>
        protected void ServerHintHolder(string message)
        {
            if (!IsServerInitialized || !Owner.IsValid || Owner.FirstObject == null) return;
            var hands = Owner.FirstObject.GetComponent<PlayerHands>();
            if (hands != null) hands.TargetHint(Owner, message);
        }

        // ───────────── 拿着它的人本机 ─────────────

        /// <summary>准星提示里「左键 ×××」那一段。</summary>
        public virtual string UseHintNow(PlayerHands hands) => useHint;

        public virtual void OwnerUseDown(PlayerHands hands) { }
        public virtual void OwnerUseHeld(PlayerHands hands) { }
        public virtual void OwnerUseUp(PlayerHands hands) { }

        /// <summary>挥锅、捏喇叭这类小动作，叠加在手持姿势上（仅本机看得到，别人看同步后的位置）。</summary>
        public virtual Vector3 OwnerAnimOffset => Vector3.zero;
        public virtual Quaternion OwnerAnimRotation => Quaternion.identity;
    }
}
