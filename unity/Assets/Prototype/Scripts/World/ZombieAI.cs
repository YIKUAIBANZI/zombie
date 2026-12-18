using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace TownProto
{
    /// <summary>
    /// 占位丧尸：服务器上跑的简单状态机。
    /// 闲逛 → 听到声音就去声音那儿 → 看见人就追 → 贴脸抓一下（把人推开） → 被锅拍到就倒地几秒。
    /// 走到桥边会停住，不会自己掉河里（以后被车撞下去另说）。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class ZombieAI : NetworkBehaviour, INoiseListener, IPanHittable
    {
        enum State { Wander, Investigate, Chase, Stunned }

        [Tooltip("身体模型，被拍倒时放倒它")] public Transform body;

        readonly SyncVar<bool> _stunned = new SyncVar<bool>(false);

        CharacterController _cc;
        State _state = State.Wander;
        Vector3 _target;
        float _stateTimer;
        float _wanderTimer;
        float _lastGrab = -10f;
        float _lastGroan = -10f;
        float _verticalVel;
        Vector3 _knock;
        PlayerController _chasing;
        Vector3 _home;
        float _bodyTilt;

        public SurfaceKind Surface => SurfaceKind.Flesh;
        public Vector3 ListenPosition => transform.position;

        void Awake() => _cc = GetComponent<CharacterController>();

        public override void OnStartServer()
        {
            base.OnStartServer();
            _home = transform.position;
            _target = _home;
            NoiseBus.Register(this);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            NoiseBus.Unregister(this);
        }

        void Update()
        {
            // 所有机器：倒地时把身体放平。
            float tiltTarget = _stunned.Value ? 85f : 0f;
            _bodyTilt = Mathf.MoveTowards(_bodyTilt, tiltTarget, Time.deltaTime * 300f);
            if (body != null) body.localRotation = Quaternion.Euler(_bodyTilt, 0f, 0f);

            if (IsServerInitialized) ServerTick(Time.deltaTime);
        }

        // ───────────── 服务器 ─────────────

        void ServerTick(float dt)
        {
            ProtoTuning t = ProtoTuning.I;
            _stateTimer -= dt;

            if (_state == State.Stunned)
            {
                if (_stateTimer <= 0f)
                {
                    _stunned.Value = false;
                    SetState(State.Investigate, t.zombieGiveUpTime);
                }
                Move(Vector3.zero, 0f, dt);
                return;
            }

            PlayerController seen = FindVisiblePlayer(t);
            if (seen != null)
            {
                if (_state != State.Chase) Groan();
                _chasing = seen;
                _target = seen.transform.position;
                SetState(State.Chase, t.zombieGiveUpTime);
            }
            else if (_state == State.Chase && _chasing != null)
            {
                // 跟丢了：去最后看见的地方找找。
                SetState(State.Investigate, t.zombieGiveUpTime);
                _chasing = null;
            }

            float speed;
            switch (_state)
            {
                case State.Chase:
                    speed = t.zombieChaseSpeed;
                    TryGrab(t);
                    break;
                case State.Investigate:
                    speed = t.zombieInvestigateSpeed;
                    if (_stateTimer <= 0f || Flat(_target - transform.position).magnitude < 1f)
                        SetState(State.Wander, 0f);
                    break;
                default:
                    speed = t.zombieWanderSpeed;
                    _wanderTimer -= dt;
                    if (_wanderTimer <= 0f)
                    {
                        _wanderTimer = Random.Range(3f, 7f);
                        Vector2 r = Random.insideUnitCircle * 4f;
                        _target = _home + new Vector3(r.x, 0f, r.y);
                    }
                    break;
            }

            Vector3 to = Flat(_target - transform.position);
            Vector3 dir = to.magnitude > 0.6f ? to.normalized : Vector3.zero;
            Move(dir, speed, dt);
        }

        void SetState(State s, float timer)
        {
            _state = s;
            _stateTimer = timer;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Move(Vector3 dir, float speed, float dt)
        {
            if (dir != Vector3.zero)
            {
                // 前面没地面（桥边、河岸）就不往前走。
                Vector3 ahead = transform.position + dir * 0.8f + Vector3.up * 1f;
                if (!Physics.Raycast(ahead, Vector3.down, 2.6f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                    dir = Vector3.zero;
                else
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 360f * dt);
            }

            if (_cc.isGrounded && _verticalVel < 0f) _verticalVel = -2f;
            _verticalVel += -18f * dt;
            _knock = Vector3.MoveTowards(_knock, Vector3.zero, 8f * dt);
            Vector3 motion = dir * speed + _knock + Vector3.up * _verticalVel;
            _cc.Move(motion * dt);

            if (transform.position.y < -10f)
            {
                // 掉进河里就回到出生点附近，原型里不想丢丧尸。
                _cc.enabled = false;
                transform.position = _home;
                _cc.enabled = true;
                _verticalVel = 0f;
            }
        }

        PlayerController FindVisiblePlayer(ProtoTuning t)
        {
            PlayerController best = null;
            float bestDist = t.zombieSightRange;
            Vector3 eye = transform.position + Vector3.up * 1.6f;
            foreach (var pc in PlayerController.All)
            {
                if (pc == null || !pc.IsSpawned) continue;
                Vector3 head = pc.transform.position + Vector3.up * 1.5f;
                float d = Vector3.Distance(eye, head);
                if (d > bestDist) continue;
                // 视线被墙、栏板挡住就看不见（玩家在 Ignore Raycast 层，射线不会打到人）。
                if (Physics.Linecast(eye, head, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                best = pc;
                bestDist = d;
            }
            return best;
        }

        void TryGrab(ProtoTuning t)
        {
            if (_chasing == null || Time.time - _lastGrab < t.zombieGrabCooldown) return;
            Vector3 to = _chasing.transform.position - transform.position;
            if (Flat(to).magnitude > t.zombieGrabRange + 0.4f || Mathf.Abs(to.y) > 1.5f) return;
            _lastGrab = Time.time;
            var hands = _chasing.GetComponent<PlayerHands>();
            if (hands != null && _chasing.Owner.IsValid)
                hands.TargetGrabbed(_chasing.Owner, Flat(to).normalized * t.zombieGrabPush + Vector3.up * 1.5f);
            ObserversGroan((byte)ProtoSound.Grab);
        }

        public void HearNoise(Vector3 position, float radius, float loudness)
        {
            if (_state == State.Stunned) return;
            if (_state == State.Chase && _chasing != null) return; // 看得见人时不分心
            if (_state != State.Investigate) Groan();
            _target = position;
            SetState(State.Investigate, ProtoTuning.I.zombieGiveUpTime);
        }

        public void ServerOnPanHit(Vector3 point, Vector3 direction, NetworkConnection attacker)
        {
            ProtoTuning t = ProtoTuning.I;
            _stunned.Value = true;
            SetState(State.Stunned, t.panStunTime);
            _chasing = null;
            _knock = Flat(direction).normalized * t.panKnockback;
        }

        void Groan()
        {
            if (Time.time - _lastGroan < 2.5f) return;
            _lastGroan = Time.time;
            ObserversGroan((byte)ProtoSound.Groan);
        }

        [ObserversRpc]
        void ObserversGroan(byte sound) => ProtoAudio.PlayAt((ProtoSound)sound, transform.position + Vector3.up * 1.5f, 0.8f);
    }
}
