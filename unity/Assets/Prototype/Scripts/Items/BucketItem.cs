using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace TownProto
{
    /// <summary>
    /// 水桶：对着水源左键装水，离开水源按住左键喝。装满后很重，占双手，扔不远。
    /// 空桶会被一脚踢飞。
    /// </summary>
    public class BucketItem : Grabbable
    {
        [Tooltip("桶里的水面，装满时显示")] public GameObject waterVisual;

        readonly SyncVar<bool> _full = new SyncVar<bool>(false);
        float _drinkHeld;
        bool _drinkSent;

        public bool IsFull => _full.Value;

        protected override void Awake()
        {
            base.Awake();
            _full.OnChange += OnFullChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ApplyFull();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyFull();
        }

        void OnFullChanged(bool prev, bool next, bool asServer) => ApplyFull();

        void ApplyFull()
        {
            if (waterVisual != null) waterVisual.SetActive(_full.Value);
            if (Rb != null) Rb.mass = _full.Value ? ProtoTuning.I.bucketFullMass : ProtoTuning.I.bucketEmptyMass;
            displayName = _full.Value ? "一桶水" : "空桶";
        }

        public override bool Kickable => !_full.Value && base.Kickable;

        public override string UseHintNow(PlayerHands hands)
        {
            if (!_full.Value) return WaterSource.IsNear(transform.position, ProtoTuning.I.waterFillRange) ? "装水" : "（这里没水）";
            return WaterSource.IsNear(transform.position, ProtoTuning.I.waterFillRange) ? "（已经满了）" : "按住喝水";
        }

        public override void OwnerUseDown(PlayerHands hands)
        {
            _drinkHeld = 0f;
            _drinkSent = false;
            if (!_full.Value)
            {
                if (WaterSource.IsNear(transform.position, ProtoTuning.I.waterFillRange)) ServerFill();
                else hands.ShowHint("这里没水，去水塔或河边");
            }
        }

        public override void OwnerUseHeld(PlayerHands hands)
        {
            if (!_full.Value || _drinkSent || WaterSource.IsNear(transform.position, ProtoTuning.I.waterFillRange)) return;
            _drinkHeld += Time.deltaTime;
            if (_drinkHeld >= 1.2f)
            {
                _drinkSent = true;
                ServerDrink();
                hands.ShowHint("喝饱了，桶空了");
            }
        }

        public override void OwnerUseUp(PlayerHands hands) => _drinkHeld = 0f;

        public override Quaternion OwnerAnimRotation =>
            _drinkHeld > 0f ? Quaternion.Euler(-Mathf.Clamp01(_drinkHeld / 0.5f) * 55f, 0f, 0f) : Quaternion.identity;

        [ServerRpc]
        void ServerFill()
        {
            if (_full.Value || !WaterSource.IsNear(transform.position, ProtoTuning.I.waterFillRange + 1f)) return;
            _full.Value = true;
            ApplyFull();
            ServerEmit(ProtoSound.Splash, transform.position, 4f, SurfaceKind.Soft);
        }

        [ServerRpc]
        void ServerDrink()
        {
            if (!_full.Value) return;
            _full.Value = false;
            ApplyFull();
            ServerEmit(ProtoSound.Gulp, transform.position, 0f, SurfaceKind.Soft);
        }
    }
}
