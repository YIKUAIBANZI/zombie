using UnityEngine;

namespace TownProto
{
    /// <summary>客户端画的一圈扩散线，让人一眼看清这一声传了多远。纯视觉，不联网。</summary>
    public class NoiseRing : MonoBehaviour
    {
        const int Segments = 72;
        LineRenderer _line;
        float _radius;
        float _t;
        const float Duration = 0.9f;

        public static void Spawn(Vector3 position, float radius, Color color)
        {
            if (!ProtoTuning.I.showNoiseRings || radius <= 0.1f) return;
            var go = new GameObject("NoiseRing");
            go.transform.position = position + Vector3.up * 0.08f;
            var ring = go.AddComponent<NoiseRing>();
            ring._radius = radius;
            ring._line = go.AddComponent<LineRenderer>();
            ring._line.loop = true;
            ring._line.useWorldSpace = false;
            ring._line.positionCount = Segments;
            ring._line.widthMultiplier = 0.12f;
            ring._line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring._line.receiveShadows = false;
            Material m = ProtoTuning.I.noiseRingMaterial;
            if (m != null) ring._line.sharedMaterial = m;
            ring._line.startColor = color;
            ring._line.endColor = color;
            ring.SetRadius(0.2f);
        }

        void SetRadius(float r)
        {
            for (int i = 0; i < Segments; i++)
            {
                float a = i / (float)Segments * Mathf.PI * 2f;
                _line.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
        }

        void Update()
        {
            _t += Time.deltaTime;
            float k = Mathf.Clamp01(_t / Duration);
            SetRadius(Mathf.Lerp(0.2f, _radius, 1f - (1f - k) * (1f - k)));
            Color c = _line.startColor;
            c.a = 1f - k;
            _line.startColor = c;
            _line.endColor = c;
            if (k >= 1f) Destroy(gameObject);
        }
    }
}
