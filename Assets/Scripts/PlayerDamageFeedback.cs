using System.Collections;
using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(PlayerHealth))]
public class PlayerDamageFeedback : MonoBehaviour
{
    [Header("Hit Sounds")]
    [SerializeField] private AudioClip attackA;
    [Range(0f, 1f)]
    [SerializeField] private float attackAVolume = 1f;
    [SerializeField] private AudioClip attackB;
    [Range(0f, 1f)]
    [SerializeField] private float attackBVolume = 1f;

    [Header("Red Flash")]
    [SerializeField] private Color flashColor = new Color(0.8f, 0f, 0f, 0.6f);
    [SerializeField] private float flashDuration = 0.6f;

    [Header("Camera Shake")]
    [SerializeField] private float shakeDuration = 0.4f;
    [SerializeField] private float shakeStrength = 0.18f;

    private PlayerHealth _health;
    private AudioSource _source;
    private Transform _camera;
    private Vector3 _cameraHome;
    private Coroutine _shake;
    private float _lastHealth;
    private float _flash;

    private void Awake()
    {
        _health = GetComponent<PlayerHealth>();
        _source = gameObject.AddComponent<AudioSource>();
        _source.playOnAwake = false;
        _source.spatialBlend = 0f;
        var cam = GetComponentInChildren<Camera>();
        if (cam != null)
        {
            _camera = cam.transform;
            _cameraHome = _camera.localPosition;
        }
    }

    private void OnEnable()
    {
        _lastHealth = _health.CurrentHealth;
        _health.OnHealthChanged += HandleHealthChanged;
    }

    private void OnDisable()
    {
        _health.OnHealthChanged -= HandleHealthChanged;
    }

    private void HandleHealthChanged(float current, float max)
    {
        var netObj = GetComponent<NetworkObject>();
        if (netObj != null && !netObj.IsOwner) return;

        bool damaged = current < _lastHealth;
        _lastHealth = current;
        if (!damaged) return;

        bool useA = Random.value < 0.5f;
        AudioClip clip = useA ? attackA : attackB;
        if (clip != null) _source.PlayOneShot(clip, (useA ? attackAVolume : attackBVolume) * AudioSettingsManager.SfxVolume);

        _flash = 1f;
        if (_camera != null)
        {
            if (_shake != null) StopCoroutine(_shake);
            _shake = StartCoroutine(Shake());
        }
    }

    private IEnumerator Shake()
    {
        for (float t = 0f; t < shakeDuration; t += Time.deltaTime)
        {
            float fade = 1f - t / shakeDuration;
            _camera.localPosition = _cameraHome + Random.insideUnitSphere * shakeStrength * fade;
            yield return null;
        }
        _camera.localPosition = _cameraHome;
    }

    private void Update()
    {
        _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime / Mathf.Max(0.01f, flashDuration));
    }

    private void OnGUI()
    {
        if (_flash <= 0f) return;

        Color previous = GUI.color;
        GUI.color = new Color(flashColor.r, flashColor.g, flashColor.b, flashColor.a * _flash);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
