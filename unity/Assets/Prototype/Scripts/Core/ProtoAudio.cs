using System.Collections.Generic;
using UnityEngine;

namespace TownProto
{
    public enum ProtoSound : byte
    {
        Honk = 0,
        PanMetal = 1,
        PanWood = 2,
        PanSoft = 3,
        PanFlesh = 4,
        Splash = 5,
        Gulp = 6,
        Groan = 7,
        Grab = 8,
        BoardBreak = 9,
        Deny = 10,
    }

    /// <summary>
    /// 原型不放任何音频文件：所有声音用代码合成，第一次用到时生成一次。
    /// 正式版替换成录音时，只需改 Get() 返回真实 AudioClip。
    /// </summary>
    public static class ProtoAudio
    {
        const int Rate = 44100;
        static readonly Dictionary<ProtoSound, AudioClip> Cache = new Dictionary<ProtoSound, AudioClip>();

        public static void PlayAt(ProtoSound sound, Vector3 position, float volume = 1f)
        {
            AudioClip clip = Get(sound);
            if (clip == null) return;

            var go = new GameObject("Sfx_" + sound);
            go.transform.position = position;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = sound == ProtoSound.Honk ? 6f : 3f;
            src.maxDistance = 80f;
            src.pitch = Random.Range(0.94f, 1.06f);
            src.Play();
            Object.Destroy(go, clip.length / src.pitch + 0.1f);
        }

        public static AudioClip Get(ProtoSound sound)
        {
            if (Cache.TryGetValue(sound, out AudioClip c) && c != null) return c;
            float[] data;
            switch (sound)
            {
                case ProtoSound.Honk: data = Honk(); break;
                case ProtoSound.PanMetal: data = Bell(new[] { 520f, 1347f, 2210f, 3480f }, 0.9f, 3.5f); break;
                case ProtoSound.PanWood: data = Knock(180f, 0.22f, 0.6f); break;
                case ProtoSound.PanSoft: data = Knock(90f, 0.15f, 0.25f); break;
                case ProtoSound.PanFlesh: data = Knock(70f, 0.2f, 0.45f); break;
                case ProtoSound.Splash: data = Noise(0.55f, 0.35f, 6f); break;
                case ProtoSound.Gulp: data = Gulp(); break;
                case ProtoSound.Groan: data = Groan(); break;
                case ProtoSound.Grab: data = Knock(60f, 0.25f, 0.8f); break;
                case ProtoSound.BoardBreak: data = Knock(140f, 0.45f, 0.9f); break;
                case ProtoSound.Deny: data = Tone(220f, 0.12f, 0.25f); break;
                default: return null;
            }
            c = AudioClip.Create(sound.ToString(), data.Length, 1, Rate, false);
            c.SetData(data, 0);
            Cache[sound] = c;
            return c;
        }

        // 塑料气囊喇叭：两个方波叠在一起，带一点颤音。
        static float[] Honk()
        {
            float len = 0.42f;
            var d = new float[(int)(Rate * len)];
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((len - t) / 0.08f);
                float wob = 1f + 0.015f * Mathf.Sin(t * 2f * Mathf.PI * 9f);
                float a = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 392f * wob * t));
                float b = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 466f * wob * t));
                d[i] = (a * 0.5f + b * 0.5f) * 0.28f * env;
            }
            return d;
        }

        // 金属敲击：几组不成谐波的正弦，指数衰减。
        static float[] Bell(float[] partials, float len, float decay)
        {
            var d = new float[(int)(Rate * len)];
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float s = 0f;
                for (int p = 0; p < partials.Length; p++)
                    s += Mathf.Sin(2f * Mathf.PI * partials[p] * t) * Mathf.Exp(-t * decay * (1f + p * 0.6f)) / (p + 1);
                d[i] = s * 0.45f;
            }
            return d;
        }

        // 闷响：低频正弦扫频 + 一点噪声。
        static float[] Knock(float freq, float len, float noiseMix)
        {
            var rng = new System.Random(7);
            var d = new float[(int)(Rate * len)];
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t * 18f);
                float f = freq * (1f + 1.5f * Mathf.Exp(-t * 30f));
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                d[i] = (Mathf.Sin(2f * Mathf.PI * f * t) * (1f - noiseMix) + n * noiseMix * Mathf.Exp(-t * 40f)) * env * 0.7f;
            }
            return d;
        }

        static float[] Noise(float len, float vol, float decay)
        {
            var rng = new System.Random(11);
            var d = new float[(int)(Rate * len)];
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (n - lp) * 0.25f;
                d[i] = lp * vol * Mathf.Exp(-t * decay) * Mathf.Clamp01(t / 0.01f);
            }
            return d;
        }

        static float[] Gulp()
        {
            float len = 0.5f;
            var d = new float[(int)(Rate * len)];
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float local = t % 0.25f;
                float f = 260f + 300f * local / 0.25f;
                d[i] = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-local * 14f) * 0.35f;
            }
            return d;
        }

        static float[] Groan()
        {
            float len = 1.1f;
            var rng = new System.Random(3);
            var d = new float[(int)(Rate * len)];
            float phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Sin(Mathf.PI * t / len);
                float f = 95f + 12f * Mathf.Sin(t * 2f * Mathf.PI * 3.1f) - 25f * t;
                phase += f / Rate;
                float saw = 2f * (phase - Mathf.Floor(phase + 0.5f));
                float n = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.15f;
                d[i] = (saw * 0.6f + n) * env * 0.3f;
            }
            return d;
        }

        static float[] Tone(float freq, float len, float vol)
        {
            var d = new float[(int)(Rate * len)];
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * vol * Mathf.Clamp01((len - t) / 0.03f);
            }
            return d;
        }
    }
}
