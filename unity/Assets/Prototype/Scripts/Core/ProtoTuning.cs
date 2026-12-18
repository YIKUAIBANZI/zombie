using UnityEngine;

namespace TownProto
{
    /// <summary>
    /// 原型所有手感参数集中在这一份资源里：Assets/Prototype/Resources/ProtoTuning.asset。
    /// 运行中改数值立即生效（各脚本每帧读取），退出 Play 后改动会保留，方便边玩边调。
    /// </summary>
    [CreateAssetMenu(fileName = "ProtoTuning", menuName = "城里还有人/Proto Tuning")]
    public class ProtoTuning : ScriptableObject
    {
        [Header("走跑跳")]
        [Tooltip("走路速度 m/s")] public float walkSpeed = 3.6f;
        [Tooltip("按住 Shift 跑步速度 m/s")] public float runSpeed = 6.2f;
        [Tooltip("起跳高度 m")] public float jumpHeight = 1.0f;
        [Tooltip("重力加速度（负数）")] public float gravity = -18f;
        [Tooltip("鼠标灵敏度：每像素转多少度")] public float mouseSensitivity = 0.12f;
        [Tooltip("握着车把时的移动速度倍率")] public float cartWalkMultiplier = 0.85f;

        [Header("伸手 / 拿 / 放 / 扔")]
        [Tooltip("E 能够到的距离 m")] public float reach = 2.6f;
        [Tooltip("准星探测半径 m，越大越好瞄，但越容易选错")] public float aimRadius = 0.06f;
        [Tooltip("右键按下多久之内算『点一下』（放下），超过就开始蓄力扔 s")] public float tapThreshold = 0.22f;
        [Tooltip("蓄满力需要的时间 s")] public float throwChargeTime = 0.8f;
        [Tooltip("最轻一扔的速度 m/s")] public float throwMinSpeed = 3.5f;
        [Tooltip("蓄满后扔出的速度 m/s")] public float throwMaxSpeed = 11f;
        [Tooltip("右键放下时，能对准多远的表面放 m")] public float placeRange = 2.6f;
        [Tooltip("滚轮切换的最短间隔 s")] public float scrollCooldown = 0.12f;
        [Tooltip("踢空桶的冲量")] public float kickImpulse = 2.2f;

        [Header("红喇叭")]
        [Tooltip("捏一下能把多远的丧尸叫过来 m")] public float hornNoiseRadius = 38f;
        [Tooltip("两次捏响的最短间隔 s")] public float hornCooldown = 0.45f;

        [Header("平底锅")]
        [Tooltip("一次挥锅的时长 s")] public float panSwingTime = 0.32f;
        [Tooltip("挥锅能打到多远 m")] public float panReach = 2.1f;
        [Tooltip("敲在铁上（路牌、栏杆、桶、车）的引怪半径 m")] public float panNoiseMetal = 24f;
        [Tooltip("敲在木头上的引怪半径 m")] public float panNoiseWood = 12f;
        [Tooltip("打在丧尸或软东西上的引怪半径 m")] public float panNoiseSoft = 7f;
        [Tooltip("丧尸被拍倒后躺多久 s")] public float panStunTime = 2.6f;
        [Tooltip("把丧尸拍退的速度 m/s")] public float panKnockback = 4f;
        [Tooltip("锅打在散落物件上的冲量")] public float panHitImpulse = 3f;

        [Header("水桶")]
        [Tooltip("空桶质量 kg")] public float bucketEmptyMass = 1.2f;
        [Tooltip("满桶质量 kg")] public float bucketFullMass = 12f;
        [Tooltip("离取水点多近才能装水 m")] public float waterFillRange = 2.6f;

        [Header("手推车（坡道会溜）")]
        [Tooltip("空车质量 kg")] public float cartMass = 30f;
        [Tooltip("车把弹簧：手离车把越远拉得越狠")] public float handleSpring = 900f;
        [Tooltip("车把阻尼：越大车越稳、越不晃")] public float handleDamping = 90f;
        [Tooltip("一只手最大水平推/拉力 N。一个人推满载上坡吃力，两个人就能上")] public float handleMaxForce = 170f;
        [Tooltip("一只手最大上下提力 N")] public float handleMaxLift = 60f;
        [Tooltip("车把离人超过这个距离就脱手 m（拉不回来时自动松手）")] public float handleBreakDistance = 2.1f;
        [Tooltip("滚动阻力：越小坡上越容易溜")] public float cartRollingResistance = 0.12f;
        [Tooltip("轮子侧向抓地：越大越不会横着滑")] public float cartLateralGrip = 8f;
        [Tooltip("车的角阻尼：越大越不容易打转")] public float cartAngularDamping = 1.5f;
        [Tooltip("握把时手在身前多远 m")] public float handleHoldDistance = 0.75f;
        [Tooltip("握把时手离地多高 m")] public float handleHoldHeight = 0.95f;

        [Header("丧尸")]
        [Tooltip("闲逛速度 m/s")] public float zombieWanderSpeed = 0.7f;
        [Tooltip("听到声音赶过去的速度 m/s")] public float zombieInvestigateSpeed = 2.2f;
        [Tooltip("看见人追过去的速度 m/s（比人走路慢，比人跑步慢很多）")] public float zombieChaseSpeed = 2.9f;
        [Tooltip("视野距离 m")] public float zombieSightRange = 7f;
        [Tooltip("听力倍率：1 = 声音半径内都能听见")] public float zombieHearing = 1f;
        [Tooltip("抓人距离 m")] public float zombieGrabRange = 1.1f;
        [Tooltip("抓人间隔 s")] public float zombieGrabCooldown = 1.6f;
        [Tooltip("被抓时把人推开的速度 m/s")] public float zombieGrabPush = 4.5f;
        [Tooltip("到了声音的地方没看见人，多久后放弃 s")] public float zombieGiveUpTime = 7f;

        [Header("调试")]
        [Tooltip("声音发出时在地上画一圈，看清它传了多远")] public bool showNoiseRings = true;

        [Header("资源引用（生成器自动填写）")]
        public Material noiseRingMaterial;
        public Material placePreviewMaterial;

        static ProtoTuning _instance;

        /// <summary>全局访问。找不到资源时用默认值兜底，不会空引用。</summary>
        public static ProtoTuning I
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<ProtoTuning>("ProtoTuning");
                    if (_instance == null)
                    {
                        _instance = CreateInstance<ProtoTuning>();
                        Debug.LogWarning("[城里还有人] 没找到 Resources/ProtoTuning.asset，先用默认手感参数。请跑一次菜单『城里还有人/生成桥头原型』。");
                    }
                }
                return _instance;
            }
        }
    }
}
