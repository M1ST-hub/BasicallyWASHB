using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Apex-style lobby tab bar: HOME / STORE / SKINS / etc.
/// - Click a tab, or press Q / E (or gamepad LB / RB) to cycle
/// - A highlight bar slides under the selected tab
/// - Panels crossfade and slide slightly in the direction you moved
/// </summary>
public class LobbyTabBar : MonoBehaviour
{
    [Serializable]
    public class Tab
    {
        public string name = "HOME";
        public Button button;        // the clickable tab
        public TMP_Text label;       // text inside the tab (gets recolored)
        public CanvasGroup panel;    // the screen this tab opens
    }

    [Header("Tabs (left to right)")]
    public Tab[] tabs;
    public int startTab = 0;

    [Header("Underline / highlight bar")]
    [Tooltip("An Image that sits under the tabs. Must NOT be inside the layout group.")]
    public RectTransform underline;
    [Tooltip("Shrinks the underline on each side, in pixels.")]
    public float underlinePadding = 0f;

    [Header("Colors")]
    public Color activeColor = Color.white;
    public Color inactiveColor = new Color(1f, 1f, 1f, 0.45f);

    [Header("Animation")]
    public float underlineSlideTime = 0.18f;
    public float panelFadeTime = 0.22f;
    public float panelSlideDistance = 40f;

    [Header("Input")]
    public bool allowKeyboardAndGamepad = true;

    /// <summary>Fires whenever the selected tab changes (index).</summary>
    public event Action<int> TabChanged;
    public int CurrentIndex => current;

    int current = -1;
    Coroutine underlineRoutine;
    Coroutine panelRoutine;
    bool underlineAnimating;
    Vector2[] panelHome;
    readonly Vector3[] corners = new Vector3[4];

    void Start()
    {
        if (tabs == null || tabs.Length == 0)
        {
            Debug.LogWarning("LobbyTabBar: no tabs assigned.", this);
            enabled = false;
            return;
        }

        // Underline must be centered horizontally so we can drive x + width directly.
        if (underline != null)
        {
            underline.anchorMin = new Vector2(0.5f, underline.anchorMin.y);
            underline.anchorMax = new Vector2(0.5f, underline.anchorMax.y);
            underline.pivot = new Vector2(0.5f, underline.pivot.y);
        }

        panelHome = new Vector2[tabs.Length];
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            if (tabs[i].button != null)
                tabs[i].button.onClick.AddListener(() => Select(index));

            if (tabs[i].panel != null)
            {
                panelHome[i] = ((RectTransform)tabs[i].panel.transform).anchoredPosition;
                HidePanel(i);
            }
        }

        // Make sure the layout group has sized the buttons before we measure them.
        Canvas.ForceUpdateCanvases();
        Select(Mathf.Clamp(startTab, 0, tabs.Length - 1), true);
    }

    void Update()
    {
        if (!allowKeyboardAndGamepad) return;

        int step = 0;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        var pad = Gamepad.current;
        if ((kb != null && kb.qKey.wasPressedThisFrame) || (pad != null && pad.leftShoulder.wasPressedThisFrame)) step = -1;
        if ((kb != null && kb.eKey.wasPressedThisFrame) || (pad != null && pad.rightShoulder.wasPressedThisFrame)) step = 1;
#else
        if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.JoystickButton4)) step = -1;
        if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.JoystickButton5)) step = 1;
#endif
        if (step != 0)
            Select((current + step + tabs.Length) % tabs.Length);
    }

    void LateUpdate()
    {
        // Keeps the underline lined up if the window/resolution changes.
        if (!underlineAnimating && current >= 0 && underline != null)
            SnapUnderline();
    }

    // ---------------------------------------------------------------- public API

    public void Select(int index) => Select(index, false);

    public void Select(string tabName)
    {
        for (int i = 0; i < tabs.Length; i++)
            if (string.Equals(tabs[i].name, tabName, StringComparison.OrdinalIgnoreCase))
            {
                Select(i);
                return;
            }
        Debug.LogWarning($"LobbyTabBar: no tab named '{tabName}'.", this);
    }

    public void Select(int index, bool instant)
    {
        if (index < 0 || index >= tabs.Length) return;
        if (index == current && !instant) return;

        int previous = current;
        current = index;

        // Label colors
        for (int i = 0; i < tabs.Length; i++)
            if (tabs[i].label != null)
                tabs[i].label.color = i == index ? activeColor : inactiveColor;

        // Underline
        if (underline != null)
        {
            if (underlineRoutine != null) StopCoroutine(underlineRoutine);
            underlineAnimating = false;
            if (instant) SnapUnderline();
            else underlineRoutine = StartCoroutine(AnimateUnderline());
        }

        // Panels
        if (panelRoutine != null) StopCoroutine(panelRoutine);
        if (instant || previous < 0)
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                if (tabs[i].panel == null) continue;
                if (i == index) ShowPanel(i);
                else HidePanel(i);
            }
        }
        else
        {
            int direction = index > previous ? 1 : -1;
            panelRoutine = StartCoroutine(SwitchPanels(previous, index, direction));
        }

        TabChanged?.Invoke(index);
    }

    // ---------------------------------------------------------------- underline

    void GetUnderlineTarget(int index, out float centerX, out float width)
    {
        var rect = (RectTransform)tabs[index].button.transform;
        rect.GetWorldCorners(corners);
        Transform space = underline.parent;
        Vector3 left = space.InverseTransformPoint(corners[0]);
        Vector3 right = space.InverseTransformPoint(corners[2]);
        centerX = (left.x + right.x) * 0.5f;
        width = Mathf.Max(0f, Mathf.Abs(right.x - left.x) - underlinePadding * 2f);
    }

    void SnapUnderline()
    {
        if (tabs[current].button == null) return;
        GetUnderlineTarget(current, out float x, out float w);
        SetUnderline(x, w);
    }

    void SetUnderline(float x, float width)
    {
        Vector3 p = underline.localPosition;
        underline.localPosition = new Vector3(x, p.y, p.z);
        underline.sizeDelta = new Vector2(width, underline.sizeDelta.y);
    }

    IEnumerator AnimateUnderline()
    {
        if (tabs[current].button == null) yield break;
        underlineAnimating = true;

        float startX = underline.localPosition.x;
        float startW = underline.sizeDelta.x;
        float t = 0f;

        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / Mathf.Max(underlineSlideTime, 0.0001f);
            float e = EaseOutCubic(Mathf.Clamp01(t));
            GetUnderlineTarget(current, out float x, out float w); // re-measure in case layout moved
            SetUnderline(Mathf.Lerp(startX, x, e), Mathf.Lerp(startW, w, e));
            yield return null;
        }

        underlineAnimating = false;
        underlineRoutine = null;
    }

    // ---------------------------------------------------------------- panels

    IEnumerator SwitchPanels(int from, int to, int direction)
    {
        // If the player spammed tabs, clear out anything that was mid-transition.
        for (int i = 0; i < tabs.Length; i++)
            if (i != from && i != to && tabs[i].panel != null)
                HidePanel(i);

        CanvasGroup outPanel = tabs[from].panel;
        CanvasGroup inPanel = tabs[to].panel;
        RectTransform outRect = outPanel ? (RectTransform)outPanel.transform : null;
        RectTransform inRect = inPanel ? (RectTransform)inPanel.transform : null;

        float outStart = outPanel ? outPanel.alpha : 0f;
        float inStart = 0f;

        if (outPanel)
        {
            outPanel.interactable = false;
            outPanel.blocksRaycasts = false;
        }
        if (inPanel)
        {
            inPanel.gameObject.SetActive(true);
            inStart = inPanel.alpha;
            inPanel.interactable = true;
            inPanel.blocksRaycasts = true;
            inRect.SetAsLastSibling(); // draw the incoming panel on top of the other panels...
            if (inRect.parent == transform.parent)
                transform.SetAsLastSibling(); // ...but keep the tab bar above it, so it stays visible and clickable
        }

        Vector2 offset = new Vector2(panelSlideDistance * direction, 0f);
        float t = 0f;

        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / Mathf.Max(panelFadeTime, 0.0001f);
            float e = EaseOutCubic(Mathf.Clamp01(t));

            if (outPanel)
            {
                outPanel.alpha = Mathf.Lerp(outStart, 0f, e);
                outRect.anchoredPosition = panelHome[from] - offset * e;
            }
            if (inPanel)
            {
                inPanel.alpha = Mathf.Lerp(inStart, 1f, e);
                inRect.anchoredPosition = panelHome[to] + offset * (1f - e);
            }
            yield return null;
        }

        if (outPanel) HidePanel(from);
        if (inPanel) ShowPanel(to);
        panelRoutine = null;
    }

    void ShowPanel(int i)
    {
        var p = tabs[i].panel;
        if (p == null) return;
        p.gameObject.SetActive(true);
        p.alpha = 1f;
        p.interactable = true;
        p.blocksRaycasts = true;
        ((RectTransform)p.transform).anchoredPosition = panelHome[i];
    }

    void HidePanel(int i)
    {
        var p = tabs[i].panel;
        if (p == null) return;
        p.alpha = 0f;
        p.interactable = false;
        p.blocksRaycasts = false;
        ((RectTransform)p.transform).anchoredPosition = panelHome[i];
        p.gameObject.SetActive(false); // hidden screens cost nothing
    }

    static float EaseOutCubic(float x) => 1f - Mathf.Pow(1f - x, 3f);
}
