using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.Netcode;

public class PlayerHealth : NetworkBehaviour
{
    [Header("Health Settings")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float currentHealth = 100f;

    [Header("UI")]
    [SerializeField] private Image healthFillImage;

    private readonly NetworkVariable<float> _netHealth = new NetworkVariable<float>(
        100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public float MaxHealth => maxHealth;
    public float CurrentHealth => IsSpawned ? _netHealth.Value : currentHealth;

    public event Action<float, float> OnHealthChanged;
    public event Action OnDied;

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            _netHealth.Value = maxHealth;
        }

        _netHealth.OnValueChanged += HandleNetHealthChanged;
        SceneManager.sceneLoaded += HandleSceneLoaded;

        BindHealthBarIfOwner();

        currentHealth = _netHealth.Value;
        SetBodyVisible(currentHealth > 0f);
        UpdateUI();
    }

    public override void OnNetworkDespawn()
    {
        _netHealth.OnValueChanged -= HandleNetHealthChanged;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!IsOwner) return;
        healthFillImage = null;
        BindHealthBarIfOwner();
        UpdateUI();
    }

    private void BindHealthBarIfOwner()
    {
        if (IsOwner && healthFillImage == null)
        {
            var fillGo = GameObject.Find("HealthBar/Fill");
            if (fillGo != null) healthFillImage = fillGo.GetComponent<Image>();
        }
    }

    private void HandleNetHealthChanged(float oldVal, float newVal)
    {
        currentHealth = newVal;
        SetBodyVisible(newVal > 0f);
        UpdateUI();
        OnHealthChanged?.Invoke(newVal, maxHealth);

        if (newVal <= 0f && oldVal > 0f && IsOwner)
        {
            OnDied?.Invoke();
        }
        else if (newVal > 0f && oldVal <= 0f && IsOwner)
        {
            var fpc = GetComponent<FirstPersonController>();
            if (fpc != null) fpc.enabled = true;
            var thrower = GetComponent<BottleThrower>();
            if (thrower != null) thrower.enabled = true;
            var ds = GetComponentInChildren<DeathScreen>(true);
            if (ds != null) ds.ResetForRematch();
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void SetBodyVisible(bool visible)
    {
        foreach (var rend in GetComponentsInChildren<Renderer>(true))
        {
            rend.enabled = visible;
        }
        foreach (var col in GetComponentsInChildren<Collider>(true))
        {
            col.enabled = visible;
        }
        var cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = visible;
    }

    public void TakeDamage(float amount)
    {
        if (amount <= 0f) return;
        if (IsSpawned && !IsServer) return;

        float hp = IsSpawned ? _netHealth.Value : currentHealth;
        if (hp <= 0f) return;

        float next = Mathf.Clamp(hp - amount, 0f, maxHealth);
        if (IsSpawned)
        {
            _netHealth.Value = next;
        }
        else
        {
            currentHealth = next;
            UpdateUI();
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
            if (currentHealth <= 0f) OnDied?.Invoke();
        }
    }

    public void Heal(float amount)
    {
        if (amount <= 0f) return;
        if (IsSpawned && !IsServer) return;

        float hp = IsSpawned ? _netHealth.Value : currentHealth;
        if (hp <= 0f) return;

        float next = Mathf.Clamp(hp + amount, 0f, maxHealth);
        if (IsSpawned) _netHealth.Value = next;
        else
        {
            currentHealth = next;
            UpdateUI();
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }
    }

    public void ServerResetHealth()
    {
        if (IsServer)
        {
            _netHealth.Value = maxHealth;
            var thrower = GetComponent<BottleThrower>();
            if (thrower != null) thrower.Refill();
        }
    }

    [ServerRpc]
    public void RespawnServerRpc()
    {
        _netHealth.Value = maxHealth;
    }

    private void UpdateUI()
    {
        if (IsSpawned && !IsOwner) return;
        if (healthFillImage == null) BindHealthBarIfOwner();
        if (healthFillImage != null)
        {
            healthFillImage.fillAmount = maxHealth > 0f ? CurrentHealth / maxHealth : 0f;
        }
    }
}
