using FishNet.Object;
using UnityEngine;

namespace TownProto
{
    /// <summary>
    /// 平底锅：左键向前挥。挥到一半时本机检测打中什么，把结果报给服务器；
    /// 服务器核对距离后结算：敲路牌很响，敲木板闷一点，拍丧尸把它拍倒。
    /// </summary>
    public class PanItem : Grabbable
    {
        float _swingT = -1f;      // <0 表示没在挥
        bool _hitChecked;
        float _serverLastHit = -10f;

        public override string UseHintNow(PlayerHands hands) => "挥锅";

        public override void OwnerUseDown(PlayerHands hands)
        {
            if (_swingT >= 0f) return;
            _swingT = 0f;
            _hitChecked = false;
        }

        void Update()
        {
            if (_swingT < 0f || !IsOwner) return;
            float dur = ProtoTuning.I.panSwingTime;
            _swingT += Time.deltaTime / dur;
            if (!_hitChecked && _swingT >= 0.45f)
            {
                _hitChecked = true;
                OwnerCheckHit();
            }
            if (_swingT >= 1f) _swingT = -1f;
        }

        void OwnerCheckHit()
        {
            PlayerHands hands = null;
            foreach (var pc in PlayerController.All)
                if (pc != null && pc.IsOwner) { hands = pc.GetComponent<PlayerHands>(); break; }
            if (hands == null) return;

            Transform aim = hands.AimTransform;
            int mask = ~(1 << 2);
            if (!Physics.SphereCast(aim.position, 0.18f, aim.forward, out RaycastHit hit, ProtoTuning.I.panReach, mask, QueryTriggerInteraction.Ignore))
                return;
            NetworkObject nob = hit.collider.GetComponentInParent<NetworkObject>();
            byte surface = (byte)SurfaceSound.Of(hit.collider);
            ServerPanHit(hit.point, aim.forward, nob, surface);
        }

        // 挥锅动画：先往后举，再往前下劈。
        public override Vector3 OwnerAnimOffset
        {
            get
            {
                if (_swingT < 0f) return Vector3.zero;
                float t = _swingT;
                float forward = t < 0.3f ? -0.08f * (t / 0.3f) : Mathf.Lerp(-0.08f, 0.25f, Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 0.4f)) * (1f - Mathf.Clamp01((t - 0.7f) / 0.3f));
                return new Vector3(-0.05f * Mathf.Sin(t * Mathf.PI), 0.05f * Mathf.Sin(t * Mathf.PI), forward);
            }
        }

        public override Quaternion OwnerAnimRotation
        {
            get
            {
                if (_swingT < 0f) return Quaternion.identity;
                float t = _swingT;
                float pitch = t < 0.3f ? Mathf.Lerp(0f, -50f, t / 0.3f) : Mathf.Lerp(-50f, 60f, Mathf.Clamp01((t - 0.3f) / 0.35f));
                pitch *= 1f - Mathf.Clamp01((t - 0.75f) / 0.25f);
                return Quaternion.Euler(pitch, 0f, 0f);
            }
        }

        [ServerRpc]
        void ServerPanHit(Vector3 point, Vector3 direction, NetworkObject target, byte surface)
        {
            ProtoTuning t = ProtoTuning.I;
            if (Time.time - _serverLastHit < t.panSwingTime * 0.7f) return;
            // 锅现在在拿着的人手上，打击点不能离锅太远。
            if (Vector3.Distance(transform.position, point) > t.panReach + 1.2f) return;
            _serverLastHit = Time.time;

            SurfaceKind kind = (SurfaceKind)Mathf.Min(surface, (byte)SurfaceKind.Flesh);
            if (target != null && target != NetworkObject)
            {
                var hittable = target.GetComponent<IPanHittable>();
                if (hittable != null)
                {
                    kind = hittable.Surface;
                    hittable.ServerOnPanHit(point, direction, Owner);
                }
            }

            float radius = kind == SurfaceKind.Flesh ? t.panNoiseSoft : SurfaceSound.NoiseRadiusFor(kind);
            ServerEmit(SurfaceSound.PanSoundFor(kind), point, radius, kind);
        }
    }
}
