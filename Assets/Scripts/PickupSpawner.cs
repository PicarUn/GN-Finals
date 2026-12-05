using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.Netcode;

public class PickupSpawner : NetworkBehaviour
{
    [Header("Spawn Area")]
    [SerializeField] private Vector3 areaCenter = new Vector3(0f, 0.2f, 0f);
    [SerializeField] private Vector2 areaSize = new Vector2(28f, 28f);
    [SerializeField] private float minDistanceFromPlayer = 6f;
    [SerializeField] private float minDistanceBetweenPickups = 4f;
    [SerializeField] private float pickupRadius = 1.2f;
    [Tooltip("Height of pickups above the floor")]
    [SerializeField] private float floatHeight = 0.5f;

    [Header("Health (spawned once, never respawns)")]
    [SerializeField] private int healthPickupCount = 2;
    [SerializeField] private float healAmount = 50f;
    [SerializeField] private GameObject healthPrefab;
    [SerializeField] private AudioClip healthSound;
    [Range(0f, 1f)]
    [SerializeField] private float healthVolume = 1f;

    [Header("Ammo")]
    [SerializeField] private int maxAmmoPickups = 2;
    [SerializeField] private float ammoRespawnTime = 15f;
    [SerializeField] private AudioClip ammoSound;
    [Range(0f, 1f)]
    [SerializeField] private float ammoVolume = 1f;
    [SerializeField] private GameObject ammoPrefab;

    private readonly Dictionary<int, Pickup> _pickupsById = new Dictionary<int, Pickup>();
    private int _nextId = 1;
    private float _nextAmmoSpawn;
    private bool _initialSpawned;

    private void Update()
    {
        if (IsSpawned && !IsServer) return;
        if (GameStartManager.Instance != null && !GameStartManager.Instance.GameStarted) return;

        if (!_initialSpawned)
        {
            _initialSpawned = true;
            for (int i = 0; i < healthPickupCount; i++) ServerSpawn(Pickup.Kind.Health);
            for (int i = 0; i < maxAmmoPickups; i++) ServerSpawn(Pickup.Kind.Ammo);
            _nextAmmoSpawn = Time.time + ammoRespawnTime;
            return;
        }

        int ammo = 0;
        foreach (var kvp in _pickupsById)
        {
            if (kvp.Value != null && kvp.Value.Type == Pickup.Kind.Ammo) ammo++;
        }

        // The timer only runs while an ammo pickup is missing
        if (ammo >= maxAmmoPickups)
        {
            _nextAmmoSpawn = Time.time + ammoRespawnTime;
        }
        else if (Time.time >= _nextAmmoSpawn)
        {
            ServerSpawn(Pickup.Kind.Ammo);
            _nextAmmoSpawn = Time.time + ammoRespawnTime;
        }
    }

    private void ServerSpawn(Pickup.Kind kind)
    {
        if (!TryFindPoint(out Vector3 point))
        {
            Debug.LogWarning("PickupSpawner: no free spot found on the NavMesh.");
            return;
        }

        int id = _nextId++;
        Vector3 pos = point + Vector3.up * floatHeight;
        if (IsSpawned)
        {
            SpawnPickupClientRpc(id, (int)kind, pos);
        }
        else
        {
            SpawnLocalPickup(id, kind, pos);
        }
    }

    [ClientRpc]
    private void SpawnPickupClientRpc(int id, int kindInt, Vector3 pos)
    {
        SpawnLocalPickup(id, (Pickup.Kind)kindInt, pos);
    }

    private void SpawnLocalPickup(int id, Pickup.Kind kind, Vector3 pos)
    {
        GameObject prefab = kind == Pickup.Kind.Health ? healthPrefab : ammoPrefab;
        if (prefab == null)
        {
            Debug.LogWarning("PickupSpawner: no prefab assigned for " + kind);
            return;
        }

        GameObject root = Instantiate(prefab, pos, prefab.transform.rotation);
        var pickup = root.AddComponent<Pickup>();
        pickup.Setup(id, this, kind, pickupRadius, healAmount);
        _pickupsById[id] = pickup;
    }

    public void NotifyCollected(int id, Pickup.Kind kind, ulong collectorClientId)
    {
        if (IsSpawned)
        {
            DespawnPickupClientRpc(id, (int)kind, collectorClientId);
        }
        else
        {
            DespawnLocalPickup(id, kind, true);
        }
    }

    [ClientRpc]
    private void DespawnPickupClientRpc(int id, int kindInt, ulong collectorClientId)
    {
        bool isLocalCollector = NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == collectorClientId;
        DespawnLocalPickup(id, (Pickup.Kind)kindInt, isLocalCollector);
    }

    private void DespawnLocalPickup(int id, Pickup.Kind kind, bool playSound)
    {
        if (_pickupsById.TryGetValue(id, out var pickup) && pickup != null)
        {
            pickup.gameObject.SetActive(false);
            Destroy(pickup.gameObject);
        }
        _pickupsById.Remove(id);

        if (playSound)
        {
            AudioClip clip = kind == Pickup.Kind.Health ? healthSound : ammoSound;
            float vol = kind == Pickup.Kind.Health ? healthVolume : ammoVolume;
            if (clip != null)
            {
                var go = new GameObject("PickupSound");
                var source = go.AddComponent<AudioSource>();
                source.spatialBlend = 0f;
                source.PlayOneShot(clip, vol * AudioSettingsManager.SfxVolume);
                Destroy(go, clip.length + 0.1f);
            }
        }
    }

    private bool TryFindPoint(out Vector3 point)
    {
        var players = FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None);
        var entity = FindFirstObjectByType<EntityAI>();
        var path = new NavMeshPath();

        for (int i = 0; i < 100; i++)
        {
            Vector3 candidate = areaCenter + new Vector3(
                Random.Range(-0.5f, 0.5f) * areaSize.x, 0f, Random.Range(-0.5f, 0.5f) * areaSize.y);
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1f, NavMesh.AllAreas)) continue;

            // Must be reachable floor, not the top of a wall or beam
            if (entity != null && (!NavMesh.CalculatePath(entity.transform.position, hit.position, NavMesh.AllAreas, path)
                || path.status != NavMeshPathStatus.PathComplete)) continue;

            bool tooClose = false;
            foreach (var p in players)
            {
                var body = p.GetComponent<CharacterController>();
                Vector3 pos = body != null ? body.bounds.center : p.transform.position;
                pos.y = hit.position.y;
                if (Vector3.Distance(pos, hit.position) < minDistanceFromPlayer) tooClose = true;
            }
            foreach (var kvp in _pickupsById)
            {
                if (kvp.Value != null && Vector3.Distance(kvp.Value.transform.position, hit.position) < minDistanceBetweenPickups)
                    tooClose = true;
            }
            if (tooClose) continue;

            point = hit.position;
            return true;
        }

        point = Vector3.zero;
        return false;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireCube(areaCenter, new Vector3(areaSize.x, 0.1f, areaSize.y));
    }
}
