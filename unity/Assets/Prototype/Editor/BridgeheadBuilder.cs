using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FishNet.Component.Transforming;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Object;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TownProto.EditorTools
{
    /// <summary>
    /// 一键生成桥头手感原型：菜单「城里还有人 / 生成桥头原型」。
    /// 会（重新）生成：URP 设置、材质、联网预制体、预制体清单、调参文件、Bridgehead 场景，并加入 Build Settings。
    /// 调参文件 ProtoTuning.asset 如果已经存在就保留，不会覆盖你调过的数。
    /// </summary>
    public static class BridgeheadBuilder
    {
        const string Root = "Assets/Prototype";
        const string MatDir = Root + "/Materials";
        const string PrefabDir = Root + "/Prefabs";
        const string SceneDir = Root + "/Scenes";
        const string ScenePath = SceneDir + "/Bridgehead.unity";
        const string TuningPath = Root + "/Resources/ProtoTuning.asset";
        const string PrefabListPath = Root + "/Settings/BridgeheadPrefabs.asset";
        const string PlayerLayerName = "Ignore Raycast"; // 内置第 2 层：玩家不挡自己的准星
        const int PlayerLayer = 2;

        static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        [MenuItem("城里还有人/生成桥头原型", priority = 0)]
        public static void BuildAll()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("城里还有人", "先退出 Play 模式再生成。", "好");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            try
            {
                EditorUtility.DisplayProgressBar("城里还有人", "渲染设置…", 0.1f);
                EnsureFolders();
                EnsureUrp();
                ConfigurePlayerSettings();

                EditorUtility.DisplayProgressBar("城里还有人", "材质…", 0.2f);
                Mats.Clear();
                BuildMaterials();
                ProtoTuning tuning = EnsureTuning();

                EditorUtility.DisplayProgressBar("城里还有人", "预制体…", 0.4f);
                var prefabs = BuildPrefabs();
                SinglePrefabObjects prefabList = BuildPrefabList(prefabs);

                EditorUtility.DisplayProgressBar("城里还有人", "场景…", 0.7f);
                BuildScene(prefabs, prefabList);
                AddSceneToBuild();

                AssetDatabase.SaveAssets();
                Selection.activeObject = tuning;
                Debug.Log("[城里还有人] 桥头原型生成好了：Assets/Prototype/Scenes/Bridgehead.unity。按 Play，点「开房」。手感参数在 Assets/Prototype/Resources/ProtoTuning.asset。");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        [MenuItem("城里还有人/选中手感参数", priority = 20)]
        public static void SelectTuning()
        {
            var t = AssetDatabase.LoadAssetAtPath<ProtoTuning>(TuningPath);
            if (t != null) Selection.activeObject = t;
            else EditorUtility.DisplayDialog("城里还有人", "还没生成，先点「生成桥头原型」。", "好");
        }

        // ═════════════ 工程设置 ═════════════

        static void EnsureFolders()
        {
            foreach (string dir in new[] { MatDir, PrefabDir, SceneDir, Root + "/Resources", Root + "/Settings" })
                if (!AssetDatabase.IsValidFolder(dir))
                {
                    string parent = Path.GetDirectoryName(dir).Replace('\\', '/');
                    AssetDatabase.CreateFolder(parent, Path.GetFileName(dir));
                }
        }

        static void EnsureUrp()
        {
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset) return;

            UniversalRenderPipelineAsset asset = null;
            foreach (string guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null) break;
            }

            if (asset == null)
            {
                // 和 URP 自带的「Create > Rendering > URP Asset (with Universal Renderer)」做的是同一件事。
                const string path = Root + "/Settings/ProtoURP.asset";
                asset = UniversalRenderPipelineAsset.Create();
                AssetDatabase.CreateAsset(asset, path);
                ScriptableRendererData rendererData = asset.LoadBuiltinRendererData(RendererType.UniversalRenderer);
                if (rendererData != null && !AssetDatabase.Contains(rendererData))
                    AssetDatabase.AddObjectToAsset(rendererData, asset);
                asset.shadowDistance = 80f;
                EditorUtility.SetDirty(asset);
            }

            GraphicsSettings.defaultRenderPipeline = asset;
            // 新工程的各画质档默认不单独指定管线，会跟随上面这个默认 URP 资源。
            Debug.Log("[城里还有人] 已把渲染管线设为 URP：" + AssetDatabase.GetAssetPath(asset));
        }

        static void ConfigurePlayerSettings()
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true; // 两个窗口一起开时，后台那个也要继续跑
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.forceSingleInstance = false;
            if (string.IsNullOrEmpty(PlayerSettings.productName) || PlayerSettings.productName == "unity")
                PlayerSettings.productName = "城里还有人原型";
        }

        // ═════════════ 材质 ═════════════

        static void BuildMaterials()
        {
            Mat("Ground", new Color(0.45f, 0.5f, 0.32f));
            Mat("Dirt", new Color(0.55f, 0.47f, 0.35f));
            Mat("Riverbed", new Color(0.3f, 0.3f, 0.26f));
            Mat("Concrete", new Color(0.62f, 0.62f, 0.6f));
            Mat("Asphalt", new Color(0.28f, 0.29f, 0.3f));
            Mat("Rail", new Color(0.35f, 0.42f, 0.45f), 0.4f, 0.6f);
            Mat("Wood", new Color(0.6f, 0.42f, 0.25f));
            Mat("WoodDark", new Color(0.4f, 0.28f, 0.18f));
            Mat("TowerRed", new Color(0.78f, 0.18f, 0.15f));
            Mat("Steel", new Color(0.55f, 0.57f, 0.6f), 0.5f, 0.7f);
            Mat("Bucket", new Color(0.25f, 0.5f, 0.85f), 0.3f);
            Mat("CartGreen", new Color(0.2f, 0.45f, 0.3f), 0.3f, 0.2f);
            Mat("Rubber", new Color(0.1f, 0.1f, 0.1f));
            Mat("HornRed", new Color(0.9f, 0.12f, 0.1f), 0.5f);
            Mat("Brass", new Color(0.85f, 0.65f, 0.25f), 0.6f, 0.8f);
            Mat("PanBlack", new Color(0.12f, 0.12f, 0.13f), 0.5f, 0.6f);
            Mat("Zombie", new Color(0.45f, 0.55f, 0.38f));
            Mat("ZombieCloth", new Color(0.35f, 0.32f, 0.4f));
            Mat("Player", new Color(1f, 0.45f, 0.1f));
            Mat("Visor", new Color(0.15f, 0.15f, 0.18f), 0.8f);
            Mat("Sign", new Color(0.2f, 0.4f, 0.75f), 0.4f, 0.5f);
            Mat("Hill", new Color(0.3f, 0.4f, 0.3f));
            Mat("Table", new Color(0.7f, 0.55f, 0.35f));
            Mat("Water", new Color(0.25f, 0.45f, 0.55f), 0.9f);
            TransparentMat("Preview", new Color(1f, 1f, 1f, 0.25f));
            RingMat();
        }

        static Shader LitShader()
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            return s != null ? s : Shader.Find("Standard");
        }

        static Material Mat(string name, Color color, float smoothness = 0.15f, float metallic = 0f)
        {
            string path = $"{MatDir}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(LitShader());
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = LitShader();
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            m.color = color;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(m);
            Mats[name] = m;
            return m;
        }

        static void TransparentMat(string name, Color color)
        {
            Material m = Mat(name, color, 0f);
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null) m.shader = unlit;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            // 等同于在材质面板里把 Surface Type 改成 Transparent。
            SetIf(m, "_Surface", 1f);
            SetIf(m, "_Blend", 0f);
            SetIf(m, "_SrcBlend", (float)BlendMode.SrcAlpha);
            SetIf(m, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            SetIf(m, "_SrcBlendAlpha", (float)BlendMode.One);
            SetIf(m, "_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            SetIf(m, "_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(m);
        }

        static void RingMat()
        {
            string path = $"{MatDir}/NoiseRing.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            // Sprites/Default 用顶点色，LineRenderer 的渐隐颜色能直接生效；URP 下也能画。
            Shader s = Shader.Find("Sprites/Default");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
            if (m == null)
            {
                m = new Material(s);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = s;
            EditorUtility.SetDirty(m);
            Mats["NoiseRing"] = m;
        }

        static void SetIf(Material m, string prop, float v)
        {
            if (m.HasProperty(prop)) m.SetFloat(prop, v);
        }

        static ProtoTuning EnsureTuning()
        {
            var t = AssetDatabase.LoadAssetAtPath<ProtoTuning>(TuningPath);
            if (t == null)
            {
                t = ScriptableObject.CreateInstance<ProtoTuning>();
                AssetDatabase.CreateAsset(t, TuningPath);
            }
            t.noiseRingMaterial = Mats["NoiseRing"];
            t.placePreviewMaterial = Mats["Preview"];
            EditorUtility.SetDirty(t);
            return t;
        }

        static PhysicsMaterial PhysMat(string name, float friction, PhysicsMaterialCombine combine, float bounce = 0f)
        {
            string path = $"{Root}/Settings/{name}.asset";
            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (pm == null)
            {
                pm = new PhysicsMaterial(name);
                AssetDatabase.CreateAsset(pm, path);
            }
            pm.dynamicFriction = friction;
            pm.staticFriction = friction;
            pm.frictionCombine = combine;
            pm.bounciness = bounce;
            EditorUtility.SetDirty(pm);
            return pm;
        }

        // ═════════════ 小工具 ═════════════

        /// <summary>加一个基本体子物件。keepCollider=false 时去掉碰撞体，只当外观。</summary>
        static GameObject Part(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 scale, string mat,
            bool keepCollider = false, Vector3 euler = default)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            if (mat != null && Mats.TryGetValue(mat, out Material m)) go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        static BoxCollider Box(GameObject go, Vector3 center, Vector3 size)
        {
            var b = go.AddComponent<BoxCollider>();
            b.center = center;
            b.size = size;
            return b;
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
        }

        static void AddNetworking(GameObject go, bool clientAuthoritative)
        {
            go.AddComponent<NetworkObject>();
            var nt = go.AddComponent<NetworkTransform>();
            var so = new SerializedObject(nt);
            SerializedProperty p = so.FindProperty("_clientAuthoritative");
            if (p != null) p.boolValue = clientAuthoritative;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static NetworkObject SavePrefab(GameObject go, string name)
        {
            // FishNet 的 NetworkObject 需要在编辑器里记录「是否激活」，平时由它的 OnValidate 做；
            // 脚本创建时保险起见再调用一次（内部方法，找不到就跳过）。
            foreach (NetworkObject nob in go.GetComponentsInChildren<NetworkObject>(true))
            {
                MethodInfo mi = typeof(NetworkObject).GetMethod("ReserializeEditorSetValues", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (mi != null && mi.GetParameters().Length == 2)
                    mi.Invoke(nob, new object[] { true, false });
            }
            string path = $"{PrefabDir}/{name}.prefab";
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return saved.GetComponent<NetworkObject>();
        }

        // ═════════════ 预制体 ═════════════

        class PrefabSet
        {
            public NetworkObject Player, Horn, Pan, Bucket, Cart, Zombie, Board;
            public List<NetworkObject> All => new List<NetworkObject> { Player, Horn, Pan, Bucket, Cart, Zombie, Board };
        }

        static PrefabSet BuildPrefabs()
        {
            return new PrefabSet
            {
                Player = BuildPlayer(),
                Horn = BuildHorn(),
                Pan = BuildPan(),
                Bucket = BuildBucket(),
                Cart = BuildCart(),
                Zombie = BuildZombie(),
                Board = BuildBoard(),
            };
        }

        static NetworkObject BuildPlayer()
        {
            var go = new GameObject("Player");
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.4f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.04f;

            GameObject body = Part(go.transform, PrimitiveType.Capsule, "Body", new Vector3(0f, 0.9f, 0f), new Vector3(0.7f, 0.9f, 0.7f), "Player");
            GameObject visor = Part(go.transform, PrimitiveType.Cube, "Visor", new Vector3(0f, 1.55f, 0.28f), new Vector3(0.45f, 0.14f, 0.12f), "Visor");

            var head = new GameObject("Head").transform;
            head.SetParent(go.transform, false);
            head.localPosition = new Vector3(0f, 1.6f, 0f);
            var cam = head.gameObject.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            cam.fieldOfView = 72f;
            cam.enabled = false;
            var listener = head.gameObject.AddComponent<AudioListener>();
            listener.enabled = false;

            Transform hand = new GameObject("HandAnchor").transform;
            hand.SetParent(head, false);
            hand.localPosition = new Vector3(0.28f, -0.26f, 0.5f);
            Transform twoHand = new GameObject("TwoHandAnchor").transform;
            twoHand.SetParent(head, false);
            twoHand.localPosition = new Vector3(0f, -0.45f, 0.62f);
            Transform beltL = new GameObject("BeltLeft").transform;
            beltL.SetParent(go.transform, false);
            beltL.localPosition = new Vector3(-0.38f, 0.95f, 0.05f);
            Transform beltR = new GameObject("BeltRight").transform;
            beltR.SetParent(go.transform, false);
            beltR.localPosition = new Vector3(0.38f, 0.95f, 0.05f);

            AddNetworking(go, true);
            var pc = go.AddComponent<PlayerController>();
            pc.head = head;
            pc.playerCamera = cam;
            pc.audioListener = listener;
            pc.bodyRenderers = new[] { body.GetComponent<Renderer>() };
            var hands = go.AddComponent<PlayerHands>();
            hands.handAnchor = hand;
            hands.twoHandAnchor = twoHand;
            hands.beltLeft = beltL;
            hands.beltRight = beltR;

            visor.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            SetLayerRecursive(go, PlayerLayer);
            return SavePrefab(go, "Player");
        }

        static T Item<T>(string name, float mass) where T : Grabbable
        {
            var go = new GameObject(name);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.angularDamping = 0.5f;
            AddNetworking(go, true);
            return go.AddComponent<T>();
        }

        static NetworkObject BuildHorn()
        {
            HornItem h = Item<HornItem>("Horn", 0.4f);
            Transform t = h.transform;
            Part(t, PrimitiveType.Sphere, "Bulb", new Vector3(0f, 0f, -0.08f), new Vector3(0.11f, 0.11f, 0.13f), "HornRed");
            Part(t, PrimitiveType.Cylinder, "Tube", new Vector3(0f, 0f, 0.04f), new Vector3(0.045f, 0.08f, 0.045f), "Brass", false, new Vector3(90f, 0f, 0f));
            Part(t, PrimitiveType.Cylinder, "Bell", new Vector3(0f, 0f, 0.14f), new Vector3(0.11f, 0.02f, 0.11f), "Brass", false, new Vector3(90f, 0f, 0f));
            Box(h.gameObject, new Vector3(0f, 0f, 0.02f), new Vector3(0.13f, 0.13f, 0.34f));
            h.displayName = "红喇叭";
            h.surface = SurfaceKind.Metal;
            h.holdOffset = new Vector3(0f, 0f, 0.05f);
            h.gameObject.AddComponent<SurfaceSound>().kind = SurfaceKind.Metal;
            return SavePrefab(h.gameObject, "Horn");
        }

        static NetworkObject BuildPan()
        {
            PanItem p = Item<PanItem>("Pan", 1.1f);
            Transform t = p.transform;
            Part(t, PrimitiveType.Cube, "Handle", new Vector3(0f, 0f, -0.05f), new Vector3(0.035f, 0.025f, 0.26f), "WoodDark");
            Part(t, PrimitiveType.Cylinder, "Pan", new Vector3(0f, 0f, 0.2f), new Vector3(0.28f, 0.018f, 0.28f), "PanBlack");
            Part(t, PrimitiveType.Cylinder, "Rim", new Vector3(0f, 0.02f, 0.2f), new Vector3(0.29f, 0.012f, 0.29f), "PanBlack");
            Box(p.gameObject, new Vector3(0f, 0f, 0.1f), new Vector3(0.29f, 0.06f, 0.56f));
            p.displayName = "平底锅";
            p.surface = SurfaceKind.Metal;
            p.holdOffset = new Vector3(0f, 0.02f, 0.06f);
            p.holdEuler = new Vector3(-15f, 0f, 0f);
            p.gameObject.AddComponent<SurfaceSound>().kind = SurfaceKind.Metal;
            return SavePrefab(p.gameObject, "Pan");
        }

        static NetworkObject BuildBucket()
        {
            BucketItem b = Item<BucketItem>("Bucket", 1.2f);
            Transform t = b.transform;
            Part(t, PrimitiveType.Cylinder, "Body", new Vector3(0f, 0f, 0f), new Vector3(0.36f, 0.2f, 0.36f), "Bucket");
            Part(t, PrimitiveType.Cylinder, "Rim", new Vector3(0f, 0.2f, 0f), new Vector3(0.38f, 0.012f, 0.38f), "Steel");
            Part(t, PrimitiveType.Cube, "HandleL", new Vector3(-0.17f, 0.27f, 0f), new Vector3(0.015f, 0.14f, 0.015f), "Steel");
            Part(t, PrimitiveType.Cube, "HandleR", new Vector3(0.17f, 0.27f, 0f), new Vector3(0.015f, 0.14f, 0.015f), "Steel");
            Part(t, PrimitiveType.Cube, "HandleTop", new Vector3(0f, 0.34f, 0f), new Vector3(0.35f, 0.015f, 0.015f), "Steel");
            GameObject water = Part(t, PrimitiveType.Cylinder, "Water", new Vector3(0f, 0.17f, 0f), new Vector3(0.33f, 0.01f, 0.33f), "Water");
            water.SetActive(false);
            Box(b.gameObject, Vector3.zero, new Vector3(0.36f, 0.4f, 0.36f));
            b.waterVisual = water;
            b.displayName = "空桶";
            b.twoHanded = true;     // 桶占双手：拎着桶不能再挥锅
            b.throwable = false;
            b.surface = SurfaceKind.Metal;
            b.holdOffset = new Vector3(0f, 0.05f, 0.05f);
            b.gameObject.AddComponent<SurfaceSound>().kind = SurfaceKind.Metal;
            return SavePrefab(b.gameObject, "Bucket");
        }

        static NetworkObject BuildCart()
        {
            var go = new GameObject("Cart");
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 30f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            AddNetworking(go, false);
            Cart cart = go.AddComponent<Cart>();
            go.AddComponent<SurfaceSound>().kind = SurfaceKind.Metal;

            PhysicsMaterial glide = PhysMat("CartGlide", 0f, PhysicsMaterialCombine.Minimum);

            // 车底：无摩擦的箱子当「轮子」，前后滚动的阻力和侧向抓地由 Cart.cs 算。
            Box(go, new Vector3(0f, 0.25f, 0f), new Vector3(0.95f, 0.5f, 1.35f)).sharedMaterial = glide;
            // 车板和四周挡板：普通摩擦，桶放上去不会滑走。
            Part(go.transform, PrimitiveType.Cube, "Bed", new Vector3(0f, 0.52f, 0f), new Vector3(1.0f, 0.06f, 1.4f), "CartGreen", true);
            Part(go.transform, PrimitiveType.Cube, "WallL", new Vector3(-0.49f, 0.72f, 0f), new Vector3(0.04f, 0.36f, 1.4f), "CartGreen", true);
            Part(go.transform, PrimitiveType.Cube, "WallR", new Vector3(0.49f, 0.72f, 0f), new Vector3(0.04f, 0.36f, 1.4f), "CartGreen", true);
            Part(go.transform, PrimitiveType.Cube, "WallF", new Vector3(0f, 0.72f, 0.68f), new Vector3(1.0f, 0.36f, 0.04f), "CartGreen", true);
            Part(go.transform, PrimitiveType.Cube, "WallB", new Vector3(0f, 0.72f, -0.68f), new Vector3(1.0f, 0.36f, 0.04f), "CartGreen", true);

            foreach (var wp in new[] { new Vector3(-0.52f, 0.2f, 0.45f), new Vector3(0.52f, 0.2f, 0.45f), new Vector3(-0.52f, 0.2f, -0.45f), new Vector3(0.52f, 0.2f, -0.45f) })
                Part(go.transform, PrimitiveType.Cylinder, "Wheel", wp, new Vector3(0.4f, 0.04f, 0.4f), "Rubber", false, new Vector3(0f, 0f, 90f));

            // 车把：后面一根横杆，左右两段各是一个可以握的把手。
            Part(go.transform, PrimitiveType.Cube, "StrutL", new Vector3(-0.4f, 0.86f, -0.83f), new Vector3(0.03f, 0.03f, 0.32f), "Steel", false, new Vector3(-25f, 0f, 0f));
            Part(go.transform, PrimitiveType.Cube, "StrutR", new Vector3(0.4f, 0.86f, -0.83f), new Vector3(0.03f, 0.03f, 0.32f), "Steel", false, new Vector3(-25f, 0f, 0f));
            Part(go.transform, PrimitiveType.Cylinder, "Bar", new Vector3(0f, 0.95f, -0.98f), new Vector3(0.04f, 0.45f, 0.04f), "Rubber", false, new Vector3(0f, 0f, 90f));
            cart.handles = new CartHandle[2];
            for (int i = 0; i < 2; i++)
            {
                var h = new GameObject(i == 0 ? "HandleLeft" : "HandleRight");
                h.transform.SetParent(go.transform, false);
                h.transform.localPosition = new Vector3(i == 0 ? -0.24f : 0.24f, 0.95f, -0.98f);
                Box(h, Vector3.zero, new Vector3(0.44f, 0.14f, 0.16f));
                var ch = h.AddComponent<CartHandle>();
                ch.cart = cart;
                ch.index = i;
                cart.handles[i] = ch;
            }
            var probe = new GameObject("GroundProbe").transform;
            probe.SetParent(go.transform, false);
            probe.localPosition = new Vector3(0f, 0.08f, 0f);
            cart.groundProbe = probe;
            return SavePrefab(go, "Cart");
        }

        static NetworkObject BuildZombie()
        {
            var go = new GameObject("Zombie");
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.35f;
            AddNetworking(go, false);
            ZombieAI ai = go.AddComponent<ZombieAI>();
            go.AddComponent<SurfaceSound>().kind = SurfaceKind.Flesh;

            Transform body = new GameObject("Body").transform;
            body.SetParent(go.transform, false);
            Part(body, PrimitiveType.Capsule, "Torso", new Vector3(0f, 0.85f, 0f), new Vector3(0.55f, 0.8f, 0.45f), "ZombieCloth");
            Part(body, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.62f, 0.05f), new Vector3(0.32f, 0.34f, 0.32f), "Zombie");
            Part(body, PrimitiveType.Cube, "ArmL", new Vector3(-0.3f, 1.3f, 0.3f), new Vector3(0.1f, 0.1f, 0.6f), "Zombie");
            Part(body, PrimitiveType.Cube, "ArmR", new Vector3(0.3f, 1.3f, 0.3f), new Vector3(0.1f, 0.1f, 0.6f), "Zombie");
            ai.body = body;
            return SavePrefab(go, "Zombie");
        }

        static NetworkObject BuildBoard()
        {
            var go = new GameObject("LooseBoard");
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 8f;
            rb.isKinematic = true;
            AddNetworking(go, false);
            go.AddComponent<LooseBoard>();
            go.AddComponent<SurfaceSound>().kind = SurfaceKind.Wood;
            Part(go.transform, PrimitiveType.Cube, "Plank1", new Vector3(-0.66f, 0.7f, 0f), new Vector3(0.62f, 1.4f, 0.05f), "Wood");
            Part(go.transform, PrimitiveType.Cube, "Plank2", new Vector3(0f, 0.68f, 0f), new Vector3(0.62f, 1.36f, 0.05f), "WoodDark");
            Part(go.transform, PrimitiveType.Cube, "Plank3", new Vector3(0.66f, 0.72f, 0f), new Vector3(0.62f, 1.44f, 0.05f), "Wood");
            Part(go.transform, PrimitiveType.Cube, "Cross", new Vector3(0f, 0.7f, -0.04f), new Vector3(2.0f, 0.12f, 0.04f), "WoodDark");
            Box(go, new Vector3(0f, 0.7f, 0f), new Vector3(2.0f, 1.4f, 0.1f));
            return SavePrefab(go, "LooseBoard");
        }

        static SinglePrefabObjects BuildPrefabList(PrefabSet set)
        {
            var list = AssetDatabase.LoadAssetAtPath<SinglePrefabObjects>(PrefabListPath);
            if (list == null)
            {
                list = ScriptableObject.CreateInstance<SinglePrefabObjects>();
                AssetDatabase.CreateAsset(list, PrefabListPath);
            }
            list.Clear();
            list.AddObjects(set.All, checkForDuplicates: true, initializeAdded: false);
            EditorUtility.SetDirty(list);
            return list;
        }

        // ═════════════ 场景 ═════════════
        // 坐标：河沿 X 方向流，河面 z∈[-12,12]。桥面 y=4，x∈[-3,3]，z∈[-14,14]。
        // 北岸 z>12 是出生点；南坡下 z∈[-32,-14]；南岸西边有一片河滩通到水里；红水塔在南岸西侧。

        const float DeckY = 4f;
        const float DeckHalfLen = 14f;
        const float RampLen = 18f;

        static void BuildScene(PrefabSet set, SinglePrefabObjects prefabList)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 光照和氛围：低饱和、清楚的大色块。
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.85f);
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.5f, 0.52f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.3f, 0.28f, 0.25f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.72f, 0.76f, 0.78f);
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 170f;
            RenderSettings.skybox = null;

            Transform world = new GameObject("World").transform;
            BuildTerrain(world);
            BuildBridge(world);
            BuildBeachAndTower(world);
            BuildProps(world);

            // 没进房间时俯瞰桥头的相机。
            var menuCam = new GameObject("MenuCamera");
            menuCam.tag = "MainCamera";
            var cam = menuCam.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
            cam.farClipPlane = 400f;
            menuCam.AddComponent<AudioListener>();
            menuCam.transform.position = new Vector3(22f, 16f, 40f);
            menuCam.transform.LookAt(new Vector3(-4f, 0f, -6f));

            // 联网物件标记：服务器启动时按标记生成。
            Transform markers = new GameObject("SpawnMarkers").transform;
            Marker(markers, set.Horn, new Vector3(2.6f, 0.95f, 36.2f), 90f);
            Marker(markers, set.Pan, new Vector3(3.3f, 0.95f, 35.8f), 70f);
            Marker(markers, set.Cart, new Vector3(-13.5f, 0.05f, -28f), 20f);
            Marker(markers, set.Bucket, new Vector3(-12.6f, 0.25f, -24.6f), 0f);
            Marker(markers, set.Bucket, new Vector3(-12.2f, 0.25f, -23.4f), 0f);
            Marker(markers, set.Zombie, new Vector3(-1.2f, DeckY + 0.05f, -4f), 160f);
            Marker(markers, set.Zombie, new Vector3(1.4f, DeckY + 0.05f, 2.5f), 30f);
            Marker(markers, set.Zombie, new Vector3(0f, DeckY + 0.05f, 9f), 200f);
            Marker(markers, set.Board, new Vector3(-8f, 0f, -23f), 90f);

            // 玩家出生点：北岸桥头，面朝桥。
            Transform spawns = new GameObject("PlayerSpawns").transform;
            var spawnList = new List<Transform>();
            for (int i = 0; i < 4; i++)
            {
                var s = new GameObject("Spawn" + i).transform;
                s.SetParent(spawns, false);
                s.position = new Vector3(-1.5f + i * 1.2f, 0.1f, 38f + (i % 2) * 0.8f);
                s.rotation = Quaternion.Euler(0f, 180f, 0f);
                spawnList.Add(s);
            }

            // 网络：NetworkManager（Tugboat 传输、各个 Manager 会在运行时自动补上）+ 原型入口。
            var nmGo = new GameObject("NetworkManager");
            var nm = nmGo.AddComponent<NetworkManager>();
            nm.SpawnablePrefabs = prefabList;
            var boot = nmGo.AddComponent<ProtoNetworkBootstrap>();
            boot.networkManager = nm;
            boot.playerPrefab = set.Player;
            boot.playerSpawns = spawnList.ToArray();
            boot.menuCamera = menuCam;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        static void Marker(Transform parent, NetworkObject prefab, Vector3 pos, float yaw)
        {
            var go = new GameObject("Spawn_" + prefab.name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<SpawnMarker>().prefab = prefab;
        }

        /// <summary>一块静态方块（带碰撞体），中心和尺寸都是世界坐标。</summary>
        static GameObject Block(Transform parent, string name, Vector3 center, Vector3 size, string mat, float pitch = 0f, SurfaceKind? surface = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = Quaternion.Euler(pitch, 0f, 0f);
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = Mats[mat];
            go.isStatic = true;
            if (surface.HasValue) go.AddComponent<SurfaceSound>().kind = surface.Value;
            return go;
        }

        /// <summary>顶面从 (z0, y0) 斜到 (z1, y1) 的坡，宽度 width，中心 x。</summary>
        static GameObject Slope(Transform parent, string name, float x, float width, float z0, float y0, float z1, float y1, float thickness, string mat)
        {
            float dz = z1 - z0, dy = y1 - y0;
            float len = Mathf.Sqrt(dz * dz + dy * dy);
            // 物件的 forward 指向 (0, dy, dz)；Euler 的 X 角为正时 forward 向下。
            float pitch = -Mathf.Atan2(dy, Mathf.Abs(dz)) * Mathf.Rad2Deg;
            float yaw = dz >= 0f ? 0f : 180f;
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 topMid = new Vector3(x, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
            Vector3 center = topMid - rot * Vector3.up * (thickness * 0.5f);

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center, rot);
            go.transform.localScale = new Vector3(width, thickness, len + 0.4f);
            go.GetComponent<Renderer>().sharedMaterial = Mats[mat];
            go.isStatic = true;
            return go;
        }

        static void BuildTerrain(Transform world)
        {
            Transform t = new GameObject("Terrain").transform;
            t.SetParent(world, false);
            // 北岸
            Block(t, "NorthBank", new Vector3(0f, -1.5f, 46f), new Vector3(140f, 3f, 68f), "Ground");
            // 南岸：东半边整块；西半边留出河滩的位置。
            Block(t, "SouthBankEast", new Vector3(31f, -1.5f, -46f), new Vector3(78f, 3f, 68f), "Ground");
            Block(t, "SouthBankWest", new Vector3(-39f, -1.5f, -48f), new Vector3(62f, 3f, 64f), "Ground");
            Block(t, "SouthBankFarWest", new Vector3(-55f, -1.5f, -14f), new Vector3(30f, 3f, 4f), "Ground");
            // 河床和河面（河面只是外观，人掉下去会落到河床上，从河滩走上来）
            Block(t, "Riverbed", new Vector3(0f, -2.75f, 0f), new Vector3(140f, 0.5f, 26f), "Riverbed");
            GameObject water = GameObject.CreatePrimitive(PrimitiveType.Cube);
            water.name = "River";
            water.transform.SetParent(t, false);
            water.transform.position = new Vector3(0f, -1.05f, 0f);
            water.transform.localScale = new Vector3(140f, 0.1f, 24f);
            water.GetComponent<Renderer>().sharedMaterial = Mats["Water"];
            Object.DestroyImmediate(water.GetComponent<Collider>());
            // 河的整条北岸都能打水（站在岸边对着河）。
            var riverSource = new GameObject("RiverWater");
            riverSource.transform.SetParent(t, false);
            riverSource.transform.position = new Vector3(0f, -1.2f, 0f);
            var rsBox = riverSource.AddComponent<BoxCollider>();
            rsBox.isTrigger = true;
            rsBox.size = new Vector3(140f, 0.6f, 24f);
            riverSource.AddComponent<WaterSource>();

            // 远处的山，给个方向感
            Part(t, PrimitiveType.Sphere, "HillN", new Vector3(-40f, -6f, 110f), new Vector3(90f, 30f, 40f), "Hill");
            Part(t, PrimitiveType.Sphere, "HillS", new Vector3(30f, -8f, -110f), new Vector3(110f, 34f, 40f), "Hill");
            Part(t, PrimitiveType.Sphere, "HillW", new Vector3(-110f, -8f, -20f), new Vector3(40f, 30f, 120f), "Hill");
        }

        static void BuildBridge(Transform world)
        {
            Transform b = new GameObject("Bridge").transform;
            b.SetParent(world, false);
            float halfW = 3f;
            Block(b, "Deck", new Vector3(0f, DeckY - 0.25f, 0f), new Vector3(halfW * 2f, 0.5f, DeckHalfLen * 2f + 0.4f), "Asphalt");
            Block(b, "PierN", new Vector3(0f, 0.5f, 7f), new Vector3(5f, 6.5f, 1.2f), "Concrete");
            Block(b, "PierS", new Vector3(0f, 0.5f, -7f), new Vector3(5f, 6.5f, 1.2f), "Concrete");

            // 坡道：北坡 z 14→32，南坡 z -14→-32，各下降 4 米，约 12.5 度。满载的车会自己溜。
            Slope(b, "RampNorth", 0f, halfW * 2f, DeckHalfLen, DeckY, DeckHalfLen + RampLen, 0f, 0.5f, "Asphalt");
            Slope(b, "RampSouth", 0f, halfW * 2f, -DeckHalfLen, DeckY, -DeckHalfLen - RampLen, 0f, 0.5f, "Asphalt");
            // 坡下的土堤，让坡道下面不是空的
            Slope(b, "EmbankN", 0f, halfW * 2f + 2f, DeckHalfLen - 2f, DeckY - 0.4f, DeckHalfLen + RampLen, -0.4f, 4f, "Dirt");
            Slope(b, "EmbankS", 0f, halfW * 2f + 2f, -DeckHalfLen + 2f, DeckY - 0.4f, -DeckHalfLen - RampLen, -0.4f, 4f, "Dirt");

            // 栏杆：金属，锅敲上去很响。
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (halfW + 0.08f);
                Block(b, side < 0 ? "RailDeckW" : "RailDeckE", new Vector3(x, DeckY + 0.55f, 0f), new Vector3(0.12f, 1.1f, DeckHalfLen * 2f), "Rail", 0f, SurfaceKind.Metal);
                GameObject rn = Slope(b, "RailRampN", x, 0.12f, DeckHalfLen, DeckY + 1.1f, DeckHalfLen + RampLen, 1.1f, 1.1f, "Rail");
                rn.AddComponent<SurfaceSound>().kind = SurfaceKind.Metal;
                GameObject rs = Slope(b, "RailRampS", x, 0.12f, -DeckHalfLen, DeckY + 1.1f, -DeckHalfLen - RampLen, 1.1f, 1.1f, "Rail");
                rs.AddComponent<SurfaceSound>().kind = SurfaceKind.Metal;
            }
        }

        static void BuildBeachAndTower(Transform world)
        {
            Transform t = new GameObject("BeachAndTower").transform;
            t.SetParent(world, false);
            // 河滩：南岸西边，从 y=0 (z=-16) 缓缓下到河床 (z=-10)。
            Slope(t, "Beach", -24f, 32f, -16f, 0f, -9.5f, -2.5f, 1.5f, "Dirt");

            // 河滩小路的篱笆：x=-8 一排，挡住从南坡脚直插河滩的近路（绕去南边公路就能过），中间那块是松木板（在 SpawnMarkers 里，锅敲两下就倒）。
            for (float z = -29.5f; z <= -16.5f; z += 2.1f)
            {
                if (z > -24.5f && z < -21.5f) continue; // 留给松木板
                Block(t, "Fence", new Vector3(-8f, 0.7f, z), new Vector3(0.08f, 1.4f, 2f), "WoodDark", 0f, SurfaceKind.Wood);
            }

            // 红色高脚水塔
            Vector3 tower = new Vector3(-22f, 0f, -28f);
            foreach (var o in new[] { new Vector3(-1.4f, 0f, -1.4f), new Vector3(1.4f, 0f, -1.4f), new Vector3(-1.4f, 0f, 1.4f), new Vector3(1.4f, 0f, 1.4f) })
                Block(t, "TowerLeg", tower + o + new Vector3(0f, 3.5f, 0f), new Vector3(0.3f, 7f, 0.3f), "Steel", 0f, SurfaceKind.Metal);
            Block(t, "TowerTank", tower + new Vector3(0f, 8.5f, 0f), new Vector3(4.2f, 3.2f, 4.2f), "TowerRed", 0f, SurfaceKind.Metal);
            Block(t, "TowerRoof", tower + new Vector3(0f, 10.4f, 0f), new Vector3(3.2f, 0.6f, 3.2f), "TowerRed", 0f, SurfaceKind.Metal);
            Block(t, "TowerPipe", tower + new Vector3(1.6f, 3.6f, 1.6f), new Vector3(0.18f, 7f, 0.18f), "Steel", 0f, SurfaceKind.Metal);
            // 塔下的水槽：在这儿对着桶左键装水。
            GameObject trough = Block(t, "Trough", tower + new Vector3(3.2f, 0.35f, 3.2f), new Vector3(1.6f, 0.7f, 0.8f), "Steel", 0f, SurfaceKind.Metal);
            var src = new GameObject("TowerWater");
            src.transform.SetParent(t, false);
            src.transform.position = trough.transform.position + Vector3.up * 0.3f;
            var box = src.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(1.6f, 0.8f, 0.8f);
            src.AddComponent<WaterSource>();
        }

        static void BuildProps(Transform world)
        {
            Transform t = new GameObject("Props").transform;
            t.SetParent(world, false);
            // 北岸桥头的桌子，上面放喇叭和锅
            Block(t, "TableTop", new Vector3(3f, 0.85f, 36f), new Vector3(1.6f, 0.1f, 0.9f), "Table", 0f, SurfaceKind.Wood);
            foreach (var o in new[] { new Vector3(-0.7f, 0f, -0.35f), new Vector3(0.7f, 0f, -0.35f), new Vector3(-0.7f, 0f, 0.35f), new Vector3(0.7f, 0f, 0.35f) })
                Block(t, "TableLeg", new Vector3(3f, 0.4f, 36f) + o, new Vector3(0.08f, 0.8f, 0.08f), "WoodDark");

            // 南坡下的路牌：铁的，锅敲上去整条桥都听得见
            Block(t, "SignPole", new Vector3(4.6f, 1.3f, -35f), new Vector3(0.1f, 2.6f, 0.1f), "Steel", 0f, SurfaceKind.Metal);
            Block(t, "SignPlate", new Vector3(4.6f, 2.4f, -35f), new Vector3(1.2f, 0.7f, 0.05f), "Sign", 0f, SurfaceKind.Metal);

            // 南坡下一段路，通往水塔
            // 路面只是外观（去掉碰撞体），免得 2 厘米的边把车轮卡住。
            Object.DestroyImmediate(Block(t, "RoadSouth", new Vector3(-8f, 0.005f, -35f), new Vector3(30f, 0.01f, 4f), "Asphalt").GetComponent<Collider>());
            Object.DestroyImmediate(Block(t, "RoadNorth", new Vector3(0f, 0.005f, 42f), new Vector3(6f, 0.01f, 20f), "Asphalt").GetComponent<Collider>());

            // 倒扣的空桶这类「有人来过」的痕迹，原型先放一个箱子
            Block(t, "Crate", new Vector3(-5f, 0.4f, 34f), new Vector3(0.8f, 0.8f, 0.8f), "Wood", 0f, SurfaceKind.Wood);
        }

        static void AddSceneToBuild()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
