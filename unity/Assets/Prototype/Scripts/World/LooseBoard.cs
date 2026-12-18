using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace TownProto
{
    /// <summary>挡在河滩小路上的松木板：锅敲两下就倒，倒下时很响。</summary>
    [RequireComponent(typeof(Rigidbody))]
    public class LooseBoard : NetworkBehaviour, IPanHittable
    {
        [Tooltip("敲几下倒")] public int hitsToBreak = 2;

        readonly SyncVar<bool> _broken = new SyncVar<bool>(false);
        Rigidbody _rb;
        int _hits;

        public SurfaceKind Surface => SurfaceKind.Wood;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _broken.OnChange += (prev, next, asServer) => Apply();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            Apply();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Apply();
        }

        void Apply()
        {
            // 没倒之前钉死不动；倒了以后服务器模拟它倒地，客户端跟随。
            _rb.isKinematic = !(IsServerInitialized && _broken.Value);
        }

        public void ServerOnPanHit(Vector3 point, Vector3 direction, NetworkConnection attacker)
        {
            if (_broken.Value)
            {
                _rb.AddForceAtPosition(direction.normalized * ProtoTuning.I.panHitImpulse, point, ForceMode.Impulse);
                return;
            }
            _hits++;
            if (_hits < hitsToBreak) return;
            _broken.Value = true;
            Apply();
            _rb.AddForceAtPosition(direction.normalized * 6f, point, ForceMode.Impulse);
            NoiseBus.Emit(transform.position, ProtoTuning.I.panNoiseWood * 1.5f);
            ObserversBreak(transform.position);
        }

        [ObserversRpc]
        void ObserversBreak(Vector3 position)
        {
            ProtoAudio.PlayAt(ProtoSound.BoardBreak, position);
            NoiseRing.Spawn(position, ProtoTuning.I.panNoiseWood * 1.5f, SurfaceSound.RingColorFor(SurfaceKind.Wood));
        }
    }
}
