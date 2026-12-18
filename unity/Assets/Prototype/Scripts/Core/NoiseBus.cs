using System.Collections.Generic;
using UnityEngine;

namespace TownProto
{
    /// <summary>能听见声音的东西（目前只有丧尸）。只在服务器上注册。</summary>
    public interface INoiseListener
    {
        Vector3 ListenPosition { get; }
        /// <param name="loudness">0~1，离声源越近越大。</param>
        void HearNoise(Vector3 position, float radius, float loudness);
    }

    /// <summary>
    /// 服务器上的声音总线。喇叭、锅、木板碎裂都往这里发一次声音，
    /// 半径内的丧尸自己决定要不要过去。客户端只负责播音效和画圈。
    /// </summary>
    public static class NoiseBus
    {
        static readonly List<INoiseListener> Listeners = new List<INoiseListener>();

        public static void Register(INoiseListener l)
        {
            if (!Listeners.Contains(l)) Listeners.Add(l);
        }

        public static void Unregister(INoiseListener l) => Listeners.Remove(l);

        public static void Emit(Vector3 position, float radius)
        {
            float r = radius * ProtoTuning.I.zombieHearing;
            for (int i = Listeners.Count - 1; i >= 0; i--)
            {
                INoiseListener l = Listeners[i];
                if (l == null) { Listeners.RemoveAt(i); continue; }
                float dist = Vector3.Distance(l.ListenPosition, position);
                if (dist <= r) l.HearNoise(position, radius, 1f - dist / Mathf.Max(0.01f, r));
            }
        }
    }
}
