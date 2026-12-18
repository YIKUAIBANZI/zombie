using System.Collections.Generic;
using UnityEngine;

namespace TownProto
{
    /// <summary>取水点（水塔底、河边）。非联网，场景里静态摆放，服务器和客户端各自判断距离。</summary>
    public class WaterSource : MonoBehaviour
    {
        static readonly List<WaterSource> Sources = new List<WaterSource>();

        [Tooltip("额外半径，河岸这种长条水源可以调大")] public float extraRadius = 0f;

        void OnEnable() => Sources.Add(this);
        void OnDisable() => Sources.Remove(this);

        public static bool IsNear(Vector3 position, float range)
        {
            for (int i = 0; i < Sources.Count; i++)
            {
                WaterSource s = Sources[i];
                Collider c = s.GetComponent<Collider>();
                Vector3 closest = c != null ? c.ClosestPoint(position) : s.transform.position;
                if (Vector3.Distance(closest, position) <= range + s.extraRadius) return true;
            }
            return false;
        }
    }
}
