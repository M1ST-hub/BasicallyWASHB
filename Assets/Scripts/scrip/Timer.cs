using TMPro;
using Unity.Netcode;
using UnityEngine;

public class Timer : NetworkBehaviour
{
    [SerializeField] TextMeshProUGUI timerText;
    [SerializeField] float remainingTime;

    public GameManager gm;

    // Server-only flag: remembers that a game just ended so the post-game timer knows to restart.
    static public bool gameEnd;

    public bool preGameTimer;
    public bool postGameTimer;
    public bool gameInProgress;

    public NetworkVariable<float> Clock = new NetworkVariable<float>();

    // Stops the server from firing the end-of-timer logic more than once.
    private bool finished;

    void Update()
    {
        // Only the server counts down. Clients just display Clock as it syncs to them.
        // (This used to be an RPC sent by every player every frame, which made the
        // timer run faster for each extra player in the lobby.)
        if (!IsServer || !IsSpawned || finished)
            return;

        if (Clock.Value > 0)
        {
            Clock.Value = Mathf.Max(0, Clock.Value - Time.deltaTime);
            return;
        }

        finished = true;

        Debug.Log($"[Game] {name} reached 0 (pre-game: {preGameTimer}, in-game: {gameInProgress}, post-game: {postGameTimer}, GameStarted: {gm.GameStarted.Value})");

        if (preGameTimer && !gm.GameStarted.Value)
        {
            gm.GameStartRpc();
        }
        else if (!preGameTimer && !postGameTimer && gameInProgress)
        {
            gameInProgress = false;
            gameEnd = true;
            gm.GameEndRpc();
        }
        else if (postGameTimer && gameEnd)
        {
            gameEnd = false;
            gm.GameRestartRpc();
        }

        NetworkObject.Despawn(true);
    }

    public override void OnNetworkSpawn()
    {
        gm = GameManager.Instance;

        // Parent the timer under this player's own Canvas. Netcode can't sync parenting to a
        // Canvas (it has no NetworkObject), so every player does it locally. That's also why
        // Auto Object Parent Sync is turned off on the timer prefabs.
        if (gm != null && gm.canvas != null)
        {
            transform.SetParent(gm.canvas.transform, false);
            var rect = GetComponent<RectTransform>();
            rect.localRotation = Quaternion.identity;
            rect.anchoredPosition = new Vector2(0, -170);
        }

        Clock.OnValueChanged += OnStateChange;

        if (IsServer)
        {
            if (postGameTimer)
                Clock.Value = 5;
            else if (gameInProgress)
                Clock.Value = 180;
            else
                Clock.Value = 20;
        }

        // Show the starting time right away instead of waiting for the first change.
        UpdateText(Clock.Value);
    }

    public override void OnNetworkDespawn()
    {
        Clock.OnValueChanged -= OnStateChange;
    }

    public void OnStateChange(float previous, float current)
    {
        UpdateText(current);
    }

    private void UpdateText(float time)
    {
        int minutes = Mathf.FloorToInt(time / 60);
        int seconds = Mathf.FloorToInt(time % 60);
        timerText.text = string.Format("{0:00}:{1:00}", minutes, seconds);
    }
}
