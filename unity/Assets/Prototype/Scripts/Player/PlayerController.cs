using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using UnityEngine;

namespace TownProto
{
    /// <summary>
    /// 第一人称走跑跳和视角。位置由本人说了算（NetworkTransform 客户端权威），
    /// 抬头低头的角度单独同步，让别人看到你在看哪。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : NetworkBehaviour
    {
        public static readonly List<PlayerController> All = new List<PlayerController>();

        [Header("结构（生成器自动填写）")]
        public Transform head;
        public Camera playerCamera;
        public AudioListener audioListener;
        public Renderer[] bodyRenderers;

        readonly SyncVar<float> _pitch = new SyncVar<float>(0f);

        CharacterController _cc;
        PlayerHands _hands;
        float _yaw, _pitchLocal, _verticalVel;
        Vector3 _knockback;
        float _lastPitchSent, _pitchSendTimer;
        Vector3 _spawnPoint;

        public Vector3 Velocity { get; private set; }
        public float Yaw => _yaw;
        public bool CursorLocked => Cursor.lockState == CursorLockMode.Locked;
        public static bool AnyLocalCursorLocked => Cursor.lockState == CursorLockMode.Locked;

        static readonly Color[] Palette =
        {
            new Color(1f, 0.45f, 0.1f),  // 橙马甲
            new Color(0.2f, 0.55f, 0.95f),
            new Color(0.95f, 0.85f, 0.2f),
            new Color(0.6f, 0.35f, 0.85f),
        };

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _hands = GetComponent<PlayerHands>();
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public override void OnStartClient()
        {
            base.OnStartClient();
            bool mine = IsOwner;
            if (playerCamera != null) playerCamera.enabled = mine;
            if (audioListener != null) audioListener.enabled = mine;

            int colorIndex = Owner.IsValid ? Owner.ClientId : 0;
            Color color = Palette[Mathf.Abs(colorIndex) % Palette.Length];
            var block = new MaterialPropertyBlock();
            foreach (Renderer r in bodyRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", color);
                r.SetPropertyBlock(block);
                // 自己看不见自己的身体，但影子还在。
                if (mine) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }

            if (mine)
            {
                _yaw = transform.eulerAngles.y;
                _spawnPoint = transform.position;
                // 场景里可能有一台俯瞰用的相机，自己的相机启用后把它关掉。
                foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                    if (c != playerCamera && c.CompareTag("MainCamera")) c.gameObject.SetActive(false);
                LockCursor(true);
            }
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (IsOwner) LockCursor(false);
        }

        public static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Update()
        {
            if (!IsOwner)
            {
                // 别人：只把头转到同步来的角度。
                if (head != null) head.localRotation = Quaternion.Euler(_pitch.Value, 0f, 0f);
                return;
            }

            if (ProtoInput.EscapeDown) LockCursor(false);
            else if (!CursorLocked && ProtoInput.UseDown && GUIUtility.hotControl == 0 && !ProtoNetworkBootstrap.PointerOverPanel) LockCursor(true);

            ProtoTuning t = ProtoTuning.I;

            if (CursorLocked)
            {
                Vector2 look = ProtoInput.Look * t.mouseSensitivity;
                _yaw += look.x;
                _pitchLocal = Mathf.Clamp(_pitchLocal - look.y, -85f, 85f);
            }
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (head != null) head.localRotation = Quaternion.Euler(_pitchLocal, 0f, 0f);

            Vector2 move = CursorLocked ? ProtoInput.Move : Vector2.zero;
            float speed = ProtoInput.Run ? t.runSpeed : t.walkSpeed;
            if (_hands != null && _hands.IsGrippingCart) speed = Mathf.Min(speed, t.walkSpeed * 1.3f) * t.cartWalkMultiplier;
            Vector3 wish = (transform.right * move.x + transform.forward * move.y) * speed;

            if (_cc.isGrounded)
            {
                if (_verticalVel < 0f) _verticalVel = -2f;
                if (CursorLocked && ProtoInput.JumpDown) _verticalVel = Mathf.Sqrt(t.jumpHeight * -2f * t.gravity);
            }
            _verticalVel += t.gravity * Time.deltaTime;

            _knockback = Vector3.MoveTowards(_knockback, Vector3.zero, 10f * Time.deltaTime);
            Vector3 motion = wish + _knockback + Vector3.up * _verticalVel;
            Vector3 before = transform.position;
            _cc.Move(motion * Time.deltaTime);
            Velocity = (transform.position - before) / Mathf.Max(Time.deltaTime, 0.0001f);

            // 掉进河里沉太深就回出生点，免得测试卡住。
            if (transform.position.y < -12f) Teleport(_spawnPoint);

            // 抬头低头角度每 0.1 秒最多发一次，变化很小就不发。
            _pitchSendTimer -= Time.deltaTime;
            if (_pitchSendTimer <= 0f && Mathf.Abs(_pitchLocal - _lastPitchSent) > 1f)
            {
                _pitchSendTimer = 0.1f;
                _lastPitchSent = _pitchLocal;
                ServerSetPitch(_pitchLocal);
            }
        }

        public void Teleport(Vector3 position)
        {
            _cc.enabled = false;
            transform.position = position;
            _cc.enabled = true;
            _verticalVel = 0f;
            _knockback = Vector3.zero;
        }

        public void AddKnockback(Vector3 velocity) => _knockback += velocity;

        [ServerRpc]
        void ServerSetPitch(float pitch, Channel channel = Channel.Unreliable) => _pitch.Value = pitch;

        // 走路撞到空桶会一脚踢飞。
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!IsOwner || _hands == null) return;
            var g = hit.collider.GetComponentInParent<Grabbable>();
            if (g == null || g.IsHeld || !g.Kickable) return;
            Vector3 dir = hit.moveDirection;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f || Velocity.magnitude < 1.5f) return;
            _hands.RequestKick(g, (dir.normalized + Vector3.up * 0.35f) * ProtoTuning.I.kickImpulse * Mathf.Clamp(Velocity.magnitude / 3f, 0.6f, 1.6f));
        }
    }
}
