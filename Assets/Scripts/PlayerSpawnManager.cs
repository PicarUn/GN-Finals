using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class PlayerSpawnManager : MonoBehaviour
{
    [SerializeField] private string spawnParentName = "Player Spawns";

    private readonly List<Transform> _spawns = new List<Transform>();
    private readonly List<int> _availableIndices = new List<int>();
    private readonly HashSet<ulong> _positionedClients = new HashSet<ulong>();

    private void Start()
    {
        var nm = NetworkManager.Singleton;
        if (nm != null)
        {
            nm.NetworkConfig.ConnectionApproval = true;
            nm.ConnectionApprovalCallback = ApprovalCheck;
            nm.OnServerStarted += HandleServerStarted;
        }
    }

    public void ResetSpawns()
    {
        _positionedClients.Clear();
        _availableIndices.Clear();
    }

    private void HandleServerStarted()
    {
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.SceneManager != null)
        {
            nm.SceneManager.OnLoadComplete += HandleClientSceneLoaded;
        }
    }

    private void RefreshSpawnsIfNeeded()
    {
        _spawns.Clear();
        GameObject parent = GameObject.Find(spawnParentName);
        if (parent != null)
        {
            foreach (Transform child in parent.transform)
            {
                _spawns.Add(child);
            }
        }

        if (_availableIndices.Count == 0 && _spawns.Count > 0)
        {
            for (int i = 0; i < _spawns.Count; i++)
            {
                _availableIndices.Add(i);
            }
        }
    }

    private void ApprovalCheck(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        response.Approved = true;
        response.CreatePlayerObject = true;

        RefreshSpawnsIfNeeded();
        if (_spawns.Count > 0)
        {
            Transform spawn = GetNextSpawn();
            response.Position = spawn.position;
            response.Rotation = spawn.rotation;
            _positionedClients.Add(request.ClientNetworkId);
        }
    }

    private void HandleClientSceneLoaded(ulong clientId, string sceneName, LoadSceneMode loadSceneMode)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;
        if (_positionedClients.Contains(clientId)) return;

        RefreshSpawnsIfNeeded();
        if (_spawns.Count == 0) return;

        if (nm.ConnectedClients.TryGetValue(clientId, out var client) && client.PlayerObject != null)
        {
            Transform spawn = GetNextSpawn();
            var fpc = client.PlayerObject.GetComponent<FirstPersonController>();
            if (fpc != null)
            {
                var rpcParams = new ClientRpcParams
                {
                    Send = new ClientRpcSendParams { TargetClientIds = new[] { clientId } }
                };
                fpc.TeleportClientRpc(spawn.position, spawn.rotation, rpcParams);
            }
            else
            {
                var cc = client.PlayerObject.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                client.PlayerObject.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
                if (cc != null) cc.enabled = true;
            }
            _positionedClients.Add(clientId);
        }
    }

    private Transform GetNextSpawn()
    {
        if (_availableIndices.Count == 0)
        {
            for (int i = 0; i < _spawns.Count; i++)
            {
                _availableIndices.Add(i);
            }
        }

        int pick = Random.Range(0, _availableIndices.Count);
        int spawnIndex = _availableIndices[pick];
        _availableIndices.RemoveAt(pick);
        return _spawns[spawnIndex];
    }
}
