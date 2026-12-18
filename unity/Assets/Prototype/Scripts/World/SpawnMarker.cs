using FishNet.Object;
using UnityEngine;

namespace TownProto
{
    /// <summary>
    /// 场景里的「这里放一个 ×××」标记。服务器启动时按标记生成联网物件。
    /// 这样场景本身不放任何 NetworkObject，避免场景物件 ID 的坑，改摆放只需挪标记。
    /// </summary>
    public class SpawnMarker : MonoBehaviour
    {
        public NetworkObject prefab;

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.8f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.25f, Vector3.one * 0.5f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward * 0.6f);
        }
    }
}
