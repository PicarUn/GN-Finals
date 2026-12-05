using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class MainMenuController : MonoBehaviour
{
    [Header("Audio")]
    [SerializeField] private AudioClip menuBgm;
    [SerializeField] private AudioClip menuStartSound;
    [SerializeField] private AudioClip buttonClickSound;
    [SerializeField] private AudioClip buttonHoverSound;

    [Header("Scene")]
    [SerializeField] private string gameSceneName = "SampleScene";

    [Header("Panels")]
    [SerializeField] private GameObject settingsPanel;

    private const float BaseBgmVolume = 0.6f;
    private AudioSource _bgmSource;
    private AudioSource _sfxSource;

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

        nm.StartClient();
    }

    private void PlayClick(AudioClip clip)
    {
        if (clip != null) _sfxSource.PlayOneShot(clip, AudioSettingsManager.SfxVolume);
    }
}
