using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

public class MainMenuController : MonoBehaviour
{
    private const string LastIpPrefsKey = "LastHostIP";

    [Header("Audio")]
    [SerializeField] private AudioClip menuBgm;
    [SerializeField] private AudioClip menuStartSound;
    [SerializeField] private AudioClip buttonClickSound;
    [SerializeField] private AudioClip buttonHoverSound;

    [Header("Scene")]
    [SerializeField] private string gameSceneName = "SampleScene";

    [Header("Panels")]
    [SerializeField] private GameObject settingsPanel;

    [Header("Networking")]
    [SerializeField] private InputField ipInputField;
    [SerializeField] private string defaultIp = "127.0.0.1";
    [SerializeField] private ushort port = 7777;

    private const float BaseBgmVolume = 0.6f;
    private AudioSource _bgmSource;
    private AudioSource _sfxSource;
    private InputField _runtimeIpInputField;

    private void Awake()
    {
        AudioSettingsManager.ApplySaved();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        _bgmSource = gameObject.AddComponent<AudioSource>();
        _bgmSource.clip = menuBgm;
        _bgmSource.loop = true;
        _bgmSource.volume = BaseBgmVolume * AudioSettingsManager.BgmVolume;
        _bgmSource.spatialBlend = 0f;
        if (menuBgm != null) _bgmSource.Play();

        _sfxSource = gameObject.AddComponent<AudioSource>();
        _sfxSource.playOnAwake = false;
        _sfxSource.spatialBlend = 0f;
    }

    private void Start()
    {
        EnsureIpInputField();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        AudioSettingsManager.OnVolumeChanged += UpdateBgmVolume;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        AudioSettingsManager.OnVolumeChanged -= UpdateBgmVolume;
    }

    private void UpdateBgmVolume()
    {
        if (_bgmSource != null) _bgmSource.volume = BaseBgmVolume * AudioSettingsManager.BgmVolume;
    }

    public void OpenSettings()
    {
        PlayClick(buttonClickSound);
        if (settingsPanel != null) settingsPanel.SetActive(true);
    }

    public void CloseSettings()
    {
        PlayClick(buttonClickSound);
        if (settingsPanel != null) settingsPanel.SetActive(false);
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "MainMenu")
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (_bgmSource != null && menuBgm != null && !_bgmSource.isPlaying)
                _bgmSource.Play();
            EnsureIpInputField();
        }
        else
        {
            if (_bgmSource != null && _bgmSource.isPlaying)
                _bgmSource.Stop();
        }
    }

    public void PlayHover()
    {
        if (buttonHoverSound != null) _sfxSource.PlayOneShot(buttonHoverSound, AudioSettingsManager.SfxVolume);
    }

    public void OnHostClicked()
    {
        PlayClick(menuStartSound != null ? menuStartSound : buttonClickSound);
        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        var transport = nm.GetComponent<UnityTransport>();
        if (transport != null)
        {
            transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
        }

        if (nm.StartHost())
        {
            var menuListener = FindFirstObjectByType<AudioListener>();
            if (menuListener != null && menuListener.GetComponentInParent<NetworkObject>() == null)
                menuListener.enabled = false;
            nm.SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single);
        }
    }

    public void OnJoinClicked()
    {
        PlayClick(buttonClickSound);
        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        string targetIp = GetTargetIp();
        PlayerPrefs.SetString(LastIpPrefsKey, targetIp);
        PlayerPrefs.Save();

        var transport = nm.GetComponent<UnityTransport>();
        if (transport != null)
        {
            transport.SetConnectionData(targetIp, port);
        }

        nm.StartClient();
    }

    private string GetTargetIp()
    {
        InputField activeField = ipInputField != null ? ipInputField : _runtimeIpInputField;
        string raw = activeField != null ? activeField.text : defaultIp;
        if (string.IsNullOrWhiteSpace(raw)) return defaultIp;

        string cleaned = raw.Trim();
        int slashIndex = cleaned.IndexOf('/');
        if (slashIndex > 0)
        {
            cleaned = cleaned.Substring(0, slashIndex).Trim();
        }

        return string.IsNullOrEmpty(cleaned) ? defaultIp : cleaned;
    }

    private void EnsureIpInputField()
    {
        string savedIp = PlayerPrefs.GetString(LastIpPrefsKey, defaultIp);

        if (ipInputField != null)
        {
            if (string.IsNullOrWhiteSpace(ipInputField.text))
                ipInputField.text = savedIp;
            return;
        }

        if (_runtimeIpInputField != null) return;

        GameObject joinButton = GameObject.Find("JoinButton");
        RectTransform parentRect = joinButton != null
            ? joinButton.transform.parent as RectTransform
            : FindFirstObjectByType<Canvas>()?.GetComponent<RectTransform>();
        if (parentRect == null) return;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");

        GameObject container = new GameObject("HostIpInputField", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
        container.transform.SetParent(parentRect, false);
        if (joinButton != null)
        {
            container.transform.SetSiblingIndex(joinButton.transform.GetSiblingIndex() + 1);
        }

        RectTransform containerRect = container.GetComponent<RectTransform>();
        containerRect.anchorMin = new Vector2(0.5f, 0.5f);
        containerRect.anchorMax = new Vector2(0.5f, 0.5f);
        containerRect.pivot = new Vector2(0.5f, 0.5f);
        containerRect.sizeDelta = new Vector2(340f, 60f);

        if (joinButton != null && joinButton.TryGetComponent<RectTransform>(out var joinRect))
        {
            float joinHalfWidth = joinRect.sizeDelta.x * joinRect.localScale.x * 0.5f;
            containerRect.anchoredPosition = new Vector2(
                joinRect.anchoredPosition.x + joinHalfWidth + 195f,
                joinRect.anchoredPosition.y);
        }
        else
        {
            containerRect.anchoredPosition = new Vector2(0f, -288f);
        }

        Image bg = container.GetComponent<Image>();
        bg.color = new Color(0.08f, 0.08f, 0.1f, 0.88f);

        GameObject labelObj = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        labelObj.transform.SetParent(container.transform, false);
        RectTransform labelRect = labelObj.GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0f, 1f);
        labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.pivot = new Vector2(0.5f, 0f);
        labelRect.anchoredPosition = new Vector2(0f, 6f);
        labelRect.sizeDelta = new Vector2(0f, 28f);
        Text labelText = labelObj.GetComponent<Text>();
        labelText.font = font;
        labelText.fontSize = 20;
        labelText.fontStyle = FontStyle.Bold;
        labelText.alignment = TextAnchor.LowerLeft;
        labelText.color = new Color(0.85f, 0.85f, 0.85f, 1f);
        labelText.text = "HOST IP (LAN / ZEROTIER)";
        labelText.raycastTarget = false;

        GameObject placeholderObj = new GameObject("Placeholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        placeholderObj.transform.SetParent(container.transform, false);
        RectTransform phRect = placeholderObj.GetComponent<RectTransform>();
        phRect.anchorMin = Vector2.zero;
        phRect.anchorMax = Vector2.one;
        phRect.offsetMin = new Vector2(14f, 6f);
        phRect.offsetMax = new Vector2(-14f, -6f);
        Text placeholderText = placeholderObj.GetComponent<Text>();
        placeholderText.font = font;
        placeholderText.fontSize = 24;
        placeholderText.fontStyle = FontStyle.Italic;
        placeholderText.alignment = TextAnchor.MiddleLeft;
        placeholderText.color = new Color(0.6f, 0.6f, 0.6f, 0.8f);
        placeholderText.text = "127.0.0.1";
        placeholderText.raycastTarget = false;

        GameObject textObj = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObj.transform.SetParent(container.transform, false);
        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(14f, 6f);
        textRect.offsetMax = new Vector2(-14f, -6f);
        Text inputText = textObj.GetComponent<Text>();
        inputText.font = font;
        inputText.fontSize = 26;
        inputText.alignment = TextAnchor.MiddleLeft;
        inputText.color = Color.white;
        inputText.supportRichText = false;

        InputField field = container.GetComponent<InputField>();
        field.targetGraphic = bg;
        field.textComponent = inputText;
        field.placeholder = placeholderText;
        field.caretColor = Color.white;
        field.selectionColor = new Color(0.25f, 0.55f, 0.95f, 0.5f);
        field.contentType = InputField.ContentType.Standard;
        field.lineType = InputField.LineType.SingleLine;
        field.text = savedIp;

        _runtimeIpInputField = field;
    }

    private void PlayClick(AudioClip clip)
    {
        if (clip != null) _sfxSource.PlayOneShot(clip, AudioSettingsManager.SfxVolume);
    }
}
