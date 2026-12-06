using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class GameStartManager : NetworkBehaviour
{
    public static GameStartManager Instance { get; private set; }

    [Header("Audio")]
    [SerializeField] private AudioClip ingameBgm;
    [Range(0f, 1f)]
    [SerializeField] private float bgmVolume = 0.5f;

    [Header("Countdown UI")]
    [SerializeField] private GameObject taskImageObject;

    private readonly NetworkVariable<int> _countdown = new NetworkVariable<int>(
        -1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<bool> _allPlayersDead = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private static readonly List<(string name, float time)> BestTimes = new List<(string, float)>();
    private readonly HashSet<ulong> _deadClients = new HashSet<ulong>();
    private AudioSource _bgmSource;
    private bool _rematchLoading;

    public bool GameStarted => _countdown.Value == 0;
    public bool AllPlayersDead => _allPlayersDead.Value;
    public float MatchStartTime { get; private set; }
    public string BestTimesText { get; private set; } = "";

    private void Awake()
    {
        Instance = this;
        AudioSettingsManager.ApplySaved();
        _bgmSource = gameObject.AddComponent<AudioSource>();
        _bgmSource.clip = ingameBgm;
        _bgmSource.loop = true;
        _bgmSource.volume = bgmVolume * AudioSettingsManager.BgmVolume;
        _bgmSource.spatialBlend = 0f;
        if (ingameBgm != null) _bgmSource.Play();
        if (taskImageObject != null) taskImageObject.SetActive(false);
    }

    private void OnEnable()
    {
        AudioSettingsManager.OnVolumeChanged += UpdateBgmVolume;
    }

    private void OnDisable()
    {
        AudioSettingsManager.OnVolumeChanged -= UpdateBgmVolume;
    }

    private void UpdateBgmVolume()
    {
        if (_bgmSource != null) _bgmSource.volume = bgmVolume * AudioSettingsManager.BgmVolume;
    }

    public override void OnNetworkSpawn()
    {
        _countdown.OnValueChanged += HandleCountdownChanged;
        UpdateTaskImage(_countdown.Value);

        if (IsServer)
        {
            _deadClients.Clear();
            _allPlayersDead.Value = false;
            _rematchLoading = false;
            StartCoroutine(WaitAndCountdownRoutine());
        }
    }

    public override void OnNetworkDespawn()
    {
        _countdown.OnValueChanged -= HandleCountdownChanged;
    }

    private void HandleCountdownChanged(int oldVal, int newVal)
    {
        UpdateTaskImage(newVal);
    }

    private void UpdateTaskImage(int countdownValue)
    {
        if (taskImageObject != null)
        {
            taskImageObject.SetActive(countdownValue > 0);
        }
    }

    private IEnumerator WaitAndCountdownRoutine()
    {
        _countdown.Value = -1;

        while (NetworkManager.Singleton == null || NetworkManager.Singleton.ConnectedClientsIds.Count < 2)
        {
            yield return null;
        }

        for (int i = 5; i >= 1; i--)
        {
            _countdown.Value = i;
            yield return new WaitForSeconds(1f);
        }

        _countdown.Value = 0;
        MatchStartTime = Time.time;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void ReportPlayerDeathServerRpc(ulong clientId, float survivalTime)
    {
        if (!_deadClients.Add(clientId)) return;

        string playerName = "Player " + (clientId + 1);
        BestTimes.Add((playerName, survivalTime));
        BestTimes.Sort((a, b) => b.time.CompareTo(a.time));
        if (BestTimes.Count > 5) BestTimes.RemoveRange(5, BestTimes.Count - 5);

        string formatted = BuildBestTimesText();
        UpdateBestTimesClientRpc(formatted);

        CheckAllPlayersDead();
    }

    private void CheckAllPlayersDead()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        int connectedCount = nm.ConnectedClientsIds.Count;
        if (connectedCount > 0 && _deadClients.Count >= connectedCount)
        {
            _allPlayersDead.Value = true;
        }
    }

    private string BuildBestTimesText()
    {
        var sb = new StringBuilder();
        sb.AppendLine("BEST SURVIVAL TIMES");
        sb.AppendLine("-------------------");
        for (int i = 0; i < BestTimes.Count; i++)
        {
            int mins = (int)(BestTimes[i].time / 60f);
            int secs = (int)(BestTimes[i].time % 60f);
            sb.AppendLine($"{i + 1}. {BestTimes[i].name}  {mins:00}:{secs:00}");
        }
        return sb.ToString();
    }

    [ClientRpc]
    private void UpdateBestTimesClientRpc(string formattedText)
    {
        BestTimesText = formattedText;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestRematchServerRpc()
    {
        if (!_allPlayersDead.Value || _rematchLoading) return;
        _rematchLoading = true;

        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        var spawner = nm.GetComponent<PlayerSpawnManager>();
        if (spawner != null) spawner.ResetSpawns();

        // Reset player health before reloading scene
        foreach (var client in nm.ConnectedClientsList)
        {
            if (client.PlayerObject != null)
            {
                var health = client.PlayerObject.GetComponent<PlayerHealth>();
                if (health != null) health.ServerResetHealth();
            }
        }

        nm.SceneManager.LoadScene("SampleScene", LoadSceneMode.Single);
    }

    private void OnGUI()
    {
        if (!IsSpawned || _countdown.Value == 0) return;

        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = _countdown.Value > 0 ? 72 : 36,
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold
        };
        style.normal.textColor = Color.white;

        string text = _countdown.Value < 0
            ? "Waiting for second player..."
            : _countdown.Value.ToString();

        GUI.Label(new Rect(0, 0, Screen.width, Screen.height), text, style);
    }
}
