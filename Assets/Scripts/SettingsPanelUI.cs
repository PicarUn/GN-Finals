using UnityEngine;
using UnityEngine.UI;

public class SettingsPanelUI : MonoBehaviour
{
    [SerializeField] private Slider masterSlider;
    [SerializeField] private Text masterValueText;
    [SerializeField] private Slider bgmSlider;
    [SerializeField] private Text bgmValueText;
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private Text sfxValueText;

    private void OnEnable()
    {
        AudioSettingsManager.ApplySaved();

        if (masterSlider != null)
        {
            masterSlider.SetValueWithoutNotify(AudioSettingsManager.MasterVolume);
            masterSlider.onValueChanged.AddListener(OnMasterChanged);
        }
        if (bgmSlider != null)
        {
            bgmSlider.SetValueWithoutNotify(AudioSettingsManager.BgmVolume);
            bgmSlider.onValueChanged.AddListener(OnBgmChanged);
        }
        if (sfxSlider != null)
        {
            sfxSlider.SetValueWithoutNotify(AudioSettingsManager.SfxVolume);
            sfxSlider.onValueChanged.AddListener(OnSfxChanged);
        }

        RefreshLabels();
    }

    private void OnDisable()
    {
        if (masterSlider != null) masterSlider.onValueChanged.RemoveListener(OnMasterChanged);
        if (bgmSlider != null) bgmSlider.onValueChanged.RemoveListener(OnBgmChanged);
        if (sfxSlider != null) sfxSlider.onValueChanged.RemoveListener(OnSfxChanged);
        PlayerPrefs.Save();
    }

    private void OnMasterChanged(float val)
    {
        AudioSettingsManager.MasterVolume = val;
        RefreshLabels();
    }

    private void OnBgmChanged(float val)
    {
        AudioSettingsManager.BgmVolume = val;
        RefreshLabels();
    }

    private void OnSfxChanged(float val)
    {
        AudioSettingsManager.SfxVolume = val;
        RefreshLabels();
    }

    private void RefreshLabels()
    {
        if (masterValueText != null) masterValueText.text = Mathf.RoundToInt(AudioSettingsManager.MasterVolume * 100f) + "%";
        if (bgmValueText != null) bgmValueText.text = Mathf.RoundToInt(AudioSettingsManager.BgmVolume * 100f) + "%";
        if (sfxValueText != null) sfxValueText.text = Mathf.RoundToInt(AudioSettingsManager.SfxVolume * 100f) + "%";
    }
}
