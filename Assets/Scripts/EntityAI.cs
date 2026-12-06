using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Unity.Netcode;

[RequireComponent(typeof(NavMeshAgent))]
public class EntityAI : NetworkBehaviour
{
    private enum State
    {
        Patrol,
        Attacking,
        Retreating,
        Cooldown,
        Lured,
        Grabbing
    }

    [Header("Detection & Combat")]
    [SerializeField] private float detectionRadius = 10f;
    [SerializeField] private float attackRange = 1.8f;
    [SerializeField] private float attackDamage = 50f;
    [SerializeField] private float patrolSpeed = 2.5f;
    [SerializeField] private float moveSpeed = 4.5f;
    [SerializeField] private float retreatSpeed = 6.0f;
    [SerializeField] private float reacquireDelay = 5.0f;

    [Header("Bottle Lure")]
    [SerializeField] private float lureRadius = 3f;
    [SerializeField] private float lureSpeedMultiplier = 1.5f;
    [SerializeField] private float lureSearchTime = 4f;
    [SerializeField] private float hearingRange = 100f;
    [Tooltip("Players this close to a bottle when it breaks can be spotted")]
    [SerializeField] private float lureExposeRadius = 4f;
    [Tooltip("How far the entity can see an exposed player while lured")]
    [SerializeField] private float lureSightRange = 8f;
    [Tooltip("After spotting an exposed player, other bottles are ignored for this many seconds")]
    [SerializeField] private float distractionImmunityTime = 7f;

    [Header("Flanking")]
    [Range(0f, 1f)]
    [SerializeField] private float behindPlayerChance = 0.6f;
    [SerializeField] private float behindOffset = 1.6f;

    [Header("Transparency Blink")]
    [SerializeField] private float minBlinkInterval = 3.0f;
    [SerializeField] private float maxBlinkInterval = 7.0f;
    [Range(0f, 1f)]
    [SerializeField] private float invisibleBlinkChance = 0.22f;
    [SerializeField] private float invisibleBlinkCheckInterval = 0.5f;
    [SerializeField] private float retreatBlinkInterval = 0.06f;

    [Header("Patrol & Retreat Area")]
    [SerializeField] private float arenaRadius = 10f;
    [SerializeField] private float nearPlayerPatrolRadius = 4f;

    [Header("Rage Mode")]
    [SerializeField] private float rageThreshold = 10f;
    [SerializeField] private float rageWarningLeadTime = 2f;
    [SerializeField] private float rageMaxTime = 15f;
    [SerializeField] private float rageStatMultiplier = 2f;
    [SerializeField] private float rageDetectionMultiplier = 1.5f;
    [SerializeField] private float baseLightIntensity = 0.1f;
    [SerializeField] private float rageStartLightIntensity = 2f;
    [SerializeField] private float rageMaxLightIntensity = 5f;

    [Header("Lethal Grab")]
    [SerializeField] private Transform grabPoint;
    [SerializeField] private float grabDuration = 2.0f;
    [SerializeField] private Vector3 maskLocalOffset = new Vector3(0f, 4.75f, 1.69f);

    private State _state = State.Patrol;
    private Vector3 _lurePoint;
    private Vector3 _lureTarget;
    private bool _reachedLure;
    private float _lureEndTime;
    private float _ignoreNoiseUntil;
    private readonly List<PlayerHealth> _exposedPlayers = new List<PlayerHealth>();
    private Renderer[] _renderers;
    private Light[] _lights;
    private NavMeshAgent _agent;
    private bool _movedThisFrame;
    private float _stuckTime;
    private readonly List<Material> _materials = new List<Material>();
    private float _currentAlpha = 1f;
    private PlayerHealth _targetPlayer;
    private bool _favorBehind;
    private Vector3 _patrolTarget;
    private int _patrolCount;
    private float _patrolWaitUntil;
    private Vector3 _retreatTarget;
    private Vector3 _arenaCenter;
    private float _nextBlinkTime;
    private bool _isBlinking;
    private float _nextInvisibleBlinkCheck;
    private bool _isInvisibleBlinking;
    private float _nextRetreatBlinkTime;
    private bool _retreatBlinkVisible;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private readonly NetworkVariable<float> _netAlpha = new NetworkVariable<float>(
        1f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<bool> _netIsPatrolling = new NetworkVariable<bool>(
        true, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<float> _netLightIntensity = new NetworkVariable<float>(
        0.1f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private float _timeWithoutPlayer;
    private bool _isRaging;
    private bool _rageWarningSent;
    public event System.Action OnRageWarning;
    public event System.Action OnGrabStarted;
    public bool IsRaging => _isRaging;
    private float StatMultiplier => _isRaging ? rageStatMultiplier : 1f;

    public bool IsPatrolling => IsSpawned ? _netIsPatrolling.Value : (_state == State.Patrol);
    public bool IsFullyInvisible => _currentAlpha <= 0.01f;

    public override void OnNetworkSpawn()
    {
        _netAlpha.OnValueChanged += HandleAlphaChanged;
        _netLightIntensity.OnValueChanged += HandleLightIntensityChanged;
        if (!IsServer)
        {
            if (_agent != null) _agent.enabled = false;
            ApplyAlphaVisuals(_netAlpha.Value);
            ApplyLightIntensity(_netLightIntensity.Value);
        }
        else
        {
            _netAlpha.Value = _currentAlpha;
            _netIsPatrolling.Value = _state == State.Patrol;
            _netLightIntensity.Value = baseLightIntensity;
            ApplyLightIntensity(baseLightIntensity);
        }
    }

    public override void OnNetworkDespawn()
    {
        _netAlpha.OnValueChanged -= HandleAlphaChanged;
        _netLightIntensity.OnValueChanged -= HandleLightIntensityChanged;
    }

    private void HandleAlphaChanged(float oldVal, float newVal)
    {
        ApplyAlphaVisuals(newVal);
    }

    private void HandleLightIntensityChanged(float oldVal, float newVal)
    {
        ApplyLightIntensity(newVal);
    }

    private void ApplyLightIntensity(float intensity)
    {
        if (_lights == null) return;
        foreach (var l in _lights)
        {
            if (l != null && l.type == LightType.Point)
            {
                l.intensity = intensity;
            }
        }
    }

    private void Awake()
    {
        _arenaCenter = transform.position;
        _renderers = GetComponentsInChildren<Renderer>();
        _lights = GetComponentsInChildren<Light>();
        _agent = GetComponent<NavMeshAgent>();
        _agent.acceleration = 60f;
        _agent.angularSpeed = 720f;
        _agent.autoBraking = false;
        _agent.stoppingDistance = 0f;

        foreach (var rend in _renderers)
        {
            var mats = rend.materials;
            foreach (var mat in mats)
            {
                SetupTransparentMaterial(mat);
                _materials.Add(mat);
            }
        }

        SetAlpha(1f);
        ScheduleNextBlink();
        PickNewPatrolPoint();
    }

    private void OnEnable()
    {
        BottleNoise.Landed += OnNoise;
    }

    private void OnDisable()
    {
        BottleNoise.Landed -= OnNoise;
    }

    // Bottle noises override every other state, including a hunt
    private void OnNoise(Vector3 point)
    {
        if (IsSpawned && !IsServer) return;
        if (_state == State.Grabbing) return;
        if (GameStartManager.Instance != null && !GameStartManager.Instance.GameStarted) return;
        if (Time.time < _ignoreNoiseUntil) return;
        if (FlatDistance(transform.position, point) > hearingRange) return;

        StopAllCoroutines();
        _isBlinking = false;
        _isInvisibleBlinking = false;
        ScheduleNextBlink();
        SetAlpha(1f);

        _targetPlayer = null;
        _stuckTime = 0f;
        _lurePoint = point;
        _lureTarget = point;
        _reachedLure = false;
        _state = State.Lured;

        // Remember who was near the bottle at the moment it broke
        _exposedPlayers.Clear();
        foreach (var p in FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None))
        {
            if (FlatDistance(BodyPosition(p), point) <= lureExposeRadius) _exposedPlayers.Add(p);
        }
    }

    private bool TrySpotExposedPlayer()
    {
        foreach (var p in _exposedPlayers)
        {
            if (p == null || p.CurrentHealth <= 0f) continue;
            if (FlatDistance(transform.position, BodyPosition(p)) > lureSightRange) continue;

            _ignoreNoiseUntil = Time.time + distractionImmunityTime;
            StartAttack(p);
            return true;
        }
        return false;
    }

    private void HandleLured()
    {
        if (TrySpotExposedPlayer()) return;

        float speed = moveSpeed * lureSpeedMultiplier;

        if (!_reachedLure)
        {
            MoveTowards(_lurePoint, speed);
            if (FlatDistance(transform.position, _lurePoint) <= lureRadius || IsStuck())
            {
                _reachedLure = true;
                _lureEndTime = Time.time + lureSearchTime;
                PickSearchPoint();
            }
            return;
        }

        // Search around the landing spot
        MoveTowards(_lureTarget, patrolSpeed);
        if (FlatDistance(transform.position, _lureTarget) <= 0.5f || IsStuck())
        {
            PickSearchPoint();
        }

        if (Time.time >= _lureEndTime)
        {
            PickNewPatrolPoint();
            _state = State.Patrol;
        }
    }

    private void PickSearchPoint()
    {
        Vector2 offset = Random.insideUnitCircle * lureRadius;
        _lureTarget = _lurePoint + new Vector3(offset.x, 0f, offset.y);
    }

    private void SetupTransparentMaterial(Material mat)
    {
        if (mat == null) return;
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;
    }

    private void Update()
    {
        if (IsSpawned && !IsServer) return;

        bool waitingForPlayers = IsSpawned && NetworkManager.Singleton != null && NetworkManager.Singleton.ConnectedClientsIds.Count < 2;
        bool waitingForCountdown = GameStartManager.Instance != null && !GameStartManager.Instance.GameStarted;
        if (waitingForPlayers || waitingForCountdown)
        {
            if (_agent != null && _agent.isOnNavMesh) _agent.isStopped = true;
            _timeWithoutPlayer = 0f;
            _rageWarningSent = false;
            UpdateRageLight();
            return;
        }

        if (_state == State.Patrol || _state == State.Lured)
        {
            _timeWithoutPlayer += Time.deltaTime;
            if (!_rageWarningSent && _timeWithoutPlayer >= Mathf.Max(0f, rageThreshold - rageWarningLeadTime))
            {
                _rageWarningSent = true;
                OnRageWarning?.Invoke();
            }
            if (_timeWithoutPlayer >= rageThreshold) _isRaging = true;
        }
        UpdateRageLight();

        _movedThisFrame = false;

        switch (_state)
        {
            case State.Patrol:
                HandlePatrol();
                HandleIdleBlink();
                CheckForNearbyPlayer();
                break;

            case State.Attacking:
                HandleAttacking();
                break;

            case State.Retreating:
                HandleRetreating();
                break;

            case State.Cooldown:
                HandleIdleBlink();
                break;

            case State.Lured:
                HandleIdleBlink();
                HandleLured();
                break;

            case State.Grabbing:
                break;
        }

        if (IsSpawned && IsServer)
        {
            bool patrolling = _state == State.Patrol;
            if (_netIsPatrolling.Value != patrolling) _netIsPatrolling.Value = patrolling;
        }

        // Stand still in states that did not ask to move
        if (!_movedThisFrame && _agent.isOnNavMesh) _agent.isStopped = true;
    }

    private void UpdateRageLight()
    {
        float intensity;
        if (_timeWithoutPlayer < rageThreshold)
        {
            intensity = baseLightIntensity;
        }
        else
        {
            float t = Mathf.InverseLerp(rageThreshold, rageMaxTime, _timeWithoutPlayer);
            intensity = Mathf.Lerp(rageStartLightIntensity, rageMaxLightIntensity, t);
        }

        if (IsSpawned && IsServer && !Mathf.Approximately(_netLightIntensity.Value, intensity))
        {
            _netLightIntensity.Value = intensity;
        }
        ApplyLightIntensity(intensity);
    }

    private void HandlePatrol()
    {
        if (Time.time < _patrolWaitUntil) return;

        MoveTowards(_patrolTarget, patrolSpeed * StatMultiplier);
        if (FlatDistance(transform.position, _patrolTarget) <= 0.5f || IsStuck())
        {
            _patrolWaitUntil = Time.time + Random.Range(0.5f, 1.5f);
            PickNewPatrolPoint();
        }
    }

    private void PickNewPatrolPoint()
    {
        _patrolCount++;
        if (_patrolCount % 5 == 0)
        {
            PlayerHealth[] players = FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None);
            if (players.Length > 0)
            {
                PlayerHealth chosen = players[Random.Range(0, players.Length)];
                Vector2 nearOffset = Random.insideUnitCircle * nearPlayerPatrolRadius;
                _patrolTarget = chosen.transform.position + new Vector3(nearOffset.x, 0f, nearOffset.y);
                _patrolTarget.y = transform.position.y;
                return;
            }
        }

        Vector2 offset = Random.insideUnitCircle * arenaRadius;
        _patrolTarget = _arenaCenter + new Vector3(offset.x, 0f, offset.y);
        _patrolTarget.y = transform.position.y;
    }

    private void HandleIdleBlink()
    {
        if (!_isBlinking && Time.time >= _nextBlinkTime)
        {
            StartCoroutine(BlinkRoutine());
        }
    }

    private IEnumerator BlinkRoutine()
    {
        _isBlinking = true;
        int blinks = Random.Range(1, 4);
        for (int i = 0; i < blinks; i++)
        {
            if (_state == State.Attacking || _state == State.Retreating) break;
            SetAlpha(Random.Range(0.1f, 0.35f));
            yield return new WaitForSeconds(Random.Range(0.06f, 0.14f));
            if (_state == State.Attacking || _state == State.Retreating) break;
            SetAlpha(1f);
            yield return new WaitForSeconds(Random.Range(0.06f, 0.16f));
        }
        if (_state != State.Attacking && _state != State.Retreating)
        {
            SetAlpha(1f);
        }
        ScheduleNextBlink();
        _isBlinking = false;
    }

    private void ScheduleNextBlink()
    {
        _nextBlinkTime = Time.time + Random.Range(minBlinkInterval, maxBlinkInterval);
    }

    private void CheckForNearbyPlayer()
    {
        PlayerHealth[] players = FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None);
        PlayerHealth closest = null;
        float closestDist = detectionRadius * (_isRaging ? rageDetectionMultiplier : 1f);

        foreach (var p in players)
        {
            if (p.CurrentHealth <= 0f) continue;
            float d = Vector3.Distance(transform.position, p.transform.position);
            if (d <= closestDist)
            {
                closestDist = d;
                closest = p;
            }
        }

        if (closest != null)
        {
            StartAttack(closest);
        }
    }

    private void StartAttack(PlayerHealth player)
    {
        _targetPlayer = player;
        _favorBehind = Random.value < behindPlayerChance;
        _state = State.Attacking;
        _nextInvisibleBlinkCheck = Time.time + invisibleBlinkCheckInterval;
        SetAlpha(0f); // Go fully invisible
    }

    private void HandleAttacking()
    {
        if (_targetPlayer == null || _targetPlayer.CurrentHealth <= 0f)
        {
            StartRetreat();
            return;
        }

        // Chance to briefly blink visible while invisible
        if (!_isInvisibleBlinking && Time.time >= _nextInvisibleBlinkCheck)
        {
            _nextInvisibleBlinkCheck = Time.time + invisibleBlinkCheckInterval;
            if (Random.value < invisibleBlinkChance)
            {
                StartCoroutine(InvisibleBlinkRoutine());
            }
        }

        Vector3 playerPos = BodyPosition(_targetPlayer);
        Vector3 targetPos = playerPos;
        if (_favorBehind)
        {
            Vector3 behindPos = playerPos - _targetPlayer.transform.forward * behindOffset;
            behindPos.y = transform.position.y;
            if (FlatDistance(transform.position, behindPos) > 0.6f && !IsStuck())
            {
                targetPos = behindPos;
            }
            else
            {
                _favorBehind = false; // Reached behind, now close in
            }
        }

        targetPos.y = transform.position.y;
        MoveTowards(targetPos, moveSpeed * StatMultiplier);

        float distToPlayer = FlatDistance(transform.position, BodyPosition(_targetPlayer));
        if (distToPlayer <= attackRange * StatMultiplier && IsFullyInvisible)
        {
            float damage = attackDamage * StatMultiplier;
            if (_targetPlayer.CurrentHealth - damage <= 0f)
            {
                StartGrab(_targetPlayer, damage);
            }
            else
            {
                _targetPlayer.TakeDamage(damage);
                StartRetreat();
            }
        }
    }

    private void StartGrab(PlayerHealth player, float lethalDamage)
    {
        StopAllCoroutines();
        _isBlinking = false;
        _isInvisibleBlinking = false;
        _state = State.Grabbing;
        if (_agent != null && _agent.isOnNavMesh) _agent.isStopped = true;
        SetAlpha(1f);
        OnGrabStarted?.Invoke();

        StartCoroutine(GrabKillRoutine(player, lethalDamage));
    }

    private IEnumerator GrabKillRoutine(PlayerHealth player, float lethalDamage)
    {
        Vector3 holdPos = grabPoint != null
            ? grabPoint.position
            : transform.TransformPoint(new Vector3(0f, 3.15f, 3.1f));
        Vector3 lookTarget = transform.TransformPoint(maskLocalOffset);

        var fpc = player != null ? player.GetComponent<FirstPersonController>() : null;
        if (fpc != null)
        {
            var rpcParams = new ClientRpcParams
            {
                Send = new ClientRpcSendParams { TargetClientIds = new[] { player.OwnerClientId } }
            };
            fpc.SetGrabbedClientRpc(true, holdPos, lookTarget, rpcParams);
        }

        yield return new WaitForSeconds(grabDuration);

        if (fpc != null && player != null)
        {
            var rpcParams = new ClientRpcParams
            {
                Send = new ClientRpcSendParams { TargetClientIds = new[] { player.OwnerClientId } }
            };
            fpc.SetGrabbedClientRpc(false, holdPos, lookTarget, rpcParams);
        }

        if (player != null && player.CurrentHealth > 0f)
        {
            player.TakeDamage(lethalDamage);
        }

        StartRetreat();
    }

    private IEnumerator InvisibleBlinkRoutine()
    {
        _isInvisibleBlinking = true;
        SetAlpha(Random.Range(0.25f, 0.55f));
        yield return new WaitForSeconds(Random.Range(0.05f, 0.10f));
        if (_state == State.Attacking)
        {
            SetAlpha(0f);
        }
        _isInvisibleBlinking = false;
    }

    private void StartRetreat()
    {
        _isRaging = false;
        _rageWarningSent = false;
        _timeWithoutPlayer = 0f;
        UpdateRageLight();
        _state = State.Retreating;
        _retreatBlinkVisible = true;
        _nextRetreatBlinkTime = Time.time;
        SetAlpha(1f);
        _retreatTarget = FindFurthestPointFromAllPlayers();
    }

    private void HandleRetreating()
    {
        // Blink rapidly while retreating
        if (Time.time >= _nextRetreatBlinkTime)
        {
            _nextRetreatBlinkTime = Time.time + retreatBlinkInterval;
            _retreatBlinkVisible = !_retreatBlinkVisible;
            SetAlpha(_retreatBlinkVisible ? 1f : 0.12f);
        }

        MoveTowards(_retreatTarget, retreatSpeed * StatMultiplier);
        if (FlatDistance(transform.position, _retreatTarget) <= 0.5f || IsStuck())
        {
            SetAlpha(1f);
            StartCoroutine(CooldownRoutine());
        }
    }

    private IEnumerator CooldownRoutine()
    {
        _state = State.Cooldown;
        _targetPlayer = null;
        yield return new WaitForSeconds(reacquireDelay);
        PickNewPatrolPoint();
        _state = State.Patrol;
    }

    private Vector3 FindFurthestPointFromAllPlayers()
    {
        PlayerHealth[] players = FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None);
        Vector3 bestPoint = transform.position;
        float bestMinDist = -1f;

        for (int i = 0; i < 24; i++)
        {
            float angle = (i / 24f) * Mathf.PI * 2f;
            Vector3 candidate = _arenaCenter + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * arenaRadius;
            candidate.y = transform.position.y;

            float minDist = float.MaxValue;
            foreach (var p in players)
            {
                float d = Vector3.Distance(candidate, p.transform.position);
                if (d < minDist) minDist = d;
            }

            if (minDist > bestMinDist)
            {
                bestMinDist = minDist;
                bestPoint = candidate;
            }
        }

        return bestPoint;
    }

    private void MoveTowards(Vector3 target, float speed)
    {
        if (!_agent.isOnNavMesh) return;

        _movedThisFrame = true;
        _agent.isStopped = false;
        _agent.speed = speed;

        // Snap the target onto the walkable area
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 4f, _agent.areaMask)) target = hit.position;
        _agent.SetDestination(target);

        // Track how long we have wanted to move but could not
        bool blocked = !_agent.pathPending && _agent.velocity.magnitude < speed * 0.2f;
        _stuckTime = blocked ? _stuckTime + Time.deltaTime : 0f;
    }

    private bool IsStuck()
    {
        if (_stuckTime < 0.4f) return false;
        _stuckTime = 0f;
        return true;
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    // The player's collider is offset from its pivot, so aim at the collider
    private static Vector3 BodyPosition(PlayerHealth player)
    {
        var cc = player.GetComponent<CharacterController>();
        return cc != null ? player.transform.TransformPoint(cc.center) : player.transform.position;
    }

    private void SetAlpha(float alpha)
    {
        float clamped = Mathf.Clamp01(alpha);
        if (IsSpawned && IsServer)
        {
            _netAlpha.Value = clamped;
        }
        ApplyAlphaVisuals(clamped);
    }

    private void ApplyAlphaVisuals(float alpha)
    {
        _currentAlpha = Mathf.Clamp01(alpha);
        bool visible = _currentAlpha > 0.01f;

        if (_renderers != null)
        {
            foreach (var r in _renderers)
            {
                if (r != null) r.enabled = visible;
            }
        }

        if (_lights != null)
        {
            foreach (var l in _lights)
            {
                if (l != null) l.enabled = visible;
            }
        }

        foreach (var mat in _materials)
        {
            if (mat == null) continue;
            if (mat.HasProperty(BaseColorId))
            {
                Color c = mat.GetColor(BaseColorId);
                c.a = _currentAlpha;
                mat.SetColor(BaseColorId, c);
            }
            else if (mat.HasProperty(ColorId))
            {
                Color c = mat.GetColor(ColorId);
                c.a = _currentAlpha;
                mat.SetColor(ColorId, c);
            }
        }
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
        foreach (var mat in _materials)
        {
            if (mat != null) Destroy(mat);
        }
    }
}
