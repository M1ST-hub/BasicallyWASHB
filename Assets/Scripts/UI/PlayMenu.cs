using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Apex-style "select a mode" screen: the PLAY button opens a full-screen panel over the whole lobby
/// (tab bar included), and BACK / Esc / gamepad B closes it again and returns you to the menu.
/// While the panel is open, Q / E tab switching on the LobbyTabBar is paused.
/// </summary>
public class PlayMenu : MonoBehaviour
{
    [Tooltip("The panel to open over everything. Needs a Canvas Group.")]
    public CanvasGroup panel;
    [Tooltip("Opens the panel (the PLAY button on Home).")]
    public Button openButton;
    [Tooltip("Closes the panel and goes back to the menu.")]
    public Button backButton;
    [Tooltip("Optional: Q / E tab switching is paused while the panel is open.")]
    public LobbyTabBar tabBar;

    [Header("Animation")]
    public float fadeTime = 0.2f;
    [Tooltip("The panel grows from / shrinks to this size while fading.")]
    public float scaleFrom = 1.04f;

    [Header("Input")]
    [Tooltip("Esc (or gamepad B) closes the panel, like Back.")]
    public bool closeWithEscape = true;

    public bool IsOpen { get; private set; }

    Coroutine fadeRoutine;
    bool tabKeysWereOn;

    void Start()
    {
        if (panel == null)
        {
            Debug.LogWarning("PlayMenu: no panel assigned.", this);
            enabled = false;
            return;
        }

        if (openButton != null) openButton.onClick.AddListener(Open);
        if (backButton != null) backButton.onClick.AddListener(Close);
        HideInstantly();
    }

    void Update()
    {
        if (!IsOpen || !closeWithEscape) return;

        // Don't close while the player is typing in a field on the panel (e.g. Session Name)
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (selected != null)
        {
            TMP_InputField field = selected.GetComponent<TMP_InputField>();
            if (field != null && field.isFocused) return;
        }

        bool back;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        var pad = Gamepad.current;
        back = (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
#else
        back = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton1);
#endif
        if (back) Close();
    }

    // ---------------------------------------------------------------- public API (also usable from button events)

    public void Open()
    {
        if (IsOpen || panel == null) return;
        IsOpen = true;

        if (tabBar != null)
        {
            tabKeysWereOn = tabBar.allowKeyboardAndGamepad;
            tabBar.allowKeyboardAndGamepad = false;
        }

        panel.gameObject.SetActive(true);
        panel.transform.SetAsLastSibling(); // draw over everything, including the tab bar
        panel.interactable = true;
        panel.blocksRaycasts = true;
        StartFade(1f);
    }

    public void Close()
    {
        if (!IsOpen || panel == null) return;
        IsOpen = false;

        if (tabBar != null) tabBar.allowKeyboardAndGamepad = tabKeysWereOn;

        panel.interactable = false;
        panel.blocksRaycasts = false;
        StartFade(0f);
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    /// <summary>
    /// Hides the panel right away when a match starts, but keeps it switched on.
    /// The session widgets inside it (Create / Join) only fire their Joined Session event while
    /// they are switched on, and that event starts the pre-game timer, so they must stay on.
    /// </summary>
    public void HideForMatch()
    {
        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }
        if (IsOpen && tabBar != null) tabBar.allowKeyboardAndGamepad = tabKeysWereOn;
        IsOpen = false;
        if (panel == null) return;
        panel.alpha = 0f;
        panel.interactable = false;
        panel.blocksRaycasts = false;
        panel.transform.localScale = Vector3.one;
    }

    /// <summary>Closes the panel right away with no fade and switches it off.</summary>
    public void CloseInstantly()
    {
        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }
        if (IsOpen && tabBar != null) tabBar.allowKeyboardAndGamepad = tabKeysWereOn;
        if (panel != null) HideInstantly();
    }

    // ---------------------------------------------------------------- animation

    void StartFade(float target)
    {
        if (fadeRoutine != null) StopCoroutine(fadeRoutine);
        fadeRoutine = StartCoroutine(Fade(target));
    }

    IEnumerator Fade(float target)
    {
        Transform t = panel.transform;
        float startAlpha = panel.alpha;
        float startScale = t.localScale.x;
        float endScale = target > 0f ? 1f : scaleFrom;
        if (target > 0f && startAlpha <= 0f) startScale = scaleFrom;

        float k = 0f;
        while (k < 1f)
        {
            k += Time.unscaledDeltaTime / Mathf.Max(fadeTime, 0.0001f);
            float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(k), 3f); // ease out
            panel.alpha = Mathf.Lerp(startAlpha, target, e);
            t.localScale = Vector3.one * Mathf.Lerp(startScale, endScale, e);
            yield return null;
        }

        panel.alpha = target;
        t.localScale = Vector3.one;
        if (target <= 0f) panel.gameObject.SetActive(false); // hidden screens cost nothing
        fadeRoutine = null;
    }

    void HideInstantly()
    {
        IsOpen = false;
        panel.alpha = 0f;
        panel.interactable = false;
        panel.blocksRaycasts = false;
        panel.transform.localScale = Vector3.one;
        panel.gameObject.SetActive(false);
    }
}
