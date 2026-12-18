using UnityEngine;

namespace TownProto
{
    public enum SurfaceKind : byte
    {
        Soft = 0,   // 地面、土、水泥、布：闷，传不远
        Wood = 1,   // 木板、木箱
        Metal = 2,  // 路牌、栏杆、桶、车：响，整条桥都听得见
        Flesh = 3,  // 丧尸、人
    }

    /// <summary>挂在可被锅敲的东西上，决定敲出来是什么声、传多远。没挂的一律当 Soft。</summary>
    public class SurfaceSound : MonoBehaviour
    {
        public SurfaceKind kind = SurfaceKind.Soft;

        public static SurfaceKind Of(Collider c)
        {
            if (c == null) return SurfaceKind.Soft;
            var s = c.GetComponentInParent<SurfaceSound>();
            return s != null ? s.kind : SurfaceKind.Soft;
        }

        public static ProtoSound PanSoundFor(SurfaceKind k)
        {
            switch (k)
            {
                case SurfaceKind.Metal: return ProtoSound.PanMetal;
                case SurfaceKind.Wood: return ProtoSound.PanWood;
                case SurfaceKind.Flesh: return ProtoSound.PanFlesh;
                default: return ProtoSound.PanSoft;
            }
        }

        public static float NoiseRadiusFor(SurfaceKind k)
        {
            ProtoTuning t = ProtoTuning.I;
            switch (k)
            {
                case SurfaceKind.Metal: return t.panNoiseMetal;
                case SurfaceKind.Wood: return t.panNoiseWood;
                default: return t.panNoiseSoft;
            }
        }

        public static Color RingColorFor(SurfaceKind k)
        {
            switch (k)
            {
                case SurfaceKind.Metal: return new Color(1f, 0.85f, 0.3f, 1f);
                case SurfaceKind.Wood: return new Color(0.9f, 0.6f, 0.3f, 1f);
                default: return new Color(0.85f, 0.85f, 0.85f, 1f);
            }
        }
    }
}
