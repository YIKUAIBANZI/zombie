using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace TownProto
{
    /// <summary>
    /// 手推车：永远由服务器模拟物理（车上的桶也是服务器模拟，两者才能稳稳地一起动）。
    /// 握把的人只把「我想让把手到哪儿」发给服务器，服务器用弹簧把把手往那儿拉，力有上限。
    /// 所以：满载上坡一个人拉不动，下坡车会自己溜，拉开太远就脱手；两个人各握一边力就够了。
    /// 手感参数全在 ProtoTuning 的「手推车」一栏。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Cart : NetworkBehaviour, IPanHittable
    {
        [Tooltip("两个把手的碰撞体，生成器自动填写")] public CartHandle[] handles = new CartHandle[2];
        [Tooltip("车轮着地检测的起点（车底中心）")] public Transform groundProbe;

        readonly SyncVar<int> _grip0 = new SyncVar<int>(-1);
        readonly SyncVar<int> _grip1 = new SyncVar<int>(-1);

        Rigidbody _rb;
        readonly Vector3[] _targets = new Vector3[2];
        readonly float[] _targetTime = new float[2];

        public SurfaceKind Surface => SurfaceKind.Metal;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _grip0.OnChange += (prev, next, asServer) => OnGripChanged(0, prev, next, asServer);
            _grip1.OnChange += (prev, next, asServer) => OnGripChanged(1, prev, next, asServer);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ApplyPhysics();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyPhysics();
        }

        void ApplyPhysics()
        {
            ProtoTuning t = ProtoTuning.I;
            bool simulate = IsServerInitialized;
            _rb.isKinematic = !simulate;
            _rb.interpolation = simulate ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            _rb.mass = t.cartMass;
            _rb.angularDamping = t.cartAngularDamping;
            _rb.linearDamping = 0f;
            _rb.centerOfMass = new Vector3(0f, 0.15f, 0f);
        }

        int GripOf(int index) => index == 0 ? _grip0.Value : _grip1.Value;

        void SetGrip(int index, int clientId)
        {
            if (index == 0) _grip0.Value = clientId;
            else _grip1.Value = clientId;
        }

        void OnGripChanged(int index, int prev, int next, bool asServer)
        {
            if (asServer) return;
            int me = LocalConnection != null ? LocalConnection.ClientId : -2;
            if (next != me && prev != me) return;
            PlayerHands hands = LocalHands();
            if (hands == null) return;
            if (next == me) hands.OwnerOnCartGripChanged(this, index, true, true);
            else hands.OwnerOnCartGripChanged(this, index, false, true);
        }

        static PlayerHands LocalHands()
        {
            foreach (var pc in PlayerController.All)
                if (pc != null && pc.IsOwner) return pc.GetComponent<PlayerHands>();
            return null;
        }

        // ───────────── 服务器 ─────────────

        /// <summary>返回失败原因；成功返回 null。</summary>
        public string ServerTryGrip(int index, NetworkConnection conn, PlayerHands hands)
        {
            if (index < 0 || index > 1 || handles[index] == null) return "够不着把手";
            int holder = GripOf(index);
            if (holder >= 0 && holder != conn.ClientId) return "这边把手有人握着了";
            float d = Vector3.Distance(hands.transform.position + Vector3.up * 1.2f, handles[index].transform.position);
            if (d > ProtoTuning.I.reach + 1.2f) return "离车把太远了";
            // 一个人只握一个把手。
            int other = 1 - index;
            if (GripOf(other) == conn.ClientId) SetGrip(other, -1);
            SetGrip(index, conn.ClientId);
            _targets[index] = handles[index].transform.position;
            _targetTime[index] = Time.time;
            return null;
        }

        public void ServerSetTarget(int index, int clientId, Vector3 target)
        {
            if (index < 0 || index > 1 || GripOf(index) != clientId) return;
            _targets[index] = target;
            _targetTime[index] = Time.time;
        }

        public void ServerReleaseAllFor(int clientId, bool broke)
        {
            for (int i = 0; i < 2; i++)
                if (GripOf(i) == clientId) SetGrip(i, -1);
        }

        void FixedUpdate()
        {
            if (!IsServerInitialized) return;
            ProtoTuning t = ProtoTuning.I;
            ApplyHandleForces(t);
            ApplyWheelForces(t);
        }

        void ApplyHandleForces(ProtoTuning t)
        {
            for (int i = 0; i < 2; i++)
            {
                int holder = GripOf(i);
                if (holder < 0 || handles[i] == null) continue;

                // 太久没收到这个人的位置（卡了或断了），就当松手。
                if (Time.time - _targetTime[i] > 0.75f)
                {
                    SetGrip(i, -1);
                    continue;
                }

                Vector3 point = handles[i].transform.position;
                Vector3 error = _targets[i] - point;
                if (error.magnitude > t.handleBreakDistance)
                {
                    SetGrip(i, -1);
                    HintClient(holder, "车太沉，脱手了");
                    continue;
                }

                Vector3 pointVel = _rb.GetPointVelocity(point);
                Vector3 force = error * t.handleSpring - pointVel * t.handleDamping;
                Vector3 horizontal = Vector3.ClampMagnitude(new Vector3(force.x, 0f, force.z), t.handleMaxForce);
                float vertical = Mathf.Clamp(force.y, -t.handleMaxLift, t.handleMaxLift);
                _rb.AddForceAtPosition(horizontal + Vector3.up * vertical, point, ForceMode.Force);
            }
        }

        void ApplyWheelForces(ProtoTuning t)
        {
            Vector3 probe = groundProbe != null ? groundProbe.position : transform.position;
            if (!Physics.Raycast(probe + Vector3.up * 0.1f, -transform.up, out RaycastHit hit, 0.5f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                return; // 车轮离地（翻了或飞起来）就不加轮子的力

            Vector3 v = _rb.linearVelocity;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, hit.normal).normalized;
            Vector3 side = Vector3.Cross(hit.normal, fwd).normalized;

            // 侧向：轮子不让车横着滑。
            float vSide = Vector3.Dot(v, side);
            _rb.AddForce(-side * vSide * t.cartLateralGrip * _rb.mass, ForceMode.Force);

            // 前后：只有很小的滚动阻力，所以坡上会溜。
            float vFwd = Vector3.Dot(v, fwd);
            float rolling = t.cartRollingResistance * _rb.mass * 9.81f * Mathf.Clamp(vFwd / 0.3f, -1f, 1f);
            _rb.AddForce(-fwd * rolling, ForceMode.Force);
        }

        void HintClient(int clientId, string message)
        {
            if (!ServerManager.Clients.TryGetValue(clientId, out NetworkConnection conn) || conn.FirstObject == null) return;
            var hands = conn.FirstObject.GetComponent<PlayerHands>();
            if (hands != null) hands.TargetHint(conn, message);
        }

        public void ServerOnPanHit(Vector3 point, Vector3 direction, NetworkConnection attacker)
        {
            _rb.AddForceAtPosition(direction.normalized * ProtoTuning.I.panHitImpulse * 2f, point, ForceMode.Impulse);
        }
    }
}
