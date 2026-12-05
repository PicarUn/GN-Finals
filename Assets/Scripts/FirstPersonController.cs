using UnityEngine;
using Unity.Netcode;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : NetworkBehaviour
{
    [Header("Movement")]
    [SerializeField] private float walkSpeed = 4.5f;
    [SerializeField] private float sprintSpeed = 7.0f;
    [SerializeField] private float jumpHeight = 1.2f;
    [SerializeField] private float gravity = -18.0f;

    [Header("Stamina")]
    [SerializeField] private float maxStamina = 5f;
    [SerializeField] private float staminaDrain = 1f;
    [SerializeField] private float staminaRegen = 0.8f;
    [SerializeField] private float regenDelay = 1f;
    [Range(0f, 1f)]
    [Tooltip("After running out, sprint unlocks again at this fraction")]
    [SerializeField] private float exhaustedRecovery = 0.3f;

    [Header("Mouse Look")]
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private float mouseSensitivity = 2.0f;
    [SerializeField] private float maxLookAngle = 85f;
    [SerializeField] private float grabShakeStrength = 0.08f;

    private CharacterController _controller;
    private float _verticalVelocity;
    private float _pitch;
    private float _stamina;
    private float _regenAt;
    private bool _exhausted;
    private bool _isGrabbed;
    private Vector3 _grabHoldPos;
    private Vector3 _grabLookTarget;
    private Vector3 _cameraHomeLocalPos;

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
        _stamina = maxStamina;
        if (cameraTransform == null)
        {
            var cam = GetComponentInChildren<Camera>();
            if (cam != null) cameraTransform = cam.transform;
        }
        if (cameraTransform != null) _cameraHomeLocalPos = cameraTransform.localPosition;
    }

    public override void OnNetworkSpawn()
    {
        var cam = GetComponentInChildren<Camera>(true);
        var listener = GetComponentInChildren<AudioListener>(true);
        if (cam != null) cam.gameObject.SetActive(IsOwner);
        if (listener != null) listener.enabled = IsOwner;
    }

    [ClientRpc]
    public void SetGrabbedClientRpc(bool grabbed, Vector3 holdPosition, Vector3 lookTarget, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;
        _isGrabbed = grabbed;
        _grabHoldPos = holdPosition;
        _grabLookTarget = lookTarget;

        if (grabbed)
        {
            if (_controller != null) _controller.enabled = false;
            var thrower = GetComponent<BottleThrower>();
            if (thrower != null) thrower.enabled = false;
            ApplyGrabPose();
        }
        else
        {
            if (cameraTransform != null) cameraTransform.localPosition = _cameraHomeLocalPos;
            var health = GetComponent<PlayerHealth>();
            bool alive = health == null || health.CurrentHealth > 0f;
            if (_controller != null) _controller.enabled = alive;
            var thrower = GetComponent<BottleThrower>();
            if (thrower != null) thrower.enabled = alive;
        }
    }

    private void ApplyGrabPose()
    {
        transform.position = _grabHoldPos;
        Vector3 flatDir = _grabLookTarget - transform.position;
        flatDir.y = 0f;
        if (flatDir.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(flatDir);
        }

        if (cameraTransform != null)
        {
            cameraTransform.localPosition = _cameraHomeLocalPos + Random.insideUnitSphere * grabShakeStrength;
            cameraTransform.LookAt(_grabLookTarget);
            Vector3 localEuler = cameraTransform.localEulerAngles;
            float pitch = localEuler.x > 180f ? localEuler.x - 360f : localEuler.x;
            _pitch = Mathf.Clamp(pitch, -maxLookAngle, maxLookAngle);
            cameraTransform.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }
    }

    [ClientRpc]
    public void TeleportClientRpc(Vector3 position, Quaternion rotation, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;
        if (_controller != null) _controller.enabled = false;
        transform.SetPositionAndRotation(position, rotation);
        if (_controller != null) _controller.enabled = true;
    }

    private void Start()
    {
        if (!IsOwner) return;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        if (!IsOwner) return;
        if (_isGrabbed)
        {
            ApplyGrabPose();
            return;
        }
        HandleCursorToggle();
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            HandleLook();
        }
        if (GameStartManager.Instance != null && !GameStartManager.Instance.GameStarted) return;
        HandleMovement();
    }

    private void HandleCursorToggle()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
#else
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
#endif
    }

    private void HandleLook()
    {
        if (cameraTransform == null) return;

        float mouseX = 0f;
        float mouseY = 0f;

#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            Vector2 delta = Mouse.current.delta.ReadValue();
            mouseX = delta.x * mouseSensitivity * 0.1f;
            mouseY = delta.y * mouseSensitivity * 0.1f;
        }
#else
        mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;
#endif

        transform.Rotate(Vector3.up * mouseX);

        _pitch -= mouseY;
        _pitch = Mathf.Clamp(_pitch, -maxLookAngle, maxLookAngle);
        cameraTransform.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
    }

    private void HandleMovement()
    {
        float moveX = 0f;
        float moveZ = 0f;
        bool sprinting = false;
        bool jumpPressed = false;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.aKey.isPressed) moveX -= 1f;
            if (Keyboard.current.dKey.isPressed) moveX += 1f;
            if (Keyboard.current.sKey.isPressed) moveZ -= 1f;
            if (Keyboard.current.wKey.isPressed) moveZ += 1f;
            sprinting = Keyboard.current.leftShiftKey.isPressed;
            jumpPressed = Keyboard.current.spaceKey.wasPressedThisFrame;
        }
#else
        moveX = Input.GetAxisRaw("Horizontal");
        moveZ = Input.GetAxisRaw("Vertical");
        sprinting = Input.GetKey(KeyCode.LeftShift);
        jumpPressed = Input.GetButtonDown("Jump");
#endif

        Vector3 move = (transform.right * moveX + transform.forward * moveZ).normalized;
        sprinting = UpdateStamina(sprinting && move.sqrMagnitude > 0f);
        float speed = sprinting ? sprintSpeed : walkSpeed;

        if (_controller.isGrounded && _verticalVelocity < 0f)
        {
            _verticalVelocity = -2f;
        }

        if (jumpPressed && _controller.isGrounded)
        {
            _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        _verticalVelocity += gravity * Time.deltaTime;

        Vector3 velocity = move * speed + Vector3.up * _verticalVelocity;
        _controller.Move(velocity * Time.deltaTime);
    }

    private bool UpdateStamina(bool wantsSprint)
    {
        bool sprinting = wantsSprint && !_exhausted && _stamina > 0f;
        if (sprinting)
        {
            _stamina = Mathf.Max(0f, _stamina - staminaDrain * Time.deltaTime);
            _regenAt = Time.time + regenDelay;
            if (_stamina <= 0f) _exhausted = true;
        }
        else if (Time.time >= _regenAt)
        {
            _stamina = Mathf.Min(maxStamina, _stamina + staminaRegen * Time.deltaTime);
            if (_stamina >= maxStamina * exhaustedRecovery) _exhausted = false;
        }
        return sprinting;
    }

    private void OnGUI()
    {
        if (!IsOwner) return;
        if (_stamina >= maxStamina) return;

        Color previous = GUI.color;
        float x = Screen.width * 0.5f - 100f;
        float y = Screen.height - 40f;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(x, y, 200f, 8f), Texture2D.whiteTexture);
        GUI.color = _exhausted ? new Color(0.9f, 0.35f, 0.2f) : Color.white;
        GUI.DrawTexture(new Rect(x, y, 200f * (_stamina / maxStamina), 8f), Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
