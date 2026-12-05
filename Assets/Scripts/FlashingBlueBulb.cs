using System.Collections;
using UnityEngine;

public class FlashingBlueBulb : MonoBehaviour
{
    [Header("Colors & Intensity")]
    [SerializeField] private Color bulbColor = new Color(0.62f, 0.80f, 1.0f, 1f);
    [SerializeField] private float onEmissionIntensity = 3.0f;
    [SerializeField] private float offEmissionIntensity = 0.0f;
    [SerializeField] private float onLightIntensity = 12.0f;
    [SerializeField] private float lightRange = 14.0f;

    [Header("Timing (Seconds)")]
    [SerializeField] private float minInterval = 2.5f;
    [SerializeField] private float maxInterval = 7.5f;
    [SerializeField] private float minFlashDuration = 0.06f;
    [SerializeField] private float maxFlashDuration = 0.20f;

    private Renderer _renderer;
    private Material _materialInstance;
    private Light _pointLight;
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        _renderer = GetComponent<Renderer>();
        if (_renderer != null)
        {
            _materialInstance = _renderer.material;
            _materialInstance.EnableKeyword("_EMISSION");
            _materialInstance.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        _pointLight = GetComponent<Light>();
        if (_pointLight == null)
        {
            _pointLight = gameObject.AddComponent<Light>();
        }

        _pointLight.type = LightType.Point;
        _pointLight.color = bulbColor;
        _pointLight.range = lightRange;
        _pointLight.shadows = LightShadows.None;

        SetLightState(true);
    }

    private void Start()
    {
        StartCoroutine(FlickerOffRoutine());
    }

    private IEnumerator FlickerOffRoutine()
    {
        // Stagger initial wait so all 4 bulbs don't flicker off together
        yield return new WaitForSeconds(Random.Range(0.5f, maxInterval));

        while (true)
        {
            // Flash OFF
            SetLightState(false);
            yield return new WaitForSeconds(Random.Range(minFlashDuration, maxFlashDuration));

            // Back ON
            SetLightState(true);

            // Occasional quick double-flicker off
            if (Random.value < 0.25f)
            {
                yield return new WaitForSeconds(Random.Range(0.06f, 0.14f));
                SetLightState(false);
                yield return new WaitForSeconds(Random.Range(0.05f, 0.12f));
                SetLightState(true);
            }

            yield return new WaitForSeconds(Random.Range(minInterval, maxInterval));
        }
    }

    private void SetLightState(bool isOn)
    {
        if (_pointLight != null)
        {
            _pointLight.enabled = isOn;
            _pointLight.intensity = isOn ? onLightIntensity : 0f;
        }

        if (_materialInstance != null)
        {
            _materialInstance.SetColor(EmissionColorId, bulbColor * (isOn ? onEmissionIntensity : offEmissionIntensity));
        }
    }

    private void OnDestroy()
    {
        if (_materialInstance != null)
        {
            Destroy(_materialInstance);
        }
    }
}
