using FishNet.Connection;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;

namespace TownProto
{
    /// <summary>
    /// 手上只学三个动作：E 伸手，左键用，右键松手（点一下放下，长按蓄力再松开扔）。
    /// 手里一件，腰上挂两件小物，滚轮切换。大件占双手。握住车把时小件先挂回腰上。
    ///
    /// 所有「改变世界」的请求都走本对象的 ServerRpc（玩家自己拥有这个对象，不用开 RequireOwnership=false），
    /// 服务器校验距离和归属后再执行，结果用 TargetRpc 回给本人。
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerHands : NetworkBehaviour
    {
        [Header("锚点（生成器自动填写）")]
        public Transform handAnchor;
        public Transform twoHandAnchor;
        public Transform beltLeft;
        public Transform beltRight;

        PlayerController _pc;

        // 本机状态（只在自己这台机器上有意义）
        Grabbable _hand;
        readonly Grabbable[] _belt = new Grabbable[2];
        bool _pickupPending;
        float _pickupPendingSince;
        Cart _cart;
        int _cartHandle = -1;
        float _cartSendTimer;
        float _altDownTime = -1f;
        float _lastScroll;
        float _lastKick;
        float _handAssignedAt = -10f;

        // 准星
        Grabbable _aimItem;
        CartHandle _aimHandle;
        bool _hasPlaceTarget;
        Vector3 _placePoint;
        Quaternion _placeRotation;
        GameObject _placePreview;

        // 提示
        string _hint;
        float _hintUntil;
        float _grabbedFlashUntil;
        bool _showHelp = true;

        public Grabbable HandItem => _hand;
        public bool IsGrippingCart => _cart != null;
        public Transform AimTransform => _pc != null && _pc.playerCamera != null ? _pc.playerCamera.transform : transform;

        void Awake() => _pc = GetComponent<PlayerController>();

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (IsOwner) ShowHint("E 伸手拿 · 左键用 · 右键放（长按扔）· H 隐藏说明", 6f);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (_placePreview != null) Destroy(_placePreview);
        }

        // ═════════════ 本机：输入 ═════════════

        void Update()
        {
            if (!IsOwner) return;
            ValidateHeldReferences();
            if (ProtoInput.HelpDown) _showHelp = !_showHelp;

            UpdateAim();

            if (!_pc.CursorLocked)
            {
                UpdatePlacePreview(false);
                return;
            }

            if (ProtoInput.InteractDown) OnInteract();
            HandleScroll();
            HandleUse();
            HandleAlt();
            UpdatePlacePreview(_hand != null && _cart == null && _hasPlaceTarget);
            SendCartTarget();
        }

        void LateUpdate()
        {
            if (!IsOwner) return;
            // 拿着的东西每帧摆到手上；腰上两件挂在腰两侧。
            if (_hand != null && _hand.IsOwner)
            {
                Transform a = _hand.twoHanded ? twoHandAnchor : handAnchor;
                Quaternion rot = a.rotation * Quaternion.Euler(_hand.holdEuler) * _hand.OwnerAnimRotation;
                Vector3 pos = a.TransformPoint(_hand.holdOffset + _hand.OwnerAnimOffset);
                _hand.transform.SetPositionAndRotation(pos, rot);
            }
            PlaceOnBelt(_belt[0], beltLeft);
            PlaceOnBelt(_belt[1], beltRight);
        }

        static void PlaceOnBelt(Grabbable g, Transform anchor)
        {
            if (g == null || !g.IsOwner || anchor == null) return;
            g.transform.SetPositionAndRotation(anchor.position, anchor.rotation * Quaternion.Euler(g.holdEuler));
        }

        /// <summary>服务器那边如果把东西收走了（比如断线重连、被别的逻辑释放），本机也松开引用。</summary>
        void ValidateHeldReferences()
        {
            int me = LocalConnection != null ? LocalConnection.ClientId : -2;
            // 拿到东西的回执有时比「谁拿着」的同步先到，给 1 秒宽限，免得刚拿到又被清掉。
            if (_hand != null && _hand.HolderId != me && !_pickupPending && Time.time - _handAssignedAt > 1f) _hand = null;
            for (int i = 0; i < _belt.Length; i++)
                if (_belt[i] != null && _belt[i].HolderId != me) _belt[i] = null;
            if (_pickupPending && Time.time - _pickupPendingSince > 2f) _pickupPending = false;
        }

        void UpdateAim()
        {
            _aimItem = null;
            _aimHandle = null;
            _hasPlaceTarget = false;
            ProtoTuning t = ProtoTuning.I;
            Transform cam = AimTransform;
            int mask = ~(1 << 2); // 玩家都在 Ignore Raycast 层，不会挡住自己的准星
            float range = Mathf.Max(t.reach, t.placeRange);
            if (!Physics.SphereCast(cam.position, t.aimRadius, cam.forward, out RaycastHit hit, range, mask, QueryTriggerInteraction.Ignore))
                return;

            if (hit.distance <= t.reach)
            {
                var handle = hit.collider.GetComponent<CartHandle>();
                if (handle != null) _aimHandle = handle;
                else
                {
                    var g = hit.collider.GetComponentInParent<Grabbable>();
                    if (g != null && !g.IsHeld) _aimItem = g;
                }
            }

            // 放下的落点：朝上的表面才能放，比如地面、桌面、车板。
            if (_hand != null && hit.distance <= t.placeRange && hit.normal.y > 0.55f && _aimItem == null && _aimHandle == null)
            {
                _hasPlaceTarget = true;
                _placePoint = hit.point + hit.normal * 0.02f + Vector3.up * _hand.HalfHeight;
                Vector3 flat = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
                if (flat.sqrMagnitude < 0.001f) flat = transform.forward;
                // 落在车上时跟车的朝向对齐，看起来更像「放进车里」。
                var cart = hit.collider.GetComponentInParent<Cart>();
                Vector3 fwd = cart != null ? cart.transform.forward : flat.normalized;
                _placeRotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0f, _hand.holdEuler.y, 0f);
            }
        }

        void OnInteract()
        {
            if (_cart != null)
            {
                ReleaseCart();
                return;
            }

            if (_aimHandle != null)
            {
                TryGripCart(_aimHandle);
                return;
            }

            if (_aimItem != null)
            {
                TryPickup(_aimItem);
                return;
            }
        }

        void TryPickup(Grabbable target)
        {
            if (_pickupPending) return;
            if (_hand != null)
            {
                if (_hand.twoHanded)
                {
                    ShowHint($"先放下{_hand.displayName}（右键）");
                    return;
                }
                int free = FreeBeltSlot();
                if (free < 0)
                {
                    ShowHint("手和腰都满了，先右键丢一件");
                    return;
                }
                // 手里的小件先挂到腰上，腾出手。
                _belt[free] = _hand;
                _hand = null;
            }

            _pickupPending = true;
            _pickupPendingSince = Time.time;
            ServerRequestPickup(target.NetworkObject);
        }

        int FreeBeltSlot()
        {
            for (int i = 0; i < _belt.Length; i++)
                if (_belt[i] == null) return i;
            return -1;
        }

        void HandleScroll()
        {
            float s = ProtoInput.Scroll;
            if (Mathf.Abs(s) < 0.01f || Time.time - _lastScroll < ProtoTuning.I.scrollCooldown) return;
            if (_cart != null) return;
            if (_hand != null && _hand.twoHanded)
            {
                ShowHint($"{_hand.displayName}占着双手，先放下才能换");
                return;
            }
            _lastScroll = Time.time;
            // [手, 腰左, 腰右] 轮转
            if (s > 0f)
            {
                Grabbable tmp = _hand;
                _hand = _belt[0];
                _belt[0] = _belt[1];
                _belt[1] = tmp;
            }
            else
            {
                Grabbable tmp = _hand;
                _hand = _belt[1];
                _belt[1] = _belt[0];
                _belt[0] = tmp;
            }
        }

        void HandleUse()
        {
            if (_hand == null || !_hand.IsOwner) return;
            if (ProtoInput.UseDown) _hand.OwnerUseDown(this);
            if (ProtoInput.UseHeld) _hand.OwnerUseHeld(this);
            if (ProtoInput.UseUp) _hand.OwnerUseUp(this);
        }

        void HandleAlt()
        {
            if (_cart != null)
            {
                if (ProtoInput.AltDown) ReleaseCart();
                return;
            }
            if (_hand == null)
            {
                _altDownTime = -1f;
                return;
            }

            if (ProtoInput.AltDown) _altDownTime = Time.time;
            if (ProtoInput.AltUp && _altDownTime >= 0f)
            {
                float held = Time.time - _altDownTime;
                _altDownTime = -1f;
                ProtoTuning t = ProtoTuning.I;
                if (held > t.tapThreshold && _hand.throwable && !_hand.twoHanded)
                {
                    float k = Mathf.Clamp01((held - t.tapThreshold) / t.throwChargeTime);
                    float speed = Mathf.Lerp(t.throwMinSpeed, t.throwMaxSpeed, k);
                    Transform cam = AimTransform;
                    Vector3 dir = (cam.forward + Vector3.up * 0.08f).normalized;
                    ReleaseHand(_hand.transform.position, _hand.transform.rotation, dir * speed + _pc.Velocity * 0.6f);
                }
                else if (_hasPlaceTarget)
                {
                    ReleaseHand(_placePoint, _placeRotation, Vector3.zero);
                }
                else
                {
                    // 没对着能放的表面：在身前松手，自然落下。
                    Transform cam = AimTransform;
                    Vector3 p = cam.position + cam.forward * 0.7f + Vector3.down * 0.3f;
                    ReleaseHand(p, Quaternion.LookRotation(transform.forward, Vector3.up), _pc.Velocity * 0.5f);
                }
            }
        }

        public float ThrowCharge
        {
            get
            {
                if (_altDownTime < 0f || _hand == null || !_hand.throwable || _hand.twoHanded) return 0f;
                ProtoTuning t = ProtoTuning.I;
                float held = Time.time - _altDownTime;
                return held <= t.tapThreshold ? 0f : Mathf.Clamp01((held - t.tapThreshold) / t.throwChargeTime);
            }
        }

        void ReleaseHand(Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            Grabbable g = _hand;
            _hand = null;
            if (g == null) return;
            // 本机先把它摆到落点，等服务器接手时不会闪一下。
            g.transform.SetPositionAndRotation(position, rotation);
            ServerRelease(g.NetworkObject, position, rotation, velocity);
        }

        void UpdatePlacePreview(bool show)
        {
            if (!show)
            {
                if (_placePreview != null) _placePreview.SetActive(false);
                return;
            }
            if (_placePreview == null)
            {
                _placePreview = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _placePreview.name = "PlacePreview";
                Destroy(_placePreview.GetComponent<Collider>());
                var r = _placePreview.GetComponent<Renderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (ProtoTuning.I.placePreviewMaterial != null) r.sharedMaterial = ProtoTuning.I.placePreviewMaterial;
            }
            _placePreview.SetActive(true);
            Bounds b = _hand.RenderBounds;
            _placePreview.transform.SetPositionAndRotation(_placePoint, _placeRotation);
            _placePreview.transform.localScale = new Vector3(Mathf.Max(0.1f, b.size.x), Mathf.Max(0.05f, b.size.y), Mathf.Max(0.1f, b.size.z));
        }

        // ═════════════ 本机：车把 ═════════════

        void TryGripCart(CartHandle handle)
        {
            if (_hand != null)
            {
                if (_hand.twoHanded)
                {
                    ShowHint($"手里有{_hand.displayName}，先放下再握车把");
                    return;
                }
                int free = FreeBeltSlot();
                if (free < 0)
                {
                    ShowHint("腰上没地方挂了，先腾一只手");
                    return;
                }
                _belt[free] = _hand;
                _hand = null;
            }
            ServerGripCart(handle.cart.NetworkObject, handle.index);
        }

        void ReleaseCart()
        {
            if (_cart == null) return;
            ServerReleaseCart(_cart.NetworkObject);
            _cart = null;
            _cartHandle = -1;
        }

        /// <summary>Cart 在车把归属变化时通知本机（SyncVar 回调里调用）。</summary>
        public void OwnerOnCartGripChanged(Cart cart, int handleIndex, bool gripped, bool byServer)
        {
            if (gripped)
            {
                _cart = cart;
                _cartHandle = handleIndex;
                ShowHint("握住车把了。走动就推拉，右键或 E 松手", 2.5f);
            }
            else if (_cart == cart)
            {
                _cart = null;
                _cartHandle = -1;
                if (byServer) ShowHint("车把脱手了", 2f);
            }
        }

        void SendCartTarget()
        {
            if (_cart == null) return;
            _cartSendTimer -= Time.deltaTime;
            if (_cartSendTimer > 0f) return;
            _cartSendTimer = 1f / 30f;
            ProtoTuning t = ProtoTuning.I;
            Vector3 flat = transform.forward;
            Vector3 target = transform.position + Vector3.up * t.handleHoldHeight + flat * t.handleHoldDistance;
            ServerCartTarget(_cart.NetworkObject, _cartHandle, target);
        }

        // ═════════════ 本机：踢 ═════════════

        public void RequestKick(Grabbable g, Vector3 impulse)
        {
            if (Time.time - _lastKick < 0.4f) return;
            _lastKick = Time.time;
            ServerKick(g.NetworkObject, impulse);
        }

        // ═════════════ 服务器 RPC ═════════════

        bool ServerCloseEnough(Vector3 point, float slack)
        {
            return Vector3.Distance(transform.position + Vector3.up * 1.2f, point) <= ProtoTuning.I.reach + slack;
        }

        [ServerRpc]
        void ServerRequestPickup(NetworkObject itemNob)
        {
            bool ok = false;
            string reason = "";
            Grabbable g = itemNob != null ? itemNob.GetComponent<Grabbable>() : null;
            if (g == null) reason = "够不着";
            else if (g.IsHeld) reason = "被别人先拿走了";
            else if (!ServerCloseEnough(g.transform.position, 1.5f)) reason = "太远了";
            else ok = g.ServerTryPickup(Owner);
            TargetPickupResult(Owner, itemNob, ok, reason);
        }

        [TargetRpc]
        void TargetPickupResult(NetworkConnection conn, NetworkObject itemNob, bool ok, string reason)
        {
            _pickupPending = false;
            if (!ok)
            {
                if (!string.IsNullOrEmpty(reason)) ShowHint(reason);
                ProtoAudio.PlayAt(ProtoSound.Deny, transform.position, 0.4f);
                return;
            }
            Grabbable g = itemNob != null ? itemNob.GetComponent<Grabbable>() : null;
            if (g == null) return;
            if (_hand != null)
            {
                // 理论上不会发生：等待期间手里又有了东西，就挂到腰上或直接放掉。
                int free = FreeBeltSlot();
                if (free >= 0 && _hand.IsSmall) _belt[free] = _hand;
                else ReleaseHand(_hand.transform.position, _hand.transform.rotation, Vector3.zero);
            }
            _hand = g;
            _handAssignedAt = Time.time;
        }

        [ServerRpc]
        void ServerRelease(NetworkObject itemNob, Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            Grabbable g = itemNob != null ? itemNob.GetComponent<Grabbable>() : null;
            if (g == null || g.HolderId != Owner.ClientId) return;
            // 落点不能离人太远（防作弊，也防网络抖动把东西甩飞）。
            Vector3 origin = transform.position + Vector3.up * 1.2f;
            Vector3 offset = position - origin;
            float maxDist = ProtoTuning.I.placeRange + 1.5f;
            if (offset.magnitude > maxDist) position = origin + offset.normalized * maxDist;
            velocity = Vector3.ClampMagnitude(velocity, ProtoTuning.I.throwMaxSpeed + 8f);
            g.ServerRelease(position, rotation, velocity);
        }

        [ServerRpc]
        void ServerKick(NetworkObject itemNob, Vector3 impulse)
        {
            Grabbable g = itemNob != null ? itemNob.GetComponent<Grabbable>() : null;
            if (g == null || !g.Kickable || !ServerCloseEnough(g.transform.position, 1f)) return;
            g.ServerKick(Vector3.ClampMagnitude(impulse, 6f));
        }

        [ServerRpc]
        void ServerGripCart(NetworkObject cartNob, int handleIndex)
        {
            Cart cart = cartNob != null ? cartNob.GetComponent<Cart>() : null;
            if (cart == null) return;
            string reason = cart.ServerTryGrip(handleIndex, Owner, this);
            if (!string.IsNullOrEmpty(reason)) TargetHint(Owner, reason);
        }

        [ServerRpc]
        void ServerReleaseCart(NetworkObject cartNob)
        {
            Cart cart = cartNob != null ? cartNob.GetComponent<Cart>() : null;
            if (cart != null) cart.ServerReleaseAllFor(Owner.ClientId, false);
        }

        [ServerRpc]
        void ServerCartTarget(NetworkObject cartNob, int handleIndex, Vector3 target, Channel channel = Channel.Unreliable)
        {
            Cart cart = cartNob != null ? cartNob.GetComponent<Cart>() : null;
            if (cart != null) cart.ServerSetTarget(handleIndex, Owner.ClientId, target);
        }

        [TargetRpc]
        public void TargetHint(NetworkConnection conn, string message) => ShowHint(message);

        /// <summary>被丧尸抓了一下：推开，松开车把，屏幕闪红。</summary>
        [TargetRpc]
        public void TargetGrabbed(NetworkConnection conn, Vector3 push)
        {
            _pc.AddKnockback(push);
            _grabbedFlashUntil = Time.time + 0.5f;
            if (_cart != null) ReleaseCart();
            ShowHint("被抓了一下！", 1.5f);
        }

        // ═════════════ 界面（IMGUI，原型够用） ═════════════

        public void ShowHint(string message, float seconds = 2.2f)
        {
            _hint = message;
            _hintUntil = Time.time + seconds;
        }

        void OnGUI()
        {
            if (!IsOwner) return;
            float s = Screen.height / 720f;
            var center = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(18 * s) };
            var small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, fontSize = Mathf.RoundToInt(14 * s) };
            float w = Screen.width, h = Screen.height;

            if (Time.time < _grabbedFlashUntil)
            {
                Color old = GUI.color;
                GUI.color = new Color(0.8f, 0f, 0f, 0.35f * (_grabbedFlashUntil - Time.time) / 0.5f);
                GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
                GUI.color = old;
            }

            // 准星
            GUI.Label(new Rect(w / 2 - 10, h / 2 - 12, 20, 24), "·", center);

            // 准星下方一条短提示
            string prompt = BuildPrompt();
            if (!string.IsNullOrEmpty(prompt))
                ShadowLabel(new Rect(0, h / 2 + 18 * s, w, 30 * s), prompt, center);

            // 蓄力条
            float charge = ThrowCharge;
            if (charge > 0f)
            {
                var bar = new Rect(w / 2 - 60 * s, h / 2 + 50 * s, 120 * s, 6 * s);
                GUI.DrawTexture(bar, Texture2D.grayTexture);
                GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * charge, bar.height), Texture2D.whiteTexture);
            }

            // 临时提示
            if (Time.time < _hintUntil && !string.IsNullOrEmpty(_hint))
                ShadowLabel(new Rect(0, h * 0.68f, w, 30 * s), _hint, center);

            // 手和腰
            string handText = _cart != null ? "车把" : (_hand != null ? _hand.displayName : "空");
            string beltText = $"{(_belt[0] != null ? _belt[0].displayName : "—")}  {(_belt[1] != null ? _belt[1].displayName : "—")}";
            ShadowLabel(new Rect(16 * s, h - 40 * s, w, 30 * s), $"手：{handText}    腰：{beltText}", small);

            if (_showHelp)
            {
                ShadowLabel(new Rect(16 * s, 16 * s, w, 200 * s),
                    "WASD 走 · Shift 跑 · 空格 跳\n" +
                    "E 伸手（拿东西 / 握车把 / 再按松开车把）\n" +
                    "左键 用手里的东西 · 右键 点一下放下，长按再松开扔\n" +
                    "滚轮 手和腰上的小件换着拿 · Esc 放开鼠标 · H 隐藏说明", small);
            }
        }

        string BuildPrompt()
        {
            if (_cart != null) return "右键 / E 松开车把";
            if (_aimHandle != null) return "E 握住车把";
            if (_aimItem != null) return $"E 拿起{_aimItem.displayName}";
            if (_hand != null)
            {
                string use = _hand.UseHintNow(this);
                string alt = _hasPlaceTarget ? "右键 放这儿" : "右键 放下";
                if (_hand.throwable && !_hand.twoHanded) alt += "（长按扔）";
                return string.IsNullOrEmpty(use) ? alt : $"左键 {use}    {alt}";
            }
            return null;
        }

        static void ShadowLabel(Rect r, string text, GUIStyle style)
        {
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
            GUI.color = old;
            GUI.Label(r, text, style);
        }
    }
}
