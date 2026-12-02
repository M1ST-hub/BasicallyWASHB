using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class GameManager : NetworkBehaviour
{
    public List<GameObject> players;
    public GameObject[] redSpawns;
    public GameObject[] blueSpawns;
    public GameObject[] yellowSpawns;
    public GameObject[] greenSpawns;
    public GameObject[] endPoints;



    [Header("Timers")]
    public GameObject gameTimer;
    public GameObject preGameTimer;
    public GameObject postGameTimer;
    public GameObject canvas;
    

    // Synced to every player, so clients know the match has started too
    // (e.g. Target uses it to decide whether damage counts). Only the server writes it.
    public NetworkVariable<bool> GameStarted = new NetworkVariable<bool>(false);

    private GameObject timmy;
    private GameObject playTime;
    private GameObject endTimer;

    public enum GameMode
    {
        TeamDeathmatch,
        CaptureTheFlag,
        KingOfTheHill,
        Dual
    }

    public enum TeamColor
    {
        Red,
        Blue,
        Green,
        Yellow
    }


    //public PlayerMovement pc;
    public static GameManager Instance { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
        }
        else
        {
            Instance = this;
        }
    }

    void Start()
    {
        Timer.gameEnd = false;
        //NetworkManager.Singleton.OnClientConnectedCallback += PlayerJoined;
    }

    void Update()
    {

    }


    [Rpc(SendTo.Everyone)]
    public void GameStartRpc()
    {


        if (!IsServer) return; // Only the server decides where everyone spawns

        // Mark the match as started first, so a problem moving one player can't stop the match from starting.
        if (IsOwner)
        {
            GameStarted.Value = true;
        }
        
        Debug.Log("[Game] Match started (GameStarted = true).");

        GetPlayers();

        int colorIndex = 0; // Start with the first color
        foreach (GameObject player in players)
        {
            try
            {
                Target target = player.GetComponent<Target>();
                TeamColor team = (TeamColor)colorIndex;

                target.GameModeNet.Value = GameMode.Dual; // Set the game mode for the player (synced to everyone)
                target.TeamColorNet.Value = team; // Set the team color for the player (synced to everyone)

                // Pick a spawn point for this player's team. Use the team *before* moving to the
                // next color, so a Red player actually spawns at a Red spawn.
                GameObject[] spawns = GetSpawnsFor(team);
                Vector3 spawnPosition = spawns[Random.Range(0, spawns.Length)].transform.position + Vector3.up * 1f; // Slight upward offset so the grounded check works

                colorIndex = (colorIndex + 1) % System.Enum.GetValues(typeof(TeamColor)).Length; // Move to the next color

                // Ask whichever side controls this player's movement to teleport it.
                // (Setting transform.position here only ever moved the host's own player.)
                target.TeleportRpc(spawnPosition, Quaternion.identity);

                Debug.Log($"[Game] Spawning {player.name} at {spawnPosition}, Team: {team}");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Game] Couldn't move {player.name} to a spawn point: {e}");
            }
        }

        //Destroy(timmy);

        SpawnGameTimerRpc();

        Debug.Log("GameStart");
    }

    public GameObject[] GetSpawnsFor(TeamColor team)
    {
        switch (team)
        {
            case TeamColor.Red: return redSpawns;
            case TeamColor.Blue: return blueSpawns;
            case TeamColor.Green: return greenSpawns;
            default: return yellowSpawns;
        }
    }


    [Rpc(SendTo.Everyone)]
    public void GameEndRpc()
    {
        if (!IsServer) return; // Only the server controls position changes

        GetPlayers();

        foreach (GameObject player in players)
        {
            // Safe spawn with a slight upward offset to ensure grounded check will work
            Vector3 endPosition = endPoints[Random.Range(0, endPoints.Length)].transform.position + Vector3.up * 1f;
            player.GetComponent<Target>().TeleportRpc(endPosition, Quaternion.identity);

            Debug.Log($"Spawning {player.name} at {endPosition}");
        }

        //Destroy(playTime);
        SpawnPostGameTimerRpc();

        Debug.Log("GameEnd");
    }

    [Rpc(SendTo.Everyone)]
    public void GameRestartRpc()
    {
        if (!IsServer) return; // Only the server controls position changes

        GetPlayers();

        foreach (GameObject player in players)
        {
            // Safe spawn with a slight upward offset to ensure grounded check will work
            Vector3 restartPosition = endPoints[Random.Range(0, endPoints.Length)].transform.position + Vector3.up * 1f;
            player.GetComponent<Target>().TeleportRpc(restartPosition, Quaternion.identity);

            Debug.Log($"Spawning {player.name} at {restartPosition}");
        }

        GameStarted.Value = false;
        Debug.Log("[Game] Back to pre-game (GameStarted = false).");

        //Destroy(endTimer);
        SpawnTimerRpc();

        Debug.Log("Game Restarted");
    }





    private void GetPlayers()
    {
        players.Clear();
        foreach (NetworkClient client in NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue; // Player still loading in
            players.Add(client.PlayerObject.gameObject);
            Debug.Log("Added player: " + client.PlayerObject.gameObject.name);
        }
    }

    private void PlayerJoined(ulong clientId)
    {
        foreach (NetworkClient client in NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.ClientId == clientId)
            {
                players.Add(client.PlayerObject.gameObject);
            }
        }

        // NetworkManager.ConnectedClientsIds;
    }

    // The timers attach themselves to each player's Canvas in Timer.OnNetworkSpawn,
    // so the server only needs to create and spawn them here.

    [Rpc(SendTo.Everyone)]
    public void SpawnTimerRpc()
    {
        if (IsServer)
        {
            timmy = Instantiate(preGameTimer);
            timmy.GetComponent<NetworkObject>().Spawn();
        }
    }

    [Rpc(SendTo.Everyone)]
    public void SpawnGameTimerRpc()
    {
        if (IsServer)
        {
            playTime = Instantiate(gameTimer);
            playTime.GetComponent<NetworkObject>().Spawn();
        }
    }

    [Rpc(SendTo.Everyone)]
    public void SpawnPostGameTimerRpc()
    {
        if (IsServer)
        {
            endTimer = Instantiate(postGameTimer);
            endTimer.GetComponent<NetworkObject>().Spawn();
        }
    }



}
