using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Builds the Apex-style lobby tab UI in the open scene and wires up LobbyTabBar.
// Run it from the menu: Tools > BasicallyWASHB > Build Lobby Tab UI
//
// What it does, following the setup steps:
//   1. Uses the scene's Canvas (or makes one) and sets its Canvas Scaler to Scale With Screen Size, 1920x1080.
//   2. Uses the Canvas's existing children as the screens, one tab each, in Hierarchy order (tab text = object
//      name in capitals), and adds a Canvas Group to any that lack one. Empty screens get a placeholder title.
//      Skips children named UI / HUD / Play and any panel a PlayMenu opens.
//      If the Canvas has no children yet, it makes HomePanel / StorePanel / SkinsPanel with placeholder content.
//   3. TopBar: anchored across the top, 80 px tall, placed after the panels so it draws on top.
//   4. Tabs: Horizontal Layout Group (spacing 40, Middle Center, control child width, no force expand).
//   5. One TextMeshPro button per screen, sized to its text with 16 px padding, Transition = None.
//   6. Underline: a 4 px Image under TopBar (not under Tabs).
//   7. LobbyTabBar on TopBar with the tabs, labels, panels and underline filled in.
public static class LobbyUIBuilder
{
    static readonly string[] TabNames = { "HOME", "STORE", "SKINS" };
    static readonly string[] PanelNames = { "HomePanel", "StorePanel", "SkinsPanel" };
    static readonly Color[] PanelColors =
    {
        new Color(0.07f, 0.09f, 0.13f),
        new Color(0.10f, 0.07f, 0.13f),
        new Color(0.06f, 0.11f, 0.11f),
    };
    static readonly Color Accent = new Color(0.93f, 0.26f, 0.21f);
    static readonly Color CardColor = new Color(1f, 1f, 1f, 0.08f);
    static readonly Color Inactive = new Color(1f, 1f, 1f, 0.45f);
    static readonly string[] SkipNames = { "UI", "HUD", "Play" }; // Canvas children that are never tab screens

    static int uiLayer;

    [MenuItem("Tools/BasicallyWASHB/Build Lobby Tab UI")]
    public static void Build()
    {
        uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer < 0) uiLayer = 0;

        Canvas canvas = FindOrCreateCanvas();
        EnsureEventSystem();
        Transform c = canvas.transform;

        // Replace a previous TopBar instead of stacking a second copy (your screens are kept)
        Transform oldBar = c.Find("TopBar");
        if (oldBar != null)
        {
            if (!EditorUtility.DisplayDialog("Rebuild lobby tab bar?",
                    "This Canvas already has a TopBar. Replace it? Your screens are kept.", "Replace", "Cancel"))
                return;
            Undo.DestroyObjectImmediate(oldBar.gameObject);
        }

        // 1. Canvas Scaler
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = Undo.AddComponent<CanvasScaler>(canvas.gameObject);
        Undo.RecordObject(scaler, "Set Canvas Scaler");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // 2. Screens: use the Canvas's existing children, or make default ones.
        // Children that aren't tab screens are skipped: the in-game HUD ("UI" / "HUD"), the "Play" panel,
        // and any panel a PlayMenu opens.
        var notTabs = new HashSet<Transform>();
        foreach (PlayMenu pm in Object.FindObjectsByType<PlayMenu>(FindObjectsSortMode.None))
            if (pm.panel != null) notTabs.Add(pm.panel.transform);

        var panelList = new List<CanvasGroup>();
        var names = new List<string>();
        foreach (Transform child in c)
        {
            if (!(child is RectTransform)) continue;
            if (notTabs.Contains(child) || System.Array.IndexOf(SkipNames, child.name) >= 0) continue;
            CanvasGroup group = child.GetComponent<CanvasGroup>();
            if (group == null) group = Undo.AddComponent<CanvasGroup>(child.gameObject);
            Undo.RecordObject(group, "Set up screen");
            int idx = panelList.Count;
            group.alpha = idx == 0 ? 1f : 0f; // editor preview: show the first screen only
            group.interactable = idx == 0;
            group.blocksRaycasts = idx == 0;
            if (child.childCount == 0) AddPlaceholderTitle((RectTransform)child, child.name.ToUpper());
            panelList.Add(group);
            names.Add(child.name.ToUpper());
        }
        if (panelList.Count == 0)
        {
            for (int i = 0; i < TabNames.Length; i++)
            {
                CanvasGroup made = BuildPanel(c, i);
                Undo.RegisterCreatedObjectUndo(made.gameObject, "Build Lobby Tab UI");
                panelList.Add(made);
                names.Add(TabNames[i]);
            }
        }
        CanvasGroup[] panels = panelList.ToArray();
        string[] tabNames = names.ToArray();

        // 3. Top bar (last sibling so it draws over the panels)
        RectTransform topBar = UI("TopBar", c);
        topBar.anchorMin = new Vector2(0f, 1f);
        topBar.anchorMax = new Vector2(1f, 1f);
        topBar.pivot = new Vector2(0.5f, 1f);
        topBar.sizeDelta = new Vector2(0f, 80f);
        topBar.anchoredPosition = Vector2.zero;
        AddImage(topBar, new Color(0f, 0f, 0f, 0.55f));
        topBar.SetAsLastSibling();

        // 4. Tab row
        RectTransform tabsRow = UI("Tabs", topBar);
        Stretch(tabsRow);
        var rowLayout = tabsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = 40f;
        rowLayout.childAlignment = TextAnchor.MiddleCenter;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = false;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;

        // 5. Tab buttons
        var tabs = new LobbyTabBar.Tab[tabNames.Length];
        for (int i = 0; i < tabNames.Length; i++)
        {
            string pretty = tabNames[i].Substring(0, 1) + tabNames[i].Substring(1).ToLower();
            RectTransform btnRect = UI(pretty + "Tab", tabsRow);
            btnRect.sizeDelta = new Vector2(0f, 60f);
            Image hit = AddImage(btnRect, new Color(0f, 0f, 0f, 0f)); // invisible, but catches clicks
            var button = btnRect.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = hit;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None; // Q/E switching is handled by LobbyTabBar
            button.navigation = nav;

            var btnLayout = btnRect.gameObject.AddComponent<HorizontalLayoutGroup>();
            btnLayout.padding = new RectOffset(16, 16, 0, 0);
            btnLayout.childAlignment = TextAnchor.MiddleCenter;
            btnLayout.childControlWidth = true;
            btnLayout.childControlHeight = true;
            btnLayout.childForceExpandWidth = false;
            btnLayout.childForceExpandHeight = true;

            RectTransform labelRect = UI("Label", btnRect);
            TextMeshProUGUI label = AddText(labelRect, tabNames[i], 30f, i == 0 ? Color.white : Inactive,
                TextAlignmentOptions.Center);

            tabs[i] = new LobbyTabBar.Tab
            {
                name = tabNames[i],
                button = button,
                label = label,
                panel = panels[i],
            };
        }

        // 6. Underline (child of TopBar, not of Tabs, so the layout group leaves it alone)
        RectTransform underline = UI("Underline", topBar);
        underline.anchorMin = new Vector2(0.5f, 0f);
        underline.anchorMax = new Vector2(0.5f, 0f);
        underline.pivot = new Vector2(0.5f, 0f);
        underline.sizeDelta = new Vector2(120f, 4f);
        underline.anchoredPosition = new Vector2(0f, 6f);
        AddImage(underline, Accent).raycastTarget = false;

        // 7. Hook up LobbyTabBar
        var bar = topBar.gameObject.AddComponent<LobbyTabBar>();
        bar.tabs = tabs;
        bar.startTab = 0;
        bar.underline = underline;
        bar.activeColor = Color.white;
        bar.inactiveColor = Inactive;

        Undo.RegisterCreatedObjectUndo(topBar.gameObject, "Build Lobby Tab UI");

        LayoutRebuilder.ForceRebuildLayoutImmediate(tabsRow);
        EditorUtility.SetDirty(canvas.gameObject);
        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        Selection.activeGameObject = topBar.gameObject;

        Debug.Log("[LobbyUIBuilder] Built tabs " + string.Join(" / ", tabNames) + " on '" + canvas.name + "'. Press Play and click the tabs or use Q / E. Save the scene to keep it.");
    }

    // ---------------------------------------------------------------- screens

    static CanvasGroup BuildPanel(Transform canvas, int index)
    {
        RectTransform panel = UI(PanelNames[index], canvas);
        Stretch(panel);
        AddImage(panel, PanelColors[index]);
        CanvasGroup group = panel.gameObject.AddComponent<CanvasGroup>();
        // In the editor, show only the first screen; LobbyTabBar takes over in Play mode.
        group.alpha = index == 0 ? 1f : 0f;
        group.interactable = index == 0;
        group.blocksRaycasts = index == 0;

        RectTransform title = UI("Title", panel);
        TopLeft(title, new Vector2(80f, -130f), new Vector2(1000f, 90f));
        AddText(title, TabNames[index], 72f, Color.white, TextAlignmentOptions.Left);

        RectTransform sub = UI("Subtitle", panel);
        TopLeft(sub, new Vector2(80f, -215f), new Vector2(1200f, 40f));
        string what = TabNames[index].Substring(0, 1) + TabNames[index].Substring(1).ToLower();
        AddText(sub, "Placeholder: put your " + what + " screen content in " + PanelNames[index] + ".", 26f,
            new Color(1f, 1f, 1f, 0.55f), TextAlignmentOptions.Left, FontStyles.Normal);

        if (index == 0) BuildHomeContent(panel);
        else if (index == 1) BuildCards(panel, 4, false);
        else BuildCards(panel, 6, true);

        return group;
    }

    // A big title so an empty screen is recognisable when you switch tabs. Delete it once the screen has content.
    static void AddPlaceholderTitle(RectTransform panel, string text)
    {
        RectTransform title = UI("PlaceholderTitle", panel);
        Undo.RegisterCreatedObjectUndo(title.gameObject, "Add placeholder title");
        TopLeft(title, new Vector2(80f, -130f), new Vector2(1200f, 110f));
        AddText(title, text, 96f, new Color(0.1f, 0.1f, 0.12f), TextAlignmentOptions.Left);
    }

    static void BuildHomeContent(RectTransform panel)
    {
        RectTransform ready = UI("ReadyButton", panel);
        ready.anchorMin = ready.anchorMax = new Vector2(1f, 0f);
        ready.pivot = new Vector2(1f, 0f);
        ready.sizeDelta = new Vector2(420f, 110f);
        ready.anchoredPosition = new Vector2(-80f, 80f);
        Image img = AddImage(ready, Accent);
        var btn = ready.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;

        RectTransform label = UI("Label", ready);
        Stretch(label);
        AddText(label, "READY UP", 44f, Color.white, TextAlignmentOptions.Center);
    }

    static void BuildCards(RectTransform panel, int count, bool grid)
    {
        RectTransform area = UI("Cards", panel);
        area.anchorMin = new Vector2(0f, 0f);
        area.anchorMax = new Vector2(1f, 1f);
        area.offsetMin = new Vector2(80f, 80f);
        area.offsetMax = new Vector2(-80f, -280f);

        if (grid)
        {
            var g = area.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(300f, 300f);
            g.spacing = new Vector2(28f, 28f);
            g.startCorner = GridLayoutGroup.Corner.UpperLeft;
            g.childAlignment = TextAnchor.UpperLeft;
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 3;
        }
        else
        {
            var h = area.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 28f;
            h.childAlignment = TextAnchor.UpperLeft;
            h.childControlWidth = false;
            h.childControlHeight = false;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
        }

        for (int i = 0; i < count; i++)
        {
            RectTransform card = UI("Card_" + (i + 1), area);
            card.sizeDelta = new Vector2(320f, 440f);
            AddImage(card, CardColor);

            RectTransform label = UI("Label", card);
            label.anchorMin = new Vector2(0f, 0f);
            label.anchorMax = new Vector2(1f, 0f);
            label.pivot = new Vector2(0.5f, 0f);
            label.sizeDelta = new Vector2(0f, 60f);
            label.anchoredPosition = new Vector2(0f, 10f);
            AddText(label, (grid ? "SKIN " : "ITEM ") + (i + 1), 26f, Color.white, TextAlignmentOptions.Center);
        }
    }

    // ---------------------------------------------------------------- scene setup

    static Canvas FindOrCreateCanvas()
    {
        foreach (Canvas cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (cv.isRootCanvas && cv.gameObject.scene == EditorSceneManager.GetActiveScene())
                return cv;

        var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.layer = uiLayer;
        go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        Undo.RegisterCreatedObjectUndo(go, "Create Canvas");
        return go.GetComponent<Canvas>();
    }

    static void EnsureEventSystem()
    {
        if (Object.FindFirstObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
        go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
        go.AddComponent<StandaloneInputModule>();
#endif
        Undo.RegisterCreatedObjectUndo(go, "Create EventSystem");
    }

    // ---------------------------------------------------------------- helpers

    static RectTransform UI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = uiLayer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static void TopLeft(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
    }

    static Image AddImage(RectTransform rt, Color color)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.color = color;
        return img;
    }

    static TextMeshProUGUI AddText(RectTransform rt, string text, float size, Color color,
                                   TextAlignmentOptions align, FontStyles style = FontStyles.Bold)
    {
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.fontStyle = style;
        t.raycastTarget = false;
        return t;
    }
}
