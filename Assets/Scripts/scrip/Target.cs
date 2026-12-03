using System.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using static GameManager;

public class Target : NetworkBehaviour
{
    public int health; // Read-only mirror of Health so you can watch it in the Inspector
    public HealthBar healthBar; // The HUD bar. Only your own player drives it.
    public int maxHealth = 100; // Maximum health
    public GameManager gm;
    public GameMode currentGameMode; // Read-only mirror of GameModeNet so you can watch it in the Inspector
    public TeamColor currentTeamColor; // Read-only mirror of TeamColorNet so you can watch it in the Inspector

    // Set by the host when the match starts and synced to every player.
    // (These used to be plain fields, so only the host ever saw the real values.)
    public NetworkVariable<GameMode> GameModeNet = new NetworkVariable<GameMode>(GameMode.TeamDeathmatch);
    public NetworkVariable<TeamColor> TeamColorNet = new NetworkVariable<TeamColor>(TeamColor.Red);

    // The host is the only one that changes this; it syncs to every player automatically.
    // (Before, every machine kept its own separate copy of each player's health.)
    public NetworkVariable<int> Health = new NetworkVariable<int>(100);

    public void Start()
    {
        // GameManager reference (assumes GameManager exists in the scene)
        gm = GameManager.Instance;
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
            Health.Value = maxHealth;

        Health.OnValueChanged += OnHealthChanged;
        GameModeNet.OnValueChanged += OnGameModeChanged;
        TeamColorNet.OnValueChanged += OnTeamColorChanged;

        // Only your own player should drive the HUD health bar. Before, every player
        // on your screen grabbed the same bar, so it showed whoever got hit last.
        if (IsOwner)
        {
            if (healthBar == null)
                healthBar = FindFirstObjectByType<HealthBar>();

            if (healthBar == null)
                Debug.LogError("HealthBar is not assigned or found!");
            else
                healthBar.SetMaxHealth(maxHealth);
        }

        OnHealthChanged(Health.Value, Health.Value);
        OnGameModeChanged(GameModeNet.Value, GameModeNet.Value);
        OnTeamColorChanged(TeamColorNet.Value, TeamColorNet.Value);

        StartCoroutine(MoveToLobbyNextFrame());
    }

    // Puts this player on one of the lobby points (GameManager.endPoints) when they join,
    // instead of the fixed position saved in the player prefab.
    private IEnumerator MoveToLobbyNextFrame()
    {
        yield return null; // wait one frame so the NetworkTransform is ready

        NetworkTransform nt = GetComponent<NetworkTransform>();
        bool controlsMovement = nt != null ? nt.CanCommitToTransform : IsServer;
        if (!controlsMovement) yield break;

        if (GameManager.Instance == null)
        {
            Debug.LogWarning("[Spawn] No GameManager in the scene, so the player stays at the prefab position.");
            yield break;
        }

        GameObject[] points = GameManager.Instance.endPoints;
        if (points == null || points.Length == 0)
        {
            Debug.LogWarning("[Spawn] GameManager has no End Points, so the player stays at the prefab position.");
            yield break;
        }

        // Host -> first point, next player -> second, and so on (loops after the last point)
        GameObject point = points[(int)(OwnerClientId % (ulong)points.Length)];
        Vector3 position = point.transform.position + Vector3.up * 1f;
        ApplyTeleport(position, Quaternion.identity);
        Debug.Log($"[Spawn] Player {OwnerClientId} placed at lobby point {point.name} {position}");
    }

    public override void OnNetworkDespawn()
    {
        Health.OnValueChanged -= OnHealthChanged;
        GameModeNet.OnValueChanged -= OnGameModeChanged;
        TeamColorNet.OnValueChanged -= OnTeamColorChanged;
    }

    private void OnGameModeChanged(GameMode previous, GameMode current)
    {
        currentGameMode = current;
    }

    private void OnTeamColorChanged(TeamColor previous, TeamColor current)
    {
        currentTeamColor = current;
    }

    private void OnHealthChanged(int previous, int current)
    {
        health = current;

        if (IsOwner && healthBar != null)
            healthBar.SetHealth(current);
    }

    // Anyone can call this (e.g. the shooter's Bullet). It runs only on the host,
    // which applies the damage and syncs the new health to everyone.
    [Rpc(SendTo.Server)]
    public void TakeDamageRpc(int amount)
    {
        if (gm == null || !gm.GameStarted.Value)
        {
            Debug.Log($"[Damage] Ignored {amount} damage to {name}: the match hasn't started yet.");
            return; // Ignore damage if the game hasn't started
        }

        int newHealth = Mathf.Clamp(Health.Value - amount, 0, maxHealth); // Clamp health between 0 and max
        Debug.Log($"[Damage] {name} took {amount} damage: {Health.Value} -> {newHealth}");
        Health.Value = newHealth;

        if (newHealth <= 0)
        {
            Die();
        }
    }

    // Moves this player to a new position on every machine.
    // The server picks the spot and calls this; only the side that controls this
    // player's NetworkTransform actually applies it, and the result syncs to everyone else.
    [Rpc(SendTo.Everyone)]
    public void TeleportRpc(Vector3 position, Quaternion rotation)
    {
        NetworkTransform nt = GetComponent<NetworkTransform>();
        if (nt != null && !nt.CanCommitToTransform)
            return;

        ApplyTeleport(position, rotation);
    }

    // Moves this player right now. Only call it on the side that controls the player's movement.
    private void ApplyTeleport(Vector3 position, Quaternion rotation)
    {
        NetworkTransform nt = GetComponent<NetworkTransform>();
        Rigidbody rb = GetComponentInChildren<Rigidbody>();
        if (rb != null)
        {
            // Stop momentum
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (nt != null)
            nt.Teleport(position, rotation, transform.localScale);
        else
            transform.SetPositionAndRotation(position, rotation);

        if (rb != null)
        {
            rb.position = position;
            rb.rotation = rotation;
        }
    }

    public void Respawn(GameObject player)
    {
        // Only the server picks the respawn point, so everyone agrees on where it is.
        if (!IsServer) return;

        // Respawn at one of this player's team spawns in the map.
        // (endPoints is the lobby, used when the match ends, so it sent dead players back there.)
        Target target = player.GetComponent<Target>();
        GameObject[] spawns = GameManager.Instance.GetSpawnsFor(target.TeamColorNet.Value);

        // Safe spawn with a slight upward offset to ensure grounded check will work
        Vector3 respawnPosition = spawns[Random.Range(0, spawns.Length)].transform.position + Vector3.up * 1f;
        target.TeleportRpc(respawnPosition, Quaternion.identity);

        Debug.Log($"[Damage] Respawned {player.name} at {target.TeamColorNet.Value} spawn {respawnPosition}");
    }



    public void Die()
    {
        if (!IsServer) return;

        Debug.Log($"[Damage] {name} died.");
        Health.Value = maxHealth; // Back to full health for the next life
        Respawn(this.gameObject);
    }
}
