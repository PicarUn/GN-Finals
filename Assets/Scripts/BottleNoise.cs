using System;
using UnityEngine;

public class BottleNoise : MonoBehaviour
{
    public static event Action<Vector3> Landed;
    private bool _landed;
    private AudioClip _breakSound;
    private float _volume;
    private float _fullVolumeDistance;

    public void Setup(AudioClip breakSound, float volume, float fullVolumeDistance)
    {
        _breakSound = breakSound;
        _volume = volume;
        _fullVolumeDistance = fullVolumeDistance;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (_landed) return;
        _landed = true;
        Vector3 point = collision.GetContact(0).point;
        PlayBreakSound(point);
        Landed?.Invoke(point);
        Destroy(gameObject);
    }

    // Played from a separate object so it survives the bottle being destroyed
    private void PlayBreakSound(Vector3 point)
    {
        if (_breakSound == null) return;

        var go = new GameObject("BottleBreakSound");
        go.transform.position = point;
        var source = go.AddComponent<AudioSource>();
        source.clip = _breakSound;
        source.volume = _volume * AudioSettingsManager.SfxVolume;
        source.spatialBlend = 1f;
        source.minDistance = _fullVolumeDistance;
        source.Play();
        Destroy(go, _breakSound.length + 0.1f);
    }
}
