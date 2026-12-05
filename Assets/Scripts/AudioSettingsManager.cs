using System;
using UnityEngine;

public static class AudioSettingsManager
{
    private const string MasterKey = "Audio_Master";
    private const string BgmKey = "Audio_BGM";
    private const string SfxKey = "Audio_SFX";

    private static bool _loaded;
    private static float _master = 1f;
    private static float _bgm = 1f;
    private static float _sfx = 1f;

    public static event Action OnVolumeChanged;

    public static float MasterVolume
    {
        get { EnsureLoaded(); return _master; }
        set
        {
            EnsureLoaded();
            _master = Mathf.Clamp01(value);
            AudioListener.volume = _master;
            PlayerPrefs.SetFloat(MasterKey, _master);
            OnVolumeChanged?.Invoke();
        }
    }

    public static float BgmVolume
    {
        get { EnsureLoaded(); return _bgm; }
        set
        {
            EnsureLoaded();
            _bgm = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(BgmKey, _bgm);
            OnVolumeChanged?.Invoke();
        }
    }

    public static float SfxVolume
    {
        get { EnsureLoaded(); return _sfx; }
        set
        {
            EnsureLoaded();
            _sfx = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(SfxKey, _sfx);
            OnVolumeChanged?.Invoke();
        }
    }

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _master = PlayerPrefs.GetFloat(MasterKey, 1f);
        _bgm = PlayerPrefs.GetFloat(BgmKey, 1f);
        _sfx = PlayerPrefs.GetFloat(SfxKey, 1f);
        AudioListener.volume = _master;
    }

    public static void ApplySaved()
    {
        EnsureLoaded();
        AudioListener.volume = _master;
        OnVolumeChanged?.Invoke();
    }
}
