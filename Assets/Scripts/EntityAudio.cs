using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(EntityAI))]
public class EntityAudio : NetworkBehaviour
{
    [Header("Patrol Sounds")]
    [SerializeField] private AudioClip entityA;
    [Range(0f, 1f)]
    [SerializeField] private float entityAVolume = 0.8f;
    [SerializeField] private AudioClip entityB;
    [Range(0f, 1f)]
    [SerializeField] private float entityBVolume = 0.8f;
    [SerializeField] private float minPatrolInterval = 4f;
    [SerializeField] private float maxPatrolInterval = 10f;

    [Header("Being Looked At (plays Entity C)")]
    [SerializeField] private AudioClip entityC;
    [Range(0f, 1f)]
    [SerializeField] private float lookChance = 0.35f;
    [Range(0f, 1f)]
    [SerializeField] private float lookVolume = 1f;
    [SerializeField] private float lookAngle = 20f;
    [SerializeField] private float lookDistance = 20f;
    [SerializeField] private float lookCooldown = 8f;

    [Header("Rage Warning Sound (plays 2s before rage)")]
    [SerializeField] private AudioClip rageWarningSound;
    [Range(0f, 1f)]
    [SerializeField] private float rageWarningVolume = 1f;

    [Header("3D Sound")]
    [SerializeField] private float fullVolumeDistance = 4f;
    [SerializeField] private float maxHearingDistance = 35f;

    private EntityAI _entity;
    private AudioSource _source;
    private float _nextPatrolSound;
    private float _nextLookRoll;
    private bool _wasLookedAt;

    private void Awake()
    {
        _entity = GetComponent<EntityAI>();
        _source = gameObject.AddComponent<AudioSource>();
        _source.playOnAwake = false;
        _source.spatialBlend = 1f;
        _source.rolloffMode = AudioRolloffMode.Linear;
        _source.minDistance = fullVolumeDistance;
        _source.maxDistance = maxHearingDistance;
        ScheduleNextPatrolSound();
    }

    private void OnEnable()
    {
        if (_entity != null)
        {
            _entity.OnRageWarning += HandleRageWarning;
            _entity.OnGrabStarted += HandleGrabStarted;
        }
    }

    private void OnDisable()
    {
        if (_entity != null)
        {
            _entity.OnRageWarning -= HandleRageWarning;
            _entity.OnGrabStarted -= HandleGrabStarted;
        }
    }

    private void HandleGrabStarted()
    {
        if (IsSpawned)
        {
            if (IsServer) PlayGrabSoundClientRpc();
        }
        else
        {
            Play(entityC, lookVolume);
        }
    }

    [ClientRpc]
    private void PlayGrabSoundClientRpc()
    {
        Play(entityC, lookVolume);
    }

    private void HandleRageWarning()
    {
        if (IsSpawned)
        {
            if (IsServer) PlayRageWarningClientRpc();
        }
        else
        {
            Play(rageWarningSound, rageWarningVolume);
        }
    }

    [ClientRpc]
    private void PlayRageWarningClientRpc()
    {
        Play(rageWarningSound, rageWarningVolume);
    }

    private void Update()
    {
        // Roll only at the moment the player starts looking, not every frame
        bool lookedAt = IsLookedAt();
        if (lookedAt && !_wasLookedAt && Time.time >= _nextLookRoll && !_source.isPlaying)
        {
            _nextLookRoll = Time.time + lookCooldown;
            if (Random.value < lookChance) Play(entityC, lookVolume);
        }
        _wasLookedAt = lookedAt;

        if ((!IsSpawned || IsServer) && _entity.IsPatrolling && Time.time >= _nextPatrolSound)
        {
            ScheduleNextPatrolSound();
            if (GameStartManager.Instance != null && !GameStartManager.Instance.GameStarted) return;
            if (_source.isPlaying) return;

            bool useA = Random.value < 0.5f;
            if (IsSpawned) PlayPatrolSoundClientRpc(useA);
            else Play(useA ? entityA : entityB, useA ? entityAVolume : entityBVolume);
        }
    }

    [ClientRpc]
    private void PlayPatrolSoundClientRpc(bool useA)
    {
        if (_source.isPlaying) return;
        Play(useA ? entityA : entityB, useA ? entityAVolume : entityBVolume);
    }

    private void ScheduleNextPatrolSound()
    {
        _nextPatrolSound = Time.time + Random.Range(minPatrolInterval, maxPatrolInterval);
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null) _source.PlayOneShot(clip, volume * AudioSettingsManager.SfxVolume);
    }

    private bool IsLookedAt()
    {
        Camera cam = Camera.main;
        if (cam == null || _entity.IsFullyInvisible) return false;

        Vector3 center = transform.position + Vector3.up * 1.7f;
        Vector3 toEntity = center - cam.transform.position;
        float distance = toEntity.magnitude;
        if (distance > lookDistance || Vector3.Angle(cam.transform.forward, toEntity) > lookAngle) return false;

        // Walls block the view
        foreach (var hit in Physics.RaycastAll(cam.transform.position, toEntity.normalized, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(transform) || hit.transform.IsChildOf(cam.transform.root)) continue;
            return false;
        }
        return true;
    }
}
