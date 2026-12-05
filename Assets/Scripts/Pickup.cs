using UnityEngine;

public class Pickup : MonoBehaviour
{
    public enum Kind { Health, Ammo }

    private int _id;
    private PickupSpawner _spawner;
    private Kind _kind;
    private float _radius;
    private float _healAmount;
    private Vector3 _home;

    public int Id => _id;
    public Kind Type => _kind;

    public void Setup(int id, PickupSpawner spawner, Kind kind, float radius, float healAmount)
    {
        _id = id;
        _spawner = spawner;
        _kind = kind;
        _radius = radius;
        _healAmount = healAmount;
        _home = transform.position;
    }

    private void Update()
    {
        // Bob and spin so it is easy to notice
        transform.position = _home + Vector3.up * (Mathf.Sin(Time.time * 2f) * 0.1f);
        transform.Rotate(0f, 60f * Time.deltaTime, 0f, Space.World);

        // Only the server validates pickup collection
        if (_spawner != null && _spawner.IsSpawned && !_spawner.IsServer) return;

        foreach (var player in FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None))
        {
            var body = player.GetComponent<CharacterController>();
            Vector3 offset = (body != null ? body.bounds.center : player.transform.position) - _home;
            offset.y = 0f;
            if (offset.magnitude > _radius || !TryCollect(player)) continue;

            if (_spawner != null)
            {
                _spawner.NotifyCollected(_id, _kind, player.OwnerClientId);
            }
            else
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
            }
            return;
        }
    }

    // Pickups are left in place when the player does not need them
    private bool TryCollect(PlayerHealth player)
    {
        if (player.CurrentHealth <= 0f) return false;

        if (_kind == Kind.Health)
        {
            if (player.CurrentHealth >= player.MaxHealth) return false;
            player.Heal(_healAmount);
            return true;
        }

        var thrower = player.GetComponent<BottleThrower>();
        if (thrower == null || thrower.IsFull) return false;
        thrower.Refill();
        return true;
    }
}
