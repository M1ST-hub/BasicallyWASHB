using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Switches between the lobby menu and the in-game HUD.
/// - In the menu: the tab bar and its screens show, the HUD is hidden, and the cursor is free.
/// - In a match (this game started as host or client, e.g. after Create / Join session): the Play screen
///   closes, the tab bar and its screens hide, and the HUD shows.
/// - Leaving the match (shutdown / disconnect) brings the menu back on the tab you were on.
/// </summary>
public class MatchUiSwitcher : MonoBehaviour
{
    [Tooltip("Your in-game HUD. Invisible in the menu, shown in a match. It stays active so the player can find the HealthBar.")]
    public GameObject hud;
    [Tooltip("The lobby tab bar. It and all its screens are hidden in a match.")]
    public LobbyTabBar tabBar;
    [Tooltip("Optional: the Play screen, closed when a match starts.")]
    public PlayMenu playMenu;
    [Tooltip("Optional: anything else that should only show in the menu.")]
    public GameObject[] alsoMenuOnly;

    NetworkManager subscribed;
    bool? inMatch;
    CanvasGroup hudGroup;

    void Start()
    {
        TrySubscribe();
        Apply(IsInMatch(), true);
    }

    void Update()
    {
        // In case the NetworkManager appears after this object starts
        if (subscribed == null && TrySubscribe())
            Apply(IsInMatch());
    }

    void OnDestroy()
    {
        if (subscribed != null)
        {
            subscribed.OnClientStarted -= HandleClientStarted;
            subscribed.OnClientStopped -= HandleClientStopped;
        }
    }

    bool TrySubscribe()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null) return false;
        subscribed = nm;
        nm.OnClientStarted += HandleClientStarted;   // also fires for the host
        nm.OnClientStopped += HandleClientStopped;
        return true;
    }

    static bool IsInMatch()
    {
        NetworkManager nm = NetworkManager.Singleton;
        return nm != null && nm.IsClient; // true for the host too
    }

    void HandleClientStarted() => Apply(true);
    void HandleClientStopped(bool wasHost) => Apply(false);

    /// <summary>Show the HUD (true) or the menu (false).</summary>
    public void Apply(bool match) => Apply(match, false);

    void Apply(bool match, bool firstTime)
    {
        if (inMatch == match) return;
        inMatch = match;

        // The HUD stays switched on and is only made invisible in the menu, so your player can always
        // find the HealthBar inside it when it spawns (the host's player spawns before OnClientStarted fires).
        ShowHud(match);
        if (alsoMenuOnly != null)
            foreach (GameObject go in alsoMenuOnly)
                if (go != null) go.SetActive(!match);

        if (match)
        {
            // Hide the Play screen without switching it off: its Create / Join widgets must stay on
            // until the session finishes joining, or their Joined Session event (which starts the
            // pre-game timer) never fires.
            if (playMenu != null) playMenu.HideForMatch();
            if (tabBar != null)
            {
                if (tabBar.tabs != null)
                    foreach (LobbyTabBar.Tab t in tabBar.tabs)
                        if (t.panel != null) t.panel.gameObject.SetActive(false);
                tabBar.gameObject.SetActive(false);
            }
        }
        else
        {
            // On the very first frame the tab bar is already showing the menu, so leave it alone.
            if (!firstTime && playMenu != null) playMenu.CloseInstantly(); // back to its normal closed state
            if (!firstTime && tabBar != null)
            {
                tabBar.gameObject.SetActive(true);
                tabBar.Select(Mathf.Max(tabBar.CurrentIndex, 0), true);
            }
            Cursor.lockState = CursorLockMode.None; // the player camera locks it during a match
            Cursor.visible = true;
        }
    }

    void ShowHud(bool show)
    {
        if (hud == null) return;
        if (!hud.activeSelf) hud.SetActive(true);
        if (hudGroup == null)
        {
            hudGroup = hud.GetComponent<CanvasGroup>();
            if (hudGroup == null) hudGroup = hud.AddComponent<CanvasGroup>();
        }
        hudGroup.alpha = show ? 1f : 0f;
        hudGroup.interactable = show;
        hudGroup.blocksRaycasts = show; // hidden HUD doesn't block clicks on the menu
    }
}
