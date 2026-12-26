using System.Collections.Generic;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    public enum SaboteurBotState
    {
        Dormant = 0,
        Patrol = 1,
        MovingToTarget = 2,
        Sabotaging = 3,
        CarryingToDrop = 4,
        Fleeing = 5,
        Stunned = 6,
        Cooldown = 7,
        Disposed = 8
    }

    public enum SabotageKind
    {
        Fuse = 0,
        Connector = 1,
        DustGroup = 2,
        CobwebDustOnly = 3,
        FrayedCable = 4,
        UnsolderedCapacitor = 5
    }

    public class SabotageCandidate
    {
        public SabotageKind kind;
        public string key;
        public Vector3 worldPos;
        public int floorIndex;
        public object targetRef;
    }

    /// <summary>
    /// Rival-workshop micro-robot saboteur. Grounded movement via VRSaboteurWaypointGraph with wall sliding,
    /// sabotage telegraphing, carry-and-drop within <= 15m, hand-slap / thrown-object scare-off,
    /// finger-multimeter electrical overload stun (IFingerProbeTarget), and optional portal disposal.
    /// </summary>
    public class VRSaboteurBot : MonoBehaviour, IFingerProbeTarget
    {
        private enum FollowResult { Moving, Arrived, StuckAborted }

        [Header("Tuning")]
        [SerializeField] private float patrolSpeed = 1.25f;
        [SerializeField] private float fleeSpeed = 2.10f;
        [SerializeField] private float sabotageDuration = 7.0f;
        [SerializeField] private float arriveDistance = 1.65f;
        [SerializeField] private float stunDuration = 24f;
        [SerializeField] private float cooldownMin = 22f;
        [SerializeField] private float cooldownMax = 32f;
        [SerializeField] private float handSlapRadius = 0.46f;
        [SerializeField] private float handSlapMinSpeed = 1.45f;
        [SerializeField] private float handSlapMinAccel = 4.0f;
        [SerializeField] private float throwImpactMinSpeed = 1.20f;

        private VRSaboteurDirector _director;
        private VRSaboteurWaypointGraph _graph;
        private PCRepairGameManager _mgr;

        private SaboteurBotState _state = SaboteurBotState.Dormant;
        private SabotageCandidate _currentTarget;
        private int _floorIndex;
        private Vector3 _homeSpawnPos;

        private readonly List<Vector3> _path = new List<Vector3>();
        private int _pathIdx;
        private Vector3 _lastProgressPos;
        private float _stuckTimer;
        private float _stateTimer;
        private float _nextTinkerFxTime;
        private float _nextChitterTime;
        private float _nextStunSparkTime;

        private Grabbable _carriedItem;
        private Rigidbody _carriedRb;
        private bool _carriedOrigKinematic;
        private bool _carriedOrigGravity;
        private Vector3 _dropTargetPos;
        private Vector3 _carryOriginPos;
        private bool _isDestroying;
        private MaterialPropertyBlock _visorMpb;
        private bool _usingHeroVisual;

        private Rigidbody _rb;
        private BoxCollider _col;
        private Grabbable _grabbable;
        private Transform _carryAnchor;
        private Transform _probeA;
        private Transform _probeB;
        private Transform _visorTr;
        private Renderer _visorRend;
        private Transform[] _legs = new Transform[4];
        private Transform[] _claws = new Transform[2];
        private ParticleSystem _fxParticles;

        private Material _bodyMat;
        private Material _visorMat;
        private Material _copperMat;
        private Material _accentMat;
        private Material _fxMat;

        private Transform _playerRigRoot;
        private Vector3 _prevRigPos;
        private bool _hasPrevRigPos;
        private readonly List<Grabber> _grabbers = new List<Grabber>();
        private readonly List<Vector3> _prevHandLocalPos = new List<Vector3>();
        private readonly List<float> _prevHandRelSpeed = new List<float>();
        private readonly List<float> _handRecentPeakAccel = new List<float>();
        private readonly List<float> _handRecentPeakAccelUntil = new List<float>();
        private static readonly List<VRSaboteurBot> _allBots = new List<VRSaboteurBot>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticBots()
        {
            _allBots.Clear();
        }

        private static readonly float[] ProbeAngleSigns = { 45f, -45f, 90f, -90f, 135f, -135f };
        private readonly Collider[] _bodyOverlapBuf = new Collider[16];
        private readonly RaycastHit[] _castHitBuf = new RaycastHit[16];
        private float _nextGrabberScanTime;
        private float _lastScareTime = -10f;
        private float _walkAnimPhase;
        private float _probedSlowUntil = -10f;
        private float _actualMoveSpeed;
        private Vector3 _prevFrameWorldPos;
        private bool _hasPrevFrameWorldPos;
        private float _avoidSign = 1f;
        private float _avoidSignUntil = -10f;
        private Vector3 _smoothedFacingDir;
        private Vector3 _currentPatrolGoal;
        private float _bestWpDist = float.MaxValue;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public SaboteurBotState State => _state;
        public int FloorIndex => _floorIndex;
        public bool IsStunned => _state == SaboteurBotState.Stunned;
        public bool IsDisposed => _state == SaboteurBotState.Disposed;
        public SabotageCandidate CurrentTarget => _currentTarget;
        public Grabbable CarriedItem => _carriedItem;
        public Grabbable Grabbable => _grabbable;

        // IFingerProbeTarget: players zap both top copper antennae with their index fingers to overload & stun the bot
        public bool CanBeFingerProbed => !IsDisposed && _state != SaboteurBotState.Stunned && gameObject.activeInHierarchy;
        public bool RequiresPowerOffToProbe => false;
        public Vector3 ProbeContactA => _probeA != null ? _probeA.position : transform.position + Vector3.up * 0.56f + transform.right * 0.14f;
        public Vector3 ProbeContactB => _probeB != null ? _probeB.position : transform.position + Vector3.up * 0.56f - transform.right * 0.14f;
        public float FingerProbeRadius => 0.45f;

        public void NotifyBeingProbed()
        {
            _probedSlowUntil = Time.time + 0.16f;
        }

        public void OnFingerProbeComplete(out string pomagatorFace, out Color feedbackColor, out bool isFaulty, out string statusMessage)
        {
            TriggerElectricStun(stunDuration);
            pomagatorFace = string.Empty;
            feedbackColor = new Color(0.18f, 0.90f, 1.0f);
            isFaulty = false;
            statusMessage = string.Empty;
        }

        public void Initialize(VRSaboteurDirector director, VRSaboteurWaypointGraph graph, int floorIndex, Vector3 spawnPos)
        {
            _director = director;
            _graph = graph;
            _floorIndex = floorIndex;
            _homeSpawnPos = spawnPos;
            transform.position = spawnPos;
            transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            BuildVisualAndComponents();
            IgnoreCollisionsWithOtherBots();

            _state = SaboteurBotState.Patrol;
            _stateTimer = 0f;
            _lastProgressPos = spawnPos;
            _nextChitterTime = Time.unscaledTime + Random.Range(4f, 10f);
            SetVisorColor(new Color(1.0f, 0.05f, 0.04f), 1.6f);
            ChooseNextPatrolPoint();
        }

        private void OnEnable()
        {
            if (!_allBots.Contains(this)) _allBots.Add(this);
            IgnoreCollisionsWithOtherBots();
        }

        private void OnDisable()
        {
            _allBots.Remove(this);
        }

        private void IgnoreCollisionsWithOtherBots()
        {
            if (_col == null) return;
            for (int i = 0; i < _allBots.Count; i++)
            {
                VRSaboteurBot other = _allBots[i];
                if (other == null || other == this || other._col == null) continue;
                Physics.IgnoreCollision(_col, other._col, true);
            }
        }

        private void OnDestroy()
        {
            _allBots.Remove(this);
            _isDestroying = true;
            // Safely release carried item without raycasting during scene teardown
            if (_carriedItem != null && !_carriedItem.BeingHeld)
            {
                _carriedItem.transform.SetParent(null, true);
                _carriedItem.UpdateOriginalParent(null);
                _carriedItem.enabled = true;
                if (_carriedRb != null)
                {
                    _carriedRb.constraints = RigidbodyConstraints.None;
                    _carriedRb.isKinematic = false;
                    _carriedRb.useGravity = true;
                }
            }
            ClearCarriedItemRefs(restorePhysics: false);
            DestroyMat(ref _bodyMat);
            DestroyMat(ref _visorMat);
            DestroyMat(ref _copperMat);
            DestroyMat(ref _accentMat);
            DestroyMat(ref _fxMat);
        }

        private void Update()
        {
            if (_state == SaboteurBotState.Disposed) return;
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;

            // Keep idle when player is big or system already booted
            if (_mgr != null && (_mgr.CurrentScaleMode != PlayerScaleMode.SmallFixik || _mgr.IsSystemRunning))
            {
                if (_carriedItem != null)
                {
                    DropCarriedItemSafely(Vector3.zero);
                    if (_state == SaboteurBotState.CarryingToDrop)
                    {
                        _state = SaboteurBotState.Cooldown;
                        _stateTimer = 8f;
                        SetVisorColor(new Color(0.95f, 0.18f, 0.14f), 1.2f);
                        ChooseNextPatrolPoint();
                    }
                }
                return;
            }

            if (_state != SaboteurBotState.Stunned)
            {
                CheckVrHandSlapAndPcSlap();
            }

            // Safety recovery if bot ever slips below world floor (teleport FIRST, then drop carried item safely!)
            if (transform.position.y < -3.0f && (_grabbable == null || !_grabbable.BeingHeld))
            {
                transform.position = _homeSpawnPos;
                if (_rb != null && !_rb.isKinematic)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
                DropCarriedItemSafely(Vector3.zero);
            }

            // Keep carried item attached cleanly unless player grabbed it away
            if (_carriedItem != null)
            {
                if (_carriedItem.BeingHeld)
                {
                    Vector3 threatPos = _carriedItem.transform.position;
                    _carriedItem.ForceDisableKinematicOnDrop = true;
                    ClearCarriedItemRefs(restorePhysics: false);
                    TriggerScareOff(threatPos);
                }
                else if (_carryAnchor != null)
                {
                    _carriedItem.transform.position = _carryAnchor.position;
                    _carriedItem.transform.rotation = _carryAnchor.rotation;
                }
            }

            bool allowNorth = _director == null || _director.IsNorthOpen;
            bool allowPsu = _director == null || _director.IsPsuDoorOpen;

            switch (_state)
            {
                case SaboteurBotState.Patrol:
                    TickPatrol(allowNorth, allowPsu);
                    break;
                case SaboteurBotState.MovingToTarget:
                    TickMovingToTarget(allowNorth, allowPsu);
                    break;
                case SaboteurBotState.Sabotaging:
                    TickSabotaging();
                    break;
                case SaboteurBotState.CarryingToDrop:
                    TickCarryingToDrop(allowNorth, allowPsu);
                    break;
                case SaboteurBotState.Fleeing:
                    TickFleeing(allowNorth, allowPsu);
                    break;
                case SaboteurBotState.Stunned:
                    TickStunned();
                    break;
                case SaboteurBotState.Cooldown:
                    TickCooldown(allowNorth, allowPsu);
                    break;
            }

            AnimateBody(Time.deltaTime);
        }

        private void OnCollisionEnter(Collision collision)
        {
            HandleIncomingImpact(collision.rigidbody, collision.relativeVelocity.magnitude,
                collision.contactCount > 0 ? collision.GetContact(0).point : transform.position);
        }

        private void HandleIncomingImpact(Rigidbody hitRb, float speed, Vector3 hitPoint)
        {
            if (_state == SaboteurBotState.Disposed || _state == SaboteurBotState.Stunned) return;
            if (hitRb == null || hitRb == _rb || hitRb == _carriedRb) return;
            if (speed < throwImpactMinSpeed) return;
            if (hitRb.GetComponentInParent<BNGPlayerController>() != null) return;
            if (hitRb.GetComponentInParent<VRSaboteurBot>() != null) return;

            TriggerScareOff(hitPoint);
        }

        public void TriggerScareOff(Vector3 threatPos)
        {
            if (_state == SaboteurBotState.Disposed || _state == SaboteurBotState.Stunned) return;
            if (Time.unscaledTime - _lastScareTime < 0.8f) return;
            _lastScareTime = Time.unscaledTime;

            ReleaseTargetReservation();
            if (_carriedItem != null)
            {
                // Drop carried item right where the bot was hit (zero fling impulse)
                Vector3 dropHere = new Vector3(transform.position.x, transform.position.y + 0.26f, transform.position.z);
                DropCarriedItemSafely(Vector3.zero, exactPos: dropHere);
            }

            if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayBotFlee();
            EmitSparks(10, new Color(1.0f, 0.75f, 0.2f));
            VRHaptics.PulseBoth(0.30f, 0.25f, 0.06f);

            bool allowNorth = _director == null || _director.IsNorthOpen;
            bool allowPsu = _director == null || _director.IsPsuDoorOpen;
            Vector3 fleeGoal = _graph != null
                ? _graph.GetRandomPatrolPoint(_floorIndex, allowNorth, allowPsu, threatPos, 6.0f)
                : transform.position + (transform.position - threatPos).normalized * 6.0f;

            _state = SaboteurBotState.Fleeing;
            _stateTimer = 0f;
            SetVisorColor(new Color(1.0f, 0.55f, 0.1f), 1.8f);
            SetPathTo(fleeGoal, allowNorth, allowPsu);
        }

        public void TriggerElectricStun(float duration)
        {
            if (_state == SaboteurBotState.Disposed) return;

            ReleaseTargetReservation();
            if (_carriedItem != null)
            {
                DropCarriedItemSafely(Vector3.up * 0.6f);
            }

            _state = SaboteurBotState.Stunned;
            _stateTimer = Mathf.Max(4f, duration);
            _nextStunSparkTime = Time.unscaledTime;
            _path.Clear();

            SetVisorColor(new Color(0.18f, 0.88f, 1.0f), 2.1f);
            EmitSparks(22, new Color(0.25f, 0.92f, 1.0f));
            if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayBotOverload();
            VRHaptics.PulseBoth(0.55f, 0.45f, 0.12f);

            if (_rb != null)
            {
                _rb.isKinematic = false;
                _rb.useGravity = true;
                _rb.constraints = RigidbodyConstraints.None;
                _rb.linearVelocity = Vector3.up * 0.8f;
                _rb.angularVelocity = new Vector3(0.4f, 1.2f, 0.6f);
            }

            if (_grabbable != null)
            {
                _grabbable.enabled = true;
                _grabbable.CanBeSnappedToSnapZone = false;
                _grabbable.ForceDisableKinematicOnDrop = true;
            }
        }

        public void OnDisposedByPortal()
        {
            if (_state == SaboteurBotState.Disposed) return;
            ReleaseTargetReservation();
            if (_carriedItem != null)
            {
                DropCarriedItemSafely(Vector3.zero);
            }
            _state = SaboteurBotState.Disposed;
            _director?.NotifyBotDisposed(this);
        }

        public bool AssignSabotageTarget(SabotageCandidate candidate)
        {
            if (candidate == null) return false;
            if (_state == SaboteurBotState.Fleeing || _state == SaboteurBotState.Stunned ||
                _state == SaboteurBotState.Disposed || _state == SaboteurBotState.CarryingToDrop)
            {
                return false;
            }

            bool allowNorth = _director == null || _director.IsNorthOpen;
            bool allowPsu = _director == null || _director.IsPsuDoorOpen;
            if (!SetPathTo(candidate.worldPos, allowNorth, allowPsu))
            {
                return false;
            }

            _currentTarget = candidate;
            _state = SaboteurBotState.MovingToTarget;
            _stateTimer = 0f;
            SetVisorColor(new Color(0.98f, 0.35f, 0.12f), 1.6f);
            return true;
        }

        public void ForceCarryAndDropForTest(Grabbable item, Vector3 dropTarget)
        {
            BeginCarry(item, dropTarget);
            DropCarriedItemSafely(Vector3.zero, exactPos: dropTarget);
        }

        private void TickPatrol(bool allowNorth, bool allowPsu)
        {
            _stateTimer += Time.deltaTime;
            if (_director != null && _stateTimer > 2.0f)
            {
                if (_director.TryAssignTargetForBot(this))
                {
                    return;
                }
                _stateTimer = 0f;
            }

            FollowResult res = FollowPath(patrolSpeed);
            if (res == FollowResult.Arrived || res == FollowResult.StuckAborted)
            {
                ChooseNextPatrolPoint();
                if (Time.unscaledTime >= _nextChitterTime)
                {
                    _nextChitterTime = Time.unscaledTime + Random.Range(7f, 13f);
                    if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayBotChitter();
                }
            }
        }

        private void TickMovingToTarget(bool allowNorth, bool allowPsu)
        {
            if (_currentTarget == null || (_director != null && !_director.IsCandidateStillValid(_currentTarget)))
            {
                ReleaseTargetReservation();
                _state = SaboteurBotState.Patrol;
                _stateTimer = 0f;
                ChooseNextPatrolPoint();
                return;
            }

            FollowResult res = FollowPath(patrolSpeed * 1.15f);
            float distGoal = Vector3.Distance(transform.position, _currentTarget.worldPos);
            if (distGoal <= arriveDistance && HasClearLineOfSight(_currentTarget.worldPos))
            {
                _state = SaboteurBotState.Sabotaging;
                _stateTimer = 0f;
                _nextTinkerFxTime = Time.unscaledTime + 0.4f;
                _path.Clear();
                SetVisorColor(new Color(1.0f, 0.72f, 0.08f), 2.1f);
                return;
            }

            if (res == FollowResult.StuckAborted || (res == FollowResult.Arrived && distGoal > arriveDistance + 0.5f))
            {
                ReleaseTargetReservation();
                _state = SaboteurBotState.Cooldown;
                _stateTimer = 4.0f;
                ChooseNextPatrolPoint();
            }
        }

        private void TickSabotaging()
        {
            if (_currentTarget == null || (_director != null && !_director.IsCandidateStillValid(_currentTarget)))
            {
                ReleaseTargetReservation();
                _state = SaboteurBotState.Patrol;
                _stateTimer = 0f;
                ChooseNextPatrolPoint();
                return;
            }

            // Face target while sabotaging
            Vector3 toT = _currentTarget.worldPos - transform.position;
            toT.y = 0f;
            if (toT.sqrMagnitude > 0.01f)
            {
                Quaternion look = Quaternion.LookRotation(toT.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, Time.deltaTime * 7f);
            }

            _stateTimer += Time.deltaTime;
            if (Time.unscaledTime >= _nextTinkerFxTime)
            {
                _nextTinkerFxTime = Time.unscaledTime + 1.15f;
                EmitSparks(7, new Color(1.0f, 0.65f, 0.12f));
                if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayBotTinker();
            }

            if (_stateTimer >= sabotageDuration)
            {
                SabotageCandidate doneTarget = _currentTarget;
                _currentTarget = null;
                Grabbable stolen = null;
                bool ok = _director != null && _director.ExecuteSabotage(this, doneTarget, out stolen);

                if (ok && stolen != null)
                {
                    bool allowNorth = _director == null || _director.IsNorthOpen;
                    bool inPsu = _graph != null && _graph.IsPositionInPsuRoom(transform.position);
                    Vector3 dropPos = _graph != null
                        ? _graph.SampleSafeDropPoint(transform.position, 3.8f, 11.2f, _floorIndex, inPsu, allowNorth, transform)
                        : transform.position + transform.forward * 4.0f;
                    BeginCarry(stolen, dropPos);
                    if (!SetPathTo(dropPos, allowNorth, _director == null || _director.IsPsuDoorOpen))
                    {
                        DropCarriedItemSafely(Vector3.zero);
                        _state = SaboteurBotState.Cooldown;
                        _stateTimer = Random.Range(cooldownMin, cooldownMax);
                        SetVisorColor(new Color(0.95f, 0.18f, 0.14f), 1.2f);
                        ChooseNextPatrolPoint();
                    }
                }
                else
                {
                    _state = SaboteurBotState.Cooldown;
                    _stateTimer = Random.Range(cooldownMin, cooldownMax);
                    SetVisorColor(new Color(0.95f, 0.18f, 0.14f), 1.2f);
                    ChooseNextPatrolPoint();
                }
            }
        }

        private void BeginCarry(Grabbable item, Vector3 dropTarget)
        {
            if (item == null) return;
            if (item.BeingHeld) item.DropItem(false, true);

            _carriedItem = item;
            _carriedRb = item.GetComponent<Rigidbody>();
            if (_carriedRb != null)
            {
                _carriedOrigKinematic = _carriedRb.isKinematic;
                _carriedOrigGravity = _carriedRb.useGravity;
                if (!_carriedRb.isKinematic)
                {
                    _carriedRb.linearVelocity = Vector3.zero;
                    _carriedRb.angularVelocity = Vector3.zero;
                }
                _carriedRb.isKinematic = true;
                _carriedRb.useGravity = false;
            }
            _dropTargetPos = dropTarget;
            _carryOriginPos = transform.position;
            _state = SaboteurBotState.CarryingToDrop;
            _stateTimer = 0f;
            SetVisorColor(new Color(1.0f, 0.38f, 0.08f), 1.9f);
        }

        private void TickCarryingToDrop(bool allowNorth, bool allowPsu)
        {
            _stateTimer += Time.deltaTime;
            FollowResult res = FollowPath(patrolSpeed * 1.35f);
            float distDrop = Vector3.Distance(transform.position, _dropTargetPos);

            if (res == FollowResult.Arrived || res == FollowResult.StuckAborted || distDrop <= 1.2f || _stateTimer > 10.0f)
            {
                DropCarriedItemSafely(transform.forward * 0.9f + Vector3.up * 0.6f);
                _state = SaboteurBotState.Cooldown;
                _stateTimer = Random.Range(cooldownMin, cooldownMax);
                SetVisorColor(new Color(0.95f, 0.18f, 0.14f), 1.2f);
                ChooseNextPatrolPoint();
            }
        }

        private void DropCarriedItemSafely(Vector3 impulse, Vector3? exactPos = null)
        {
            if (_carriedItem == null) return;

            Grabbable item = _carriedItem;
            Rigidbody rb = _carriedRb;
            ClearCarriedItemRefs(restorePhysics: false);

            Vector3 placePos = exactPos.HasValue ? exactPos.Value : transform.position + transform.forward * 0.45f + Vector3.up * 0.24f;
            if (!_isDestroying && _graph != null && !exactPos.HasValue)
            {
                bool allowNorth = _director == null || _director.IsNorthOpen;
                bool currentlyInPsu = _graph.IsPositionInPsuRoom(transform.position);
                Vector3 safeFloor = _graph.SampleSafeDropPoint(transform.position, 0.35f, 1.15f, _floorIndex, currentlyInPsu, allowNorth, transform);
                // Keep final drop strictly <= 14.5m from where it was stolen
                if (_carryOriginPos != Vector3.zero && Vector3.Distance(_carryOriginPos, safeFloor) > 14.5f)
                {
                    safeFloor = _graph.SampleSafeDropPoint(_carryOriginPos, 1.0f, 10.0f, _floorIndex, _graph.IsPositionInPsuRoom(_carryOriginPos), allowNorth, transform);
                }
                placePos = safeFloor + Vector3.up * 0.24f;
            }

            if (!item.BeingHeld)
            {
                item.transform.SetParent(null, true);
                item.UpdateOriginalParent(null);
                item.transform.position = placePos;
                item.enabled = true;
                if (rb != null)
                {
                    rb.constraints = RigidbodyConstraints.None;
                    rb.isKinematic = false;
                    rb.useGravity = true;
                    // On narrow high GPU balcony (FloorIndex == 1), drop gently so stolen plugs are never flung into the abyss
                    rb.linearVelocity = (_floorIndex == 1) ? Vector3.zero : impulse;
                    rb.angularVelocity = Vector3.zero;
                }
            }
        }

        private void ClearCarriedItemRefs(bool restorePhysics)
        {
            if (restorePhysics && _carriedRb != null)
            {
                _carriedRb.isKinematic = _carriedOrigKinematic;
                _carriedRb.useGravity = _carriedOrigGravity;
            }
            _carriedItem = null;
            _carriedRb = null;
        }

        private void TickFleeing(bool allowNorth, bool allowPsu)
        {
            _stateTimer += Time.deltaTime;
            FollowResult res = FollowPath(fleeSpeed);
            if (res == FollowResult.Arrived || res == FollowResult.StuckAborted || _stateTimer > 6.5f)
            {
                _state = SaboteurBotState.Cooldown;
                _stateTimer = Random.Range(cooldownMin * 0.8f, cooldownMax * 0.9f);
                SetVisorColor(new Color(0.95f, 0.18f, 0.14f), 1.1f);
                ChooseNextPatrolPoint();
            }
        }

        private void TickStunned()
        {
            if (_grabbable != null && _grabbable.BeingHeld)
            {
                // Pause recovery while player carries bot to the disposal portal
                return;
            }

            // BNG Grabbable restores its Awake() gravity flag (false) on drop; re-enable gravity while stunned
            if (_rb != null && (!_rb.useGravity || _rb.isKinematic))
            {
                _rb.isKinematic = false;
                _rb.useGravity = true;
            }

            if (Time.unscaledTime >= _nextStunSparkTime)
            {
                _nextStunSparkTime = Time.unscaledTime + Random.Range(1.2f, 2.2f);
                EmitSparks(5, new Color(0.25f, 0.92f, 1.0f));
            }

            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
            {
                // If left inside a CLOSED supply capsule and not disposed yet, keep waiting until opened/disposed
                VRSupplyContainerController capsule = FindFirstObjectByType<VRSupplyContainerController>(FindObjectsInactive.Exclude);
                bool insideCapsule = false;
                Vector3 capsuleExitPos = Vector3.zero;
                if (capsule != null && capsule.gameObject.activeInHierarchy)
                {
                    Vector3 lp = capsule.transform.InverseTransformPoint(transform.position);
                    float horizR = Mathf.Sqrt(lp.x * lp.x + lp.z * lp.z);
                    if (horizR <= 1.2f && lp.y >= -0.35f && lp.y <= 2.0f)
                    {
                        insideCapsule = true;
                        bool doorClosed = capsule.HingedDoor != null && Mathf.Abs(capsule.HingedDoor.CurrentAngle) <= 6f;
                        if (doorClosed)
                        {
                            _stateTimer = 0.5f;
                            return;
                        }
                        capsuleExitPos = capsule.transform.TransformPoint(new Vector3(0f, 0f, -1.85f));
                        capsuleExitPos.y = transform.position.y;
                    }
                }

                // Recover upright on current floor
                if (_rb != null)
                {
                    if (!_rb.isKinematic)
                    {
                        _rb.linearVelocity = Vector3.zero;
                        _rb.angularVelocity = Vector3.zero;
                    }
                    _rb.isKinematic = true;
                    _rb.useGravity = false;
                }
                if (_grabbable != null) _grabbable.enabled = false;

                // Update floor index bidirectionally (both balcony->floor and floor->balcony)
                _floorIndex = transform.position.y >= 4.0f ? 1 : 0;

                Vector3 upright = transform.position;
                if (_graph != null && _graph.TrySampleGround(transform.position + Vector3.up * 1.2f, 3.2f, _graph.WalkableMask, transform, out Vector3 g, transform.position.y, 0.75f))
                {
                    upright.y = g.y;
                }
                transform.position = upright;
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

                _state = SaboteurBotState.Cooldown;
                _stateTimer = Random.Range(12f, 18f);
                SetVisorColor(new Color(0.95f, 0.18f, 0.14f), 1.2f);
                ChooseNextPatrolPoint();

                if (insideCapsule)
                {
                    // If the bot recovered on the high upper shelf of an open capsule, hop cleanly onto the floor outside
                    Vector3 lpNow = capsule.transform.InverseTransformPoint(transform.position);
                    if (lpNow.y > 0.6f)
                    {
                        Vector3 floorOut = capsule.transform.TransformPoint(new Vector3(0f, 0.05f, -1.65f));
                        if (_graph != null && _graph.TrySampleGround(floorOut + Vector3.up * 1.2f, 3.5f, _graph.WalkableMask, transform, out Vector3 fg, floorOut.y, 1.2f))
                        {
                            floorOut.y = fg.y;
                        }
                        transform.position = floorOut;
                        upright = floorOut;
                    }
                    capsuleExitPos.y = upright.y;
                    if (_graph != null && _graph.TrySampleGround(capsuleExitPos + Vector3.up * 1.2f, 3.2f, _graph.WalkableMask, transform, out Vector3 eg, upright.y, 0.9f))
                    {
                        capsuleExitPos.y = eg.y;
                    }
                    _path.Insert(0, capsuleExitPos);
                    _pathIdx = 0;
                    _stuckTimer = 0f;
                }
            }
        }

        private void TickCooldown(bool allowNorth, bool allowPsu)
        {
            _stateTimer -= Time.deltaTime;
            FollowResult res = FollowPath(patrolSpeed * 0.85f);
            if (res == FollowResult.Arrived || res == FollowResult.StuckAborted)
            {
                ChooseNextPatrolPoint();
            }
            if (_stateTimer <= 0f)
            {
                _state = SaboteurBotState.Patrol;
                _stateTimer = 0f;
            }
        }

        private void ChooseNextPatrolPoint()
        {
            if (_graph == null) return;
            bool allowNorth = _director == null || _director.IsNorthOpen;
            bool allowPsu = _director == null || _director.IsPsuDoorOpen;
            Vector3 goal = _graph.GetRandomPatrolPoint(_floorIndex, allowNorth, allowPsu, transform.position, 2.5f);
            // Spread patrol destinations away from other bots on the same floor so they don't crowd the same waypoint
            for (int attempt = 0; attempt < 4; attempt++)
            {
                bool crowded = false;
                for (int i = 0; i < _allBots.Count; i++)
                {
                    VRSaboteurBot other = _allBots[i];
                    if (other == null || other == this || other.IsDisposed || other._floorIndex != _floorIndex) continue;
                    if (Vector3.Distance(goal, other.transform.position) < 2.4f ||
                        (other._currentPatrolGoal != Vector3.zero && Vector3.Distance(goal, other._currentPatrolGoal) < 2.4f))
                    {
                        crowded = true;
                        break;
                    }
                }
                if (!crowded) break;
                goal = _graph.GetRandomPatrolPoint(_floorIndex, allowNorth, allowPsu, goal, 3.0f);
            }
            _currentPatrolGoal = goal;
            SetPathTo(goal, allowNorth, allowPsu);
        }

        private bool SetPathTo(Vector3 goal, bool allowNorth, bool allowPsu)
        {
            if (_graph == null)
            {
                _path.Clear();
                _path.Add(goal);
                _pathIdx = 0;
                _stuckTimer = 0f;
                _bestWpDist = float.MaxValue;
                _lastProgressPos = transform.position;
                return true;
            }

            if (!_graph.FindPath(transform.position, goal, _floorIndex, allowNorth, allowPsu, _path))
            {
                return false;
            }
            _pathIdx = 0;
            _stuckTimer = 0f;
            _bestWpDist = float.MaxValue;
            _lastProgressPos = transform.position;
            return _path.Count > 0;
        }

        private FollowResult FollowPath(float speed)
        {
            if (_path.Count == 0 || _pathIdx >= _path.Count)
            {
                return FollowResult.Arrived;
            }

            Vector3 curPos = transform.position;
            Vector3 target = _path[_pathIdx];
            Vector3 flatDiff = new Vector3(target.x - curPos.x, 0f, target.z - curPos.z);
            float flatDist = flatDiff.magnitude;

            if (flatDist <= 0.65f)
            {
                _pathIdx++;
                _bestWpDist = float.MaxValue;
                _stuckTimer = 0f;
                if (_pathIdx >= _path.Count) return FollowResult.Arrived;
                target = _path[_pathIdx];
                flatDiff = new Vector3(target.x - curPos.x, 0f, target.z - curPos.z);
                flatDist = flatDiff.magnitude;
                if (flatDist < 0.01f) return FollowResult.Moving;
            }

            Vector3 moveDir = flatDiff / flatDist;
            Vector3 botAvoid = ComputeBotAvoidance(curPos, moveDir, out bool stronglyCrowded);
            if (botAvoid.sqrMagnitude > 0.0001f)
            {
                Vector3 blended = stronglyCrowded ? (moveDir * 0.25f + botAvoid) : (moveDir + botAvoid);
                blended.y = 0f;
                if (blended.sqrMagnitude > 0.0001f)
                {
                    moveDir = blended.normalized;
                }
            }

            float effectiveSpeed = Time.time < _probedSlowUntil ? speed * 0.30f : speed;
            float step = Mathf.Min(effectiveSpeed * Time.deltaTime, Mathf.Max(flatDist, stronglyCrowded ? 0.35f : 0f));
            int mask = _graph != null ? _graph.WalkableMask : Physics.DefaultRaycastLayers;

            // Dual-height wall collision + slide + hysteresis-stabilized angular escape probe
            bool blockedInitial = IsBlockedHorizontal(curPos, moveDir, step + 0.14f, mask, out RaycastHit wallHit);
            bool steered = false;
            if (blockedInitial)
            {
                Vector3 slide = Vector3.ProjectOnPlane(moveDir, wallHit.normal);
                slide.y = 0f;
                bool foundAlt = false;
                if (slide.sqrMagnitude > 0.02f)
                {
                    Vector3 slideDir = slide.normalized;
                    if (!IsBlockedHorizontal(curPos, slideDir, step + 0.14f, mask, out _))
                    {
                        moveDir = slideDir;
                        step *= 0.78f;
                        foundAlt = true;
                        steered = true;
                    }
                }

                if (!foundAlt)
                {
                    // Prefer the previously chosen avoidance side for 0.65s to prevent left/right jitter
                    float s = Time.time < _avoidSignUntil ? _avoidSign : 1f;
                    for (int a = 0; a < ProbeAngleSigns.Length; a++)
                    {
                        float angle = ProbeAngleSigns[a] * s;
                        Vector3 altDir = Quaternion.Euler(0f, angle, 0f) * moveDir;
                        if (IsBlockedHorizontal(curPos, altDir, step + 0.18f, mask, out _)) continue;
                        Vector3 testNext = curPos + altDir * Mathf.Max(step, 0.22f);
                        if (_graph == null || _graph.TrySampleGround(testNext + Vector3.up * 0.65f, 1.8f, mask, transform, out _, curPos.y, 0.55f))
                        {
                            moveDir = altDir;
                            step *= 0.75f;
                            _avoidSign = angle >= 0f ? 1f : -1f;
                            _avoidSignUntil = Time.time + 0.65f;
                            foundAlt = true;
                            steered = true;
                            break;
                        }
                    }
                }

                if (!foundAlt) step = 0f;
            }

            Vector3 nextPos = curPos + moveDir * step;

            // Strict ground check: never walk off into thin air or climb tall props in 1 frame
            bool hasGround = false;
            if (step > 0.001f && _graph != null && _graph.TrySampleGround(nextPos + Vector3.up * 0.65f, 1.8f, mask, transform, out Vector3 groundPt, curPos.y, 0.55f))
            {
                nextPos.y = groundPt.y;
                hasGround = true;
            }

            bool wasOverlapping = step > 0.001f && IsBodyOverlappingObstacle(curPos, mask);
            bool pathClear = step > 0.001f
                && (!blockedInitial || steered)
                && (wasOverlapping || !IsBodyOverlappingObstacle(nextPos, mask));

            bool actuallyMoved = false;
            if (hasGround && pathClear)
            {
                transform.position = nextPos;
                actuallyMoved = true;
            }

            // Smooth facing only along actual or stably-filtered direction (prevents rotational jitter when blocked)
            if (actuallyMoved && moveDir.sqrMagnitude > 0.01f)
            {
                _smoothedFacingDir = _smoothedFacingDir.sqrMagnitude < 0.01f
                    ? moveDir
                    : Vector3.Slerp(_smoothedFacingDir, moveDir, Mathf.Clamp01(Time.deltaTime * 10f)).normalized;
                if (_smoothedFacingDir.sqrMagnitude > 0.01f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(_smoothedFacingDir, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 8f);
                }
            }

            // Stuck watchdog: require real progress toward the current waypoint (prevents endless left/right wall oscillation)
            Vector3 afterPos = transform.position;
            float newFlatDist = new Vector2(target.x - afterPos.x, target.z - afterPos.z).magnitude;
            if (newFlatDist < _bestWpDist - 0.22f)
            {
                _bestWpDist = newFlatDist;
                _lastProgressPos = afterPos;
                _stuckTimer = 0f;
            }
            else
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= 2.0f)
                {
                    _stuckTimer = 0f;
                    _bestWpDist = float.MaxValue;
                    return FollowResult.StuckAborted;
                }
            }

            return FollowResult.Moving;
        }

        private Vector3 ComputeBotAvoidance(Vector3 curPos, Vector3 desiredDir, out bool stronglyCrowded)
        {
            stronglyCrowded = false;
            const float avoidRadius = 1.45f;
            const float hardRadius = 0.85f;
            Vector3 steer = Vector3.zero;

            for (int i = 0; i < _allBots.Count; i++)
            {
                VRSaboteurBot other = _allBots[i];
                if (other == null || other == this || other.IsDisposed || !other.gameObject.activeInHierarchy) continue;
                if (Mathf.Abs(other.transform.position.y - curPos.y) > 1.2f) continue;

                Vector3 away = curPos - other.transform.position;
                away.y = 0f;
                float dist = away.magnitude;
                if (dist >= avoidRadius) continue;

                Vector3 awayDir;
                if (dist > 0.01f)
                {
                    awayDir = away / dist;
                }
                else
                {
                    // Deterministic tie-breaker if two bots ever end up at the exact same spot
                    float angle = (GetInstanceID() & 1) == 0 ? 0f : 180f;
                    awayDir = Quaternion.Euler(0f, angle, 0f) * Vector3.right;
                }

                float weight = 1f - (dist / avoidRadius);
                // Soft repulsion away from the other bot
                steer += awayDir * (weight * 1.4f);

                // Consistent right-hand passing rule: both oncoming bots steer to their own right and pass cleanly
                Vector3 toOtherDir = -awayDir;
                Vector3 rightPass = Vector3.Cross(Vector3.up, toOtherDir).normalized;
                float headOn = Vector3.Dot(desiredDir, toOtherDir);
                if (headOn > -0.2f || dist < hardRadius)
                {
                    steer += rightPass * (weight * 1.25f);
                }

                if (dist < hardRadius)
                {
                    stronglyCrowded = true;
                    steer += awayDir * ((1f - dist / hardRadius) * 2.2f);
                }
            }

            return steer;
        }

        private bool IsBlockedHorizontal(Vector3 basePos, Vector3 dir, float dist, int mask, out RaycastHit blockingHit)
        {
            // Keep lowest sphere bottom strictly above floor (0.30 - 0.20 = +0.10m) so flat/combined floor meshes
            // never cause zero-distance initial overlaps (where PhysX returns horizontal normal = -dir).
            if (SphereCastBlocking(basePos + Vector3.up * 0.30f, 0.20f, dir, dist, mask, out RaycastHit hitLow))
            {
                blockingHit = hitLow;
                return true;
            }
            if (SphereCastBlocking(basePos + Vector3.up * 0.46f, 0.22f, dir, dist, mask, out RaycastHit hitHigh))
            {
                blockingHit = hitHigh;
                return true;
            }
            blockingHit = default;
            return false;
        }

        private bool SphereCastBlocking(Vector3 origin, float radius, Vector3 dir, float dist, int mask, out RaycastHit closestBlocking)
        {
            int count = Physics.SphereCastNonAlloc(origin, radius, dir, _castHitBuf, dist, mask, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;
            closestBlocking = default;

            for (int i = 0; i < count; i++)
            {
                RaycastHit h = _castHitBuf[i];
                if (h.collider == null) continue;
                Transform tr = h.transform;
                if (tr == transform || tr.IsChildOf(transform)) continue;
                if (VRSaboteurWaypointGraph.IsIgnoredWalkCollider(tr)) continue;
                if (h.normal.y >= 0.55f) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    closestBlocking = h;
                    found = true;
                }
            }
            return found;
        }

        private bool IsBodyOverlappingObstacle(Vector3 basePos, int mask)
        {
            // Capsule spans y = +0.12m .. +0.68m (strictly above floor/PCB surface, matching actual robot chassis)
            Vector3 p0 = basePos + Vector3.up * 0.32f;
            Vector3 p1 = basePos + Vector3.up * 0.48f;
            int count = Physics.OverlapCapsuleNonAlloc(p0, p1, 0.20f, _bodyOverlapBuf, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = _bodyOverlapBuf[i];
                if (col == null) continue;
                Transform tr = col.transform;
                if (tr == transform || tr.IsChildOf(transform)) continue;
                if (VRSaboteurWaypointGraph.IsIgnoredWalkCollider(tr)) continue;
                // Ignore low floor plates / PSU floor trims directly beneath feet
                if (col.bounds.max.y <= basePos.y + 0.11f) continue;
                return true;
            }
            return false;
        }

        private bool HasClearLineOfSight(Vector3 goalWorldPos)
        {
            Vector3 from = transform.position + Vector3.up * 0.42f;
            Vector3 to = goalWorldPos + Vector3.up * 0.42f;
            int mask = _graph != null ? _graph.WalkableMask : Physics.DefaultRaycastLayers;
            if (Physics.Linecast(from, to, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform)) return true;
                if (VRSaboteurWaypointGraph.IsIgnoredWalkCollider(hit.transform)) return true;
                return Vector3.Distance(hit.point, to) <= 1.0f;
            }
            return true;
        }

        private void CheckVrHandSlapAndPcSlap()
        {
            if (Time.unscaledTime >= _nextGrabberScanTime && _grabbers.Count < 2)
            {
                _nextGrabberScanTime = Time.unscaledTime + 2.0f;
                _grabbers.Clear();
                _prevHandLocalPos.Clear();
                _prevHandRelSpeed.Clear();
                _handRecentPeakAccel.Clear();
                _handRecentPeakAccelUntil.Clear();
                var found = FindObjectsByType<Grabber>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < found.Length; i++)
                {
                    if (found[i] != null)
                    {
                        _grabbers.Add(found[i]);
                        if (_playerRigRoot == null) _playerRigRoot = found[i].transform.root;
                        Vector3 rel = _playerRigRoot != null ? _playerRigRoot.InverseTransformPoint(found[i].transform.position) : found[i].transform.position;
                        _prevHandLocalPos.Add(rel);
                        _prevHandRelSpeed.Add(0f);
                        _handRecentPeakAccel.Add(0f);
                        _handRecentPeakAccelUntil.Add(-1f);
                    }
                }
            }

            if (_playerRigRoot != null)
            {
                if (_hasPrevRigPos && (_playerRigRoot.position - _prevRigPos).sqrMagnitude > 2.25f)
                {
                    // Teleport jump: reset previous relative samples to avoid false slaps
                    for (int i = 0; i < _grabbers.Count; i++)
                    {
                        if (_grabbers[i] != null)
                            _prevHandLocalPos[i] = _playerRigRoot.InverseTransformPoint(_grabbers[i].transform.position);
                        _prevHandRelSpeed[i] = 0f;
                        _handRecentPeakAccel[i] = 0f;
                        _handRecentPeakAccelUntil[i] = -1f;
                    }
                }
                _prevRigPos = _playerRigRoot.position;
                _hasPrevRigPos = true;
            }

            float dt = Mathf.Max(0.001f, Time.deltaTime);
            float now = Time.unscaledTime;
            Vector3 botCenterWorld = transform.position + Vector3.up * 0.25f;
            for (int i = 0; i < _grabbers.Count; i++)
            {
                Grabber g = _grabbers[i];
                if (g == null || !g.gameObject.activeInHierarchy) continue;

                // Rig-local space ignores both smooth walking AND snap/smooth rig rotation
                Vector3 relNow = _playerRigRoot != null ? _playerRigRoot.InverseTransformPoint(g.transform.position) : g.transform.position;
                Vector3 relVel = (relNow - _prevHandLocalPos[i]) / dt;
                float relSpeed = relVel.magnitude;
                float relAccel = (relSpeed - _prevHandRelSpeed[i]) / dt;
                _prevHandLocalPos[i] = relNow;
                _prevHandRelSpeed[i] = relSpeed;

                if (now > _handRecentPeakAccelUntil[i])
                {
                    _handRecentPeakAccel[i] = 0f;
                }
                if (relAccel >= _handRecentPeakAccel[i])
                {
                    _handRecentPeakAccel[i] = relAccel;
                    _handRecentPeakAccelUntil[i] = now + 0.15f;
                }

                // Require deliberate accelerated swing directed toward/across the bot (gentle touches never trigger!)
                if (relSpeed >= handSlapMinSpeed
                    && _handRecentPeakAccel[i] >= handSlapMinAccel
                    && Vector3.Distance(g.transform.position, botCenterWorld) <= handSlapRadius)
                {
                    Vector3 botCenterRig = _playerRigRoot != null ? _playerRigRoot.InverseTransformPoint(botCenterWorld) : botCenterWorld;
                    Vector3 toBotDir = (botCenterRig - relNow).normalized;
                    if (Vector3.Dot(relVel.normalized, toBotDir) >= -0.10f)
                    {
                        TriggerScareOff(g.transform.position);
                        return;
                    }
                }
            }

            // Desktop fallback: press E while looking closely at the bot
            if (WasPcSlapPressed())
            {
                Camera cam = Camera.main;
                if (cam != null)
                {
                    Vector3 toBot = (transform.position + Vector3.up * 0.28f) - cam.transform.position;
                    float dist = toBot.magnitude;
                    if (dist <= 2.3f && dist > 0.01f && Vector3.Dot(cam.transform.forward, toBot / dist) > 0.85f)
                    {
                        TriggerScareOff(cam.transform.position);
                    }
                }
            }
        }

        private void ReleaseTargetReservation()
        {
            if (_currentTarget != null)
            {
                _director?.ReleaseReservation(_currentTarget.key);
                _currentTarget = null;
            }
        }

        private void AnimateBody(float dt)
        {
            if (_hasPrevFrameWorldPos && dt > 0.0001f)
            {
                Vector3 delta = transform.position - _prevFrameWorldPos;
                delta.y = 0f;
                float instSpeed = delta.magnitude / dt;
                _actualMoveSpeed = Mathf.Lerp(_actualMoveSpeed, instSpeed, Mathf.Clamp01(dt * 10f));
            }
            _prevFrameWorldPos = transform.position;
            _hasPrevFrameWorldPos = true;

            bool stateAllowsWalk = _state == SaboteurBotState.Patrol || _state == SaboteurBotState.MovingToTarget ||
                                   _state == SaboteurBotState.CarryingToDrop || _state == SaboteurBotState.Fleeing ||
                                   _state == SaboteurBotState.Cooldown;
            bool moving = stateAllowsWalk && _actualMoveSpeed > 0.08f;
            if (moving)
            {
                float rate = _state == SaboteurBotState.Fleeing ? 18f : 11f;
                _walkAnimPhase += dt * rate;
            }
            for (int i = 0; i < _legs.Length; i++)
            {
                if (_legs[i] == null) continue;
                float swing = moving ? Mathf.Sin(_walkAnimPhase + (i % 2 == 0 ? 0f : Mathf.PI)) * 18f : 0f;
                float baseZ = _usingHeroVisual ? 0f : (i < 2 ? 22f : -22f);
                _legs[i].localRotation = Quaternion.Euler(swing, 0f, baseZ);
            }

            float clawAngle = _state == SaboteurBotState.Sabotaging
                ? Mathf.Sin(Time.time * 16f) * 20f
                : (_carriedItem != null ? -14f : 0f);
            if (_claws[0] != null) _claws[0].localRotation = Quaternion.Euler(0f, clawAngle, 0f);
            if (_claws[1] != null) _claws[1].localRotation = Quaternion.Euler(0f, -clawAngle, 0f);

            if (_state == SaboteurBotState.Sabotaging && _visorRend != null)
            {
                float blink = 0.5f + 0.5f * Mathf.Sin(Time.time * 14f);
                SetVisorColor(Color.Lerp(new Color(0.95f, 0.35f, 0.05f), new Color(1.0f, 0.88f, 0.15f), blink), 1.4f + blink * 1.2f);
            }
        }

        private void BuildVisualAndComponents()
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _bodyMat = CreateMat(sh, new Color(0.14f, 0.16f, 0.20f), 0.42f, 0.26f, Color.black);
            // Subtle warm emission keeps top stripe & probe antennae readable inside a dark sealed PC from any angle
            _accentMat = CreateMat(sh, new Color(0.88f, 0.42f, 0.08f), 0.18f, 0.24f, new Color(0.88f, 0.36f, 0.04f) * 0.45f);
            _copperMat = CreateMat(sh, new Color(0.82f, 0.48f, 0.22f), 0.72f, 0.34f, new Color(0.95f, 0.56f, 0.18f) * 0.55f);
            _visorMat = CreateMat(sh, new Color(1.0f, 0.05f, 0.04f), 0.10f, 0.28f, new Color(1.0f, 0.05f, 0.04f) * 1.6f);
            _visorMpb = new MaterialPropertyBlock();

            int grabLayer = LayerMask.NameToLayer("Grabbable");
            if (grabLayer >= 0) gameObject.layer = grabLayer;

            _col = gameObject.AddComponent<BoxCollider>();
            _col.center = new Vector3(0f, 0.24f, 0f);
            _col.size = new Vector3(0.56f, 0.44f, 0.64f);

            _rb = gameObject.AddComponent<Rigidbody>();
            _rb.mass = 0.25f;
            _rb.isKinematic = true;
            _rb.useGravity = false;

            _grabbable = gameObject.AddComponent<Grabbable>();
            _grabbable.GrabButton = GrabButton.Grip;
            _grabbable.Grabtype = HoldType.HoldDown;
            _grabbable.GrabPhysics = GrabPhysics.Kinematic;
            _grabbable.GrabMechanic = GrabType.Precise;
            _grabbable.ParentToHands = false;
            _grabbable.ParentHandModel = false;
            _grabbable.RemoteGrabbable = true;
            _grabbable.RemoteGrabDistance = 1.8f;
            _grabbable.CanBeSnappedToSnapZone = false;
            _grabbable.ForceDisableKinematicOnDrop = true;
            _grabbable.enabled = false; // Only grabbable while Stunned!

            var tag = gameObject.AddComponent<VRDisposableItemTag>();
            tag.category = DisposableCategory.SaboteurBot;
            tag.displayName = "Микроробот конкурентов";

            // High-craft Blender Stylized PBR Character_SaboteurBot (Resources/Models/Character_SaboteurBot.fbx)
            // Falls back cleanly to built-in primitives if prefab is missing.
            GameObject heroPrefab = Resources.Load<GameObject>("Models/Character_SaboteurBot");
            if (heroPrefab != null)
            {
                _usingHeroVisual = true;
                GameObject vis = Instantiate(heroPrefab, transform);
                vis.name = "Blender_Saboteur_Visual";
                vis.transform.localPosition = Vector3.zero;
                vis.transform.localRotation = Quaternion.identity;
                vis.transform.localScale = Vector3.one;
                foreach (var c in vis.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var r in vis.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                foreach (var tr in vis.GetComponentsInChildren<Transform>(true))
                {
                    if (tr.name.IndexOf("Saboteur_Visor", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _visorTr = tr;
                        _visorRend = tr.GetComponent<Renderer>();
                        if (_visorRend != null && _visorMat != null)
                        {
                            _visorRend.sharedMaterial = _visorMat;
                        }
                    }
                    else if (tr.name.IndexOf("Saboteur_Leg_0", System.StringComparison.OrdinalIgnoreCase) >= 0) _legs[0] = tr;
                    else if (tr.name.IndexOf("Saboteur_Leg_1", System.StringComparison.OrdinalIgnoreCase) >= 0) _legs[1] = tr;
                    else if (tr.name.IndexOf("Saboteur_Leg_2", System.StringComparison.OrdinalIgnoreCase) >= 0) _legs[2] = tr;
                    else if (tr.name.IndexOf("Saboteur_Leg_3", System.StringComparison.OrdinalIgnoreCase) >= 0) _legs[3] = tr;
                    else if (tr.name.IndexOf("Saboteur_Claw_L", System.StringComparison.OrdinalIgnoreCase) >= 0) _claws[0] = tr;
                    else if (tr.name.IndexOf("Saboteur_Claw_R", System.StringComparison.OrdinalIgnoreCase) >= 0) _claws[1] = tr;
                }

                _probeA = CreateEmpty("ProbeContactA", transform, new Vector3(-0.14f, 0.56f, -0.06f));
                _probeB = CreateEmpty("ProbeContactB", transform, new Vector3(0.14f, 0.56f, -0.06f));
                _carryAnchor = CreateEmpty("CarryAnchor", transform, new Vector3(0f, 0.42f, 0.42f));
            }
            else
            {
                // Main chassis
                CreatePart(PrimitiveType.Cube, "Chassis", transform, new Vector3(0f, 0.24f, 0f), new Vector3(0.46f, 0.24f, 0.52f), _bodyMat);
                CreatePart(PrimitiveType.Cube, "TopStripe", transform, new Vector3(0f, 0.365f, -0.02f), new Vector3(0.32f, 0.04f, 0.34f), _accentMat);

                // Visor
                var visorGo = CreatePart(PrimitiveType.Cube, "Visor", transform, new Vector3(0f, 0.26f, 0.265f), new Vector3(0.34f, 0.10f, 0.04f), _visorMat);
                _visorTr = visorGo.transform;
                _visorRend = visorGo.GetComponent<Renderer>();

                // 2 Copper probe antennae (IFingerProbeTarget contacts)
                var antL = CreatePart(PrimitiveType.Cylinder, "Antenna_L", transform, new Vector3(-0.14f, 0.47f, -0.06f), new Vector3(0.032f, 0.12f, 0.032f), _copperMat);
                var antR = CreatePart(PrimitiveType.Cylinder, "Antenna_R", transform, new Vector3(0.14f, 0.47f, -0.06f), new Vector3(0.032f, 0.12f, 0.032f), _copperMat);
                _probeA = CreateEmpty("ProbeContactA", antL.transform, new Vector3(0f, 1.0f, 0f));
                _probeB = CreateEmpty("ProbeContactB", antR.transform, new Vector3(0f, 1.0f, 0f));

                // 4 articulated legs
                Vector3[] legPos =
                {
                    new Vector3(-0.26f, 0.12f, 0.14f),
                    new Vector3(-0.26f, 0.12f, -0.14f),
                    new Vector3(0.26f, 0.12f, 0.14f),
                    new Vector3(0.26f, 0.12f, -0.14f)
                };
                for (int i = 0; i < 4; i++)
                {
                    _legs[i] = CreatePart(PrimitiveType.Cube, "Leg_" + i, transform, legPos[i], new Vector3(0.08f, 0.24f, 0.08f), _bodyMat).transform;
                }

                // 2 front manipulator claws
                _claws[0] = CreatePart(PrimitiveType.Cube, "Claw_L", transform, new Vector3(-0.17f, 0.19f, 0.34f), new Vector3(0.06f, 0.06f, 0.22f), _copperMat).transform;
                _claws[1] = CreatePart(PrimitiveType.Cube, "Claw_R", transform, new Vector3(0.17f, 0.19f, 0.34f), new Vector3(0.06f, 0.06f, 0.22f), _copperMat).transform;

                _carryAnchor = CreateEmpty("CarryAnchor", transform, new Vector3(0f, 0.42f, 0.42f));
            }

            // Spark particles
            var fxGo = new GameObject("Bot_Sparks");
            fxGo.transform.SetParent(transform, false);
            fxGo.transform.localPosition = new Vector3(0f, 0.34f, 0.16f);
            _fxParticles = fxGo.AddComponent<ParticleSystem>();
            var main = _fxParticles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = 0.38f;
            main.startSpeed = 2.6f;
            main.startSize = 0.055f;
            main.gravityModifier = 0.8f;
            var em = _fxParticles.emission;
            em.enabled = false;
            var shape = _fxParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;
            var psr = fxGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                Shader pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Standard");
                _fxMat = new Material(pSh);
                psr.sharedMaterial = _fxMat;
            }
        }

        private void EmitSparks(int count, Color col)
        {
            if (_fxParticles == null) return;
            var main = _fxParticles.main;
            main.startColor = col;
            _fxParticles.Emit(count);
        }

        private void SetVisorColor(Color baseCol, float emissionMul)
        {
            if (_visorRend == null || _visorMpb == null) return;
            _visorRend.GetPropertyBlock(_visorMpb);
            _visorMpb.SetColor(BaseColorId, baseCol);
            _visorMpb.SetColor(ColorId, baseCol);
            _visorMpb.SetColor(EmissionColorId, baseCol * emissionMul);
            _visorRend.SetPropertyBlock(_visorMpb);
        }

        private static GameObject CreatePart(PrimitiveType type, string name, Transform parent, Vector3 lpos, Vector3 lscale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lpos;
            go.transform.localScale = lscale;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return go;
        }

        private static Transform CreateEmpty(string name, Transform parent, Vector3 lpos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lpos;
            return go.transform;
        }

        private static Material CreateMat(Shader sh, Color col, float met, float sm, Color em)
        {
            var m = new Material(sh);
            m.color = col;
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, col);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", met);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", sm);
            if (em != Color.black && m.HasProperty(EmissionColorId))
            {
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                m.EnableKeyword("_EMISSION");
                m.SetColor(EmissionColorId, em);
            }
            return m;
        }

        private static void DestroyMat(ref Material m)
        {
            if (m != null)
            {
                Destroy(m);
                m = null;
            }
        }

        private static bool WasPcSlapPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E)) return true;
#endif
            return false;
        }
    }
}
