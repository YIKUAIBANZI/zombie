using System;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;

namespace TownProto
{
    /// <summary>
    /// 原型的联机入口：左上角一个小面板，「开房」或「加入 IP」。
    /// 也支持命令行：-host 直接开房，-join 192.168.1.10 直接加入（两个实例测试时方便）。
    ///
    /// 服务器启动时按场景里的 SpawnMarker 生成桶、车、锅、喇叭、丧尸和木板；
    /// 每个客户端加载完场景，服务器给他生成一个玩家。
    /// 有人掉线时，先把他手里的东西放下、松开车把，免得东西跟着他一起消失。
    /// </summary>
    public class ProtoNetworkBootstrap : MonoBehaviour
    {
        public NetworkManager networkManager;
        public NetworkObject playerPrefab;
        public Transform[] playerSpawns;
        [Tooltip("没进房间时俯瞰桥头的相机，断开后重新打开")] public GameObject menuCamera;

        /// <summary>鼠标在面板上时，点击不要锁鼠标。</summary>
        public static bool PointerOverPanel { get; private set; }

        string _address = "127.0.0.1";
        bool _worldSpawned;
        int _spawnIndex;
        Rect _panelRect;

        void Awake()
        {
            if (networkManager == null) networkManager = FindFirstObjectByType<NetworkManager>();
            Application.runInBackground = true;
        }

        bool _subscribed;

        // 在 Start 里订阅：NetworkManager 的 Awake 一定已经跑完，ServerManager.Objects 等都建好了。
        void Start()
        {
            if (networkManager != null)
            {
                networkManager.ServerManager.OnServerConnectionState += OnServerState;
                networkManager.SceneManager.OnClientLoadedStartScenes += OnClientLoadedStartScenes;
                networkManager.ServerManager.Objects.OnPreDestroyClientObjects += OnPreDestroyClientObjects;
                networkManager.ClientManager.OnClientConnectionState += OnClientState;
                _subscribed = true;
            }
            else
            {
                Debug.LogError("[原型] 场景里没有 NetworkManager，请重新运行菜单「城里还有人/生成桥头原型」。");
                return;
            }

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-host") Host();
                else if (args[i] == "-join" && i + 1 < args.Length) Join(args[i + 1]);
            }
        }

        void OnDestroy()
        {
            if (!_subscribed || networkManager == null) return;
            if (networkManager.ServerManager != null)
            {
                networkManager.ServerManager.OnServerConnectionState -= OnServerState;
                if (networkManager.ServerManager.Objects != null)
                    networkManager.ServerManager.Objects.OnPreDestroyClientObjects -= OnPreDestroyClientObjects;
            }
            if (networkManager.SceneManager != null)
                networkManager.SceneManager.OnClientLoadedStartScenes -= OnClientLoadedStartScenes;
            if (networkManager.ClientManager != null)
                networkManager.ClientManager.OnClientConnectionState -= OnClientState;
        }

        public void Host()
        {
            if (networkManager.ServerManager.Started) return;
            networkManager.ServerManager.StartConnection();
            networkManager.ClientManager.StartConnection();
        }

        public void Join(string address)
        {
            _address = address;
            networkManager.ClientManager.StartConnection(address);
        }

        public void StopAll()
        {
            if (networkManager.ClientManager.Started) networkManager.ClientManager.StopConnection();
            if (networkManager.ServerManager.Started) networkManager.ServerManager.StopConnection(true);
            PlayerController.LockCursor(false);
        }

        // ───────────── 服务器 ─────────────

        void OnServerState(ServerConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started) SpawnWorld();
            else if (args.ConnectionState == LocalConnectionState.Stopped) _worldSpawned = false;
        }

        void SpawnWorld()
        {
            if (_worldSpawned) return;
            _worldSpawned = true;
            foreach (SpawnMarker m in FindObjectsByType<SpawnMarker>(FindObjectsSortMode.None))
            {
                if (m.prefab == null) continue;
                NetworkObject nob = Instantiate(m.prefab, m.transform.position, m.transform.rotation);
                networkManager.ServerManager.Spawn(nob);
            }
        }

        void OnClientLoadedStartScenes(NetworkConnection conn, bool asServer)
        {
            if (!asServer || playerPrefab == null) return;
            Vector3 pos = Vector3.up;
            Quaternion rot = Quaternion.identity;
            if (playerSpawns != null && playerSpawns.Length > 0)
            {
                Transform s = playerSpawns[_spawnIndex % playerSpawns.Length];
                _spawnIndex++;
                pos = s.position;
                rot = s.rotation;
            }
            NetworkObject nob = Instantiate(playerPrefab, pos, rot);
            networkManager.ServerManager.Spawn(nob, conn);
            networkManager.SceneManager.AddOwnerToDefaultScene(nob);
        }

        void OnPreDestroyClientObjects(NetworkConnection conn)
        {
            int id = conn.ClientId;
            foreach (Grabbable g in Grabbable.All.ToArray())
            {
                if (g == null || g.HolderId != id) continue;
                g.ServerRelease(g.transform.position + Vector3.up * 0.1f, g.transform.rotation, Vector3.zero);
            }
            foreach (Cart c in FindObjectsByType<Cart>(FindObjectsSortMode.None))
                c.ServerReleaseAllFor(id, false);
        }

        void OnClientState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState != LocalConnectionState.Stopped) return;
            PlayerController.LockCursor(false);
            if (menuCamera != null) menuCamera.SetActive(true);
        }

        // ───────────── 面板 ─────────────

        void OnGUI()
        {
            if (networkManager == null) return;
            bool server = networkManager.ServerManager.Started;
            bool client = networkManager.ClientManager.Started;
            float s = Screen.height / 720f;
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(14 * s) };
            var button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(14 * s) };
            var field = new GUIStyle(GUI.skin.textField) { fontSize = Mathf.RoundToInt(14 * s) };

            if (!server && !client)
            {
                _panelRect = new Rect(Screen.width / 2f - 170 * s, Screen.height / 2f - 90 * s, 340 * s, 180 * s);
                GUI.Box(_panelRect, GUIContent.none);
                GUILayout.BeginArea(new Rect(_panelRect.x + 12 * s, _panelRect.y + 10 * s, _panelRect.width - 24 * s, _panelRect.height - 20 * s));
                GUILayout.Label("《城里还有人》桥头手感原型", style);
                if (GUILayout.Button("开房（我当主机）", button, GUILayout.Height(32 * s))) Host();
                GUILayout.BeginHorizontal();
                _address = GUILayout.TextField(_address, field, GUILayout.Height(28 * s));
                if (GUILayout.Button("加入", button, GUILayout.Width(80 * s), GUILayout.Height(28 * s))) Join(_address.Trim());
                GUILayout.EndHorizontal();
                GUILayout.Label("同一台电脑测两人：一个开房，另一个加入 127.0.0.1", style);
                GUILayout.EndArea();
            }
            else if (!PlayerController.AnyLocalCursorLocked)
            {
                _panelRect = new Rect(Screen.width - 230 * s, 10 * s, 220 * s, 70 * s);
                GUI.Box(_panelRect, GUIContent.none);
                GUILayout.BeginArea(new Rect(_panelRect.x + 8 * s, _panelRect.y + 6 * s, _panelRect.width - 16 * s, _panelRect.height - 12 * s));
                GUILayout.Label(server ? $"主机中 · {networkManager.ServerManager.Clients.Count} 人" : "已加入", style);
                if (GUILayout.Button("断开", button)) StopAll();
                GUILayout.EndArea();
            }
            else
            {
                _panelRect = Rect.zero;
            }

            if (Event.current.type == EventType.Repaint)
                PointerOverPanel = _panelRect.Contains(Event.current.mousePosition);
        }
    }
}
