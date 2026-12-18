using FishNet.Object;
using UnityEngine;

namespace TownProto
{
    /// <summary>红喇叭：左键捏一下，很响，半径内的丧尸都往这儿来。</summary>
    public class HornItem : Grabbable
    {
        float _lastHonk = -10f;
        float _squeeze; // 0..1，本机捏的动画
        float _serverLastHonk = -10f;

        public override string UseHintNow(PlayerHands hands) => "捏喇叭";

        public override void OwnerUseDown(PlayerHands hands)
        {
            if (Time.time - _lastHonk < ProtoTuning.I.hornCooldown) return;
            _lastHonk = Time.time;
            _squeeze = 1f;
            ServerHonk();
        }

        void Update()
        {
            if (_squeeze > 0f) _squeeze = Mathf.MoveTowards(_squeeze, 0f, Time.deltaTime * 5f);
        }

        public override Vector3 OwnerAnimOffset => new Vector3(0f, 0f, -0.04f * _squeeze);
        public override Quaternion OwnerAnimRotation => Quaternion.Euler(-8f * _squeeze, 0f, 0f);

        [ServerRpc]
        void ServerHonk()
        {
            if (Time.time - _serverLastHonk < ProtoTuning.I.hornCooldown * 0.8f) return;
            _serverLastHonk = Time.time;
            ServerEmit(ProtoSound.Honk, transform.position, ProtoTuning.I.hornNoiseRadius, SurfaceKind.Metal);
        }
    }
}
