using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;

public class BottleThrower : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject bottlePrefab;
    [SerializeField] private Transform throwPoint;
    [SerializeField] private Camera playerCamera;

    [Header("Break Sound")]
    [SerializeField] private AudioClip breakSound;
    [Range(0f, 1f)]
    [SerializeField] private float breakVolume = 1f;
    [SerializeField] private float fullVolumeDistance = 5f;

    [Header("Ammo")]
    [SerializeField] private int maxBottles = 3;

    [Header("Throw Power")]
    [SerializeField] private float minThrowSpeed = 6f;
    [SerializeField] private float maxThrowSpeed = 22f;
    [SerializeField] private float maxChargeTime = 1.5f;
    [SerializeField] private float throwCooldown = 1f;

    [Header("Aim & Flight")]
    [SerializeField] private float maxAimDistance = 50f;
    [SerializeField] private float spinSpeed = 8f;
    [SerializeField] private float bottleLifetime = 10f;

    private bool _charging;
    private readonly NetworkVariable<int> _netBottles = new NetworkVariable<int>(
        3, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private int _bottles;
    private bool _wasLocked;
    private float _charge;
    private float _nextThrowTime;

    public bool IsFull => (IsSpawned ? _netBottles.Value : _bottles) >= maxBottles;

    public void Refill()
    {
        if (IsSpawned)
        {
            if (IsServer) _netBottles.Value = maxBottles;
        }
        else
        {
            _bottles = maxBottles;
        }
    }

    private void Awake()
    {
        _bottles = maxBottles;
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer) _netBottles.Value = maxBottles;
    }

    private void Update()
    {
        if (!IsOwner) return;
        if (GameStartManager.Instance != null && !GameStartManager.Instance.GameStarted) return;
        var mouse = Mouse.current;
        if (mouse == null) return;
        bool locked = Cursor.lockState == CursorLockMode.Locked;

        int currentBottles = IsSpawned ? _netBottles.Value : _bottles;
        // _wasLocked stops the click that re-locks the cursor from throwing
        if (mouse.leftButton.wasPressedThisFrame && locked && _wasLocked && Time.time >= _nextThrowTime && currentBottles > 0)
        {
            _charging = true;
            _charge = 0f;
        }
        if (!locked) _charging = false;

        if (_charging)
        {
            _charge = Mathf.Clamp01(_charge + Time.deltaTime / Mathf.Max(0.01f, maxChargeTime));
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                _charging = false;
                Throw(Mathf.Lerp(minThrowSpeed, maxThrowSpeed, _charge));
            }
        }
    }

    private void LateUpdate()
    {
        if (!IsOwner) return;
        _wasLocked = Cursor.lockState == CursorLockMode.Locked;
    }

    private void Throw(float speed)
    {
        if (bottlePrefab == null || throwPoint == null || playerCamera == null) return;
        _nextThrowTime = Time.time + throwCooldown;
        _bottles--;

        // Find what is under the centre of the screen, ignoring the player
        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        Vector3 aim = ray.GetPoint(maxAimDistance);
        float closest = maxAimDistance;
        foreach (var hit in Physics.RaycastAll(ray, maxAimDistance, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(transform) || hit.distance >= closest) continue;
            closest = hit.distance;
            aim = hit.point;
        }

        Vector3 velocity = (aim - throwPoint.position).normalized * speed;
        Vector3 angularVelocity = playerCamera.transform.right * spinSpeed;
        ThrowServerRpc(throwPoint.position, velocity, angularVelocity);
    }

    [ServerRpc]
    private void ThrowServerRpc(Vector3 origin, Vector3 velocity, Vector3 angularVelocity)
    {
        if (_netBottles.Value <= 0) return;
        _netBottles.Value--;
        ThrowClientRpc(origin, velocity, angularVelocity);
    }

    [ClientRpc]
    private void ThrowClientRpc(Vector3 origin, Vector3 velocity, Vector3 angularVelocity)
    {
        if (bottlePrefab == null) return;
        GameObject bottle = Instantiate(bottlePrefab, origin, bottlePrefab.transform.rotation);
        var body = bottle.GetComponent<Rigidbody>();
        var col = bottle.GetComponent<Collider>();

        foreach (var mine in GetComponentsInChildren<Collider>())
            Physics.IgnoreCollision(col, mine);
        foreach (var entity in FindObjectsByType<EntityAI>(FindObjectsSortMode.None))
            foreach (var other in entity.GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(col, other);

        body.linearVelocity = velocity;
        body.angularVelocity = angularVelocity;
        bottle.AddComponent<BottleNoise>().Setup(breakSound, breakVolume, fullVolumeDistance);
        Destroy(bottle, bottleLifetime);
    }

    private void OnGUI()
    {
        if (!IsOwner) return;
        int currentBottles = IsSpawned ? _netBottles.Value : _bottles;
        var style = new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.LowerRight };
        GUI.Label(new Rect(Screen.width - 220f, Screen.height - 60f, 200f, 40f), "Bottles " + currentBottles + "/" + maxBottles, style);

        float x = Screen.width * 0.5f;
        float y = Screen.height * 0.5f;
        GUI.DrawTexture(new Rect(x - 2f, y - 2f, 4f, 4f), Texture2D.whiteTexture);
        if (_charging)
            GUI.DrawTexture(new Rect(x - 50f, y + 20f, 100f * _charge, 6f), Texture2D.whiteTexture);
    }
}
