using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.Netcode;

// Lives on the DeathCanvas inside a player, and only reacts to that player
public class DeathScreen : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private CanvasGroup panel;
    [SerializeField] private Text survivalText;
    [SerializeField] private string survivalFormat = "You survived {0:00}:{1:00}";

    [Header("Death Sounds")]
    [SerializeField] private AudioClip deathA;
    [Range(0f, 1f)]
    [SerializeField] private float deathAVolume = 1f;
    [SerializeField] private AudioClip deathB;
    [Range(0f, 1f)]
    [SerializeField] private float deathBVolume = 1f;

    [Header("Button Sounds")]
    [SerializeField] private AudioClip buttonClickSound;
    [SerializeField] private AudioClip buttonHoverSound;

    [Header("Timing")]
    [SerializeField] private float screenDelay = 1f;
    [SerializeField] private float fadeDuration = 1f;

    private PlayerHealth _health;
    private AudioSource _source;
    private bool _dead;
    private bool _spectating;
    private bool _showing;
    private bool _hoveringMainMenu;
    private float _startTime;
    private float _survivalTime;
    private Camera _ownCamera;
    private AudioListener _ownListener;
    private Camera _spectateCamera;
    private AudioListener _spectateListener;

    private void Awake()
    {
        _health = GetComponentInParent<PlayerHealth>();
        _source = gameObject.AddComponent<AudioSource>();
        _source.playOnAwake = false;
        _source.spatialBlend = 0f;
        _startTime = Time.time;
        if (panel != null) panel.gameObject.SetActive(false);

        if (_health != null)
        {
            _ownCamera = _health.GetComponentInChildren<Camera>(true);
            _ownListener = _health.GetComponentInChildren<AudioListener>(true);
        }
    }

    private void OnEnable()
    {
        if (_health != null) _health.OnDied += HandleDied;
    }

    private void OnDisable()
    {
        if (_health != null) _health.OnDied -= HandleDied;
        StopSpectating();
    }

    private void HandleDied()
    {
        if (_dead) return;
        _dead = true;

        float refStart = (GameStartManager.Instance != null && GameStartManager.Instance.MatchStartTime > 0f)
            ? GameStartManager.Instance.MatchStartTime
            : _startTime;
        _survivalTime = Mathf.Max(0f, Time.time - refStart);

        bool useA = Random.value < 0.5f;
        AudioClip clip = useA ? deathA : deathB;
        if (clip != null) _source.PlayOneShot(clip, (useA ? deathAVolume : deathBVolume) * AudioSettingsManager.SfxVolume);

        // Take away control
        var movement = _health.GetComponent<FirstPersonController>();
        if (movement != null) movement.enabled = false;
        var thrower = _health.GetComponent<BottleThrower>();
        if (thrower != null) thrower.enabled = false;

        if (GameStartManager.Instance != null && NetworkManager.Singleton != null)
        {
            GameStartManager.Instance.ReportPlayerDeathServerRpc(NetworkManager.Singleton.LocalClientId, _survivalTime);
        }

        StartCoroutine(DeathFlowRoutine());
    }

    private IEnumerator DeathFlowRoutine()
    {
        yield return new WaitForSecondsRealtime(screenDelay);

        // If another player is still alive, spectate them until everyone is dead
        if (GameStartManager.Instance != null && !GameStartManager.Instance.AllPlayersDead)
        {
            StartSpectatingAlivePlayer();
            while (GameStartManager.Instance != null && !GameStartManager.Instance.AllPlayersDead)
            {
                if (_spectateCamera == null || !_spectateCamera.gameObject.activeInHierarchy)
                {
                    StartSpectatingAlivePlayer();
                }
                yield return null;
            }
            StopSpectating();
        }

        int minutes = (int)(_survivalTime / 60f);
        int seconds = (int)(_survivalTime % 60f);
        if (survivalText != null)
            survivalText.text = string.Format(survivalFormat, minutes, seconds);

        if (panel != null)
        {
            panel.alpha = 0f;
            panel.gameObject.SetActive(true);
        }
        _showing = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (panel != null)
        {
            for (float t = 0f; t < fadeDuration; t += Time.unscaledDeltaTime)
            {
                panel.alpha = t / fadeDuration;
                yield return null;
            }
            panel.alpha = 1f;
        }
    }

    private void StartSpectatingAlivePlayer()
    {
        foreach (var player in FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None))
        {
            if (player == _health || player.CurrentHealth <= 0f) continue;

            var cam = player.GetComponentInChildren<Camera>(true);
            var listener = player.GetComponentInChildren<AudioListener>(true);
            if (cam != null)
            {
                _spectateCamera = cam;
                _spectateListener = listener;
                _spectateCamera.gameObject.SetActive(true);
                if (_spectateListener != null) _spectateListener.enabled = true;

                if (_ownListener != null && _spectateListener != null) _ownListener.enabled = false;
                if (_ownCamera != null) _ownCamera.gameObject.SetActive(false);
                _spectating = true;
                return;
            }
        }
    }

    private void StopSpectating()
    {
        if (!_spectating) return;
        _spectating = false;

        if (_ownCamera != null) _ownCamera.gameObject.SetActive(true);
        if (_ownListener != null) _ownListener.enabled = true;

        if (_spectateCamera != null) _spectateCamera.gameObject.SetActive(false);
        if (_spectateListener != null) _spectateListener.enabled = false;
        _spectateCamera = null;
        _spectateListener = null;
    }

    private void Update()
    {
        var netObj = GetComponentInParent<NetworkObject>();
        if (netObj != null && !netObj.IsOwner) return;

        bool canRematch = GameStartManager.Instance == null || GameStartManager.Instance.AllPlayersDead;
        if (_showing && canRematch && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        {
            Restart();
        }
    }

    public void ResetForRematch()
    {
        StopAllCoroutines();
        StopSpectating();
        _dead = false;
        _showing = false;
        _startTime = Time.time;
        if (panel != null) panel.gameObject.SetActive(false);
    }

    public void PlayHoverSound()
    {
        if (buttonHoverSound != null && _source != null)
        {
            _source.PlayOneShot(buttonHoverSound, AudioSettingsManager.SfxVolume);
        }
    }

    private void PlayClickSound(bool persistAcrossScene = false)
    {
        if (buttonClickSound == null) return;
        if (persistAcrossScene)
        {
            var go = new GameObject("ButtonClickSound");
            DontDestroyOnLoad(go);
            var src = go.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.PlayOneShot(buttonClickSound, AudioSettingsManager.SfxVolume);
            Destroy(go, buttonClickSound.length + 0.1f);
        }
        else if (_source != null)
        {
            _source.PlayOneShot(buttonClickSound, AudioSettingsManager.SfxVolume);
        }
    }

    public void ReturnToMainMenu()
    {
        PlayClickSound(persistAcrossScene: true);
        StopSpectating();
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.Shutdown();
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        SceneManager.LoadScene("MainMenu");
    }

    // Called by the Restart/Rematch button or R key once both players are dead
    public void Restart()
    {
        if (GameStartManager.Instance != null)
        {
            if (!GameStartManager.Instance.AllPlayersDead) return;
            PlayClickSound(persistAcrossScene: true);
            GameStartManager.Instance.RequestRematchServerRpc();
        }
    }

    private void OnGUI()
    {
        var netObj = GetComponentInParent<NetworkObject>();
        if (netObj != null && !netObj.IsOwner) return;

        if (_spectating)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                fontSize = 24,
                alignment = TextAnchor.UpperCenter,
                fontStyle = FontStyle.Bold
            };
            style.normal.textColor = new Color(0.85f, 0.9f, 1f, 0.9f);
            GUI.Label(new Rect(0, 24, Screen.width, 40), "SPECTATING - Waiting for rematch...", style);
        }

        if (_showing)
        {
            if (GameStartManager.Instance != null && !string.IsNullOrEmpty(GameStartManager.Instance.BestTimesText))
            {
                var boxStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 22,
                    alignment = TextAnchor.UpperLeft,
                    padding = new RectOffset(16, 16, 14, 14)
                };
                boxStyle.normal.textColor = Color.white;

                float width = 320f;
                float height = 240f;
                Rect rect = new Rect(Screen.width - width - 40f, (Screen.height - height) * 0.5f, width, height);
                GUI.Box(rect, GameStartManager.Instance.BestTimesText, boxStyle);
            }

            var btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold
            };
            float btnW = 220f;
            float btnH = 48f;
            Rect menuBtnRect = new Rect((Screen.width - btnW) * 0.5f, Screen.height - 90f, btnW, btnH);
            if (Event.current.type == EventType.Repaint)
            {
                bool isHovering = menuBtnRect.Contains(Event.current.mousePosition);
                if (isHovering && !_hoveringMainMenu) PlayHoverSound();
                _hoveringMainMenu = isHovering;
            }
            if (GUI.Button(menuBtnRect, "MAIN MENU", btnStyle))
            {
                ReturnToMainMenu();
            }
        }
    }
}
