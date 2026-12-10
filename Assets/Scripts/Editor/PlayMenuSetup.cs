using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Sets up the Apex-style Play screen in the open scene:
//   - a PLAY button on the first tab's screen (Home), bottom-left
//   - a BACK button on the "Play" panel, top-left
//   - a Canvas Group on the Play panel
//   - a PlayMenu on the Canvas with everything filled in
// Run it from the menu: Tools > BasicallyWASHB > Set Up Play Menu. Running it again reuses what's already there.
public static class PlayMenuSetup
{
    static readonly Color Accent = new Color(0.93f, 0.26f, 0.21f);

    [MenuItem("Tools/BasicallyWASHB/Set Up Play Menu")]
    public static void SetUp()
    {
        LobbyTabBar bar = Object.FindFirstObjectByType<LobbyTabBar>();
        if (bar == null)
        {
            EditorUtility.DisplayDialog("Set Up Play Menu", "Couldn't find a LobbyTabBar in the open scene.", "OK");
            return;
        }

        Transform canvas = bar.transform.parent;
        Transform play = canvas.Find("Play");
        if (play == null)
        {
            EditorUtility.DisplayDialog("Set Up Play Menu",
                "Couldn't find a panel named \"Play\" next to " + bar.name + " under " + canvas.name + ".", "OK");
            return;
        }

        if (bar.tabs == null || bar.tabs.Length == 0 || bar.tabs[0].panel == null)
        {
            EditorUtility.DisplayDialog("Set Up Play Menu", "The LobbyTabBar's first tab has no screen to put the PLAY button on.", "OK");
            return;
        }
        RectTransform home = (RectTransform)bar.tabs[0].panel.transform;

        int uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer < 0) uiLayer = 0;

        // Canvas Group on the Play panel
        CanvasGroup group = play.GetComponent<CanvasGroup>();
        if (group == null) group = Undo.AddComponent<CanvasGroup>(play.gameObject);

        // PLAY button on Home (bottom-left, like Apex's READY button)
        Button playButton = FindButton(home, "PlayButton");
        if (playButton == null)
            playButton = MakeButton(home, "PlayButton", "PLAY", 52f, uiLayer, Accent,
                new Vector2(0f, 0f), new Vector2(80f, 80f), new Vector2(420f, 120f));

        // BACK button on the Play panel (top-left)
        Button backButton = FindButton(play, "BackButton");
        if (backButton == null)
            backButton = MakeButton(play, "BackButton", "<  BACK", 32f, uiLayer, new Color(0f, 0f, 0f, 0.65f),
                new Vector2(0f, 1f), new Vector2(40f, -40f), new Vector2(240f, 70f));

        // PlayMenu on the Canvas
        PlayMenu menu = canvas.GetComponent<PlayMenu>();
        if (menu == null) menu = Undo.AddComponent<PlayMenu>(canvas.gameObject);
        Undo.RecordObject(menu, "Set up Play Menu");
        menu.panel = group;
        menu.openButton = playButton;
        menu.backButton = backButton;
        menu.tabBar = bar;
        EditorUtility.SetDirty(menu);

        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        Selection.activeGameObject = canvas.gameObject;
        Debug.Log("[PlayMenuSetup] PLAY button on " + home.name + " opens " + play.name +
                  "; BACK / Esc closes it. PlayMenu is on " + canvas.name + ". Save the scene to keep it.");
    }

    // Hides the in-game HUD ("UI" next to the tab bar) in the menu and shows it in a match, using MatchUiSwitcher.
    [MenuItem("Tools/BasicallyWASHB/Set Up HUD Switching")]
    public static void SetUpHudSwitching()
    {
        LobbyTabBar bar = Object.FindFirstObjectByType<LobbyTabBar>(FindObjectsInactive.Include);
        if (bar == null)
        {
            EditorUtility.DisplayDialog("Set Up HUD Switching", "Couldn't find a LobbyTabBar in the open scene.", "OK");
            return;
        }

        Transform canvas = bar.transform.parent;
        Transform hud = canvas.Find("UI");
        if (hud == null) hud = canvas.Find("HUD");
        if (hud == null)
        {
            EditorUtility.DisplayDialog("Set Up HUD Switching",
                "Couldn't find your HUD: an object named \"UI\" or \"HUD\" under " + canvas.name + ".", "OK");
            return;
        }

        MatchUiSwitcher sw = canvas.GetComponent<MatchUiSwitcher>();
        if (sw == null) sw = Undo.AddComponent<MatchUiSwitcher>(canvas.gameObject);
        Undo.RecordObject(sw, "Set up HUD switching");
        sw.hud = hud.gameObject;
        sw.tabBar = bar;
        sw.playMenu = canvas.GetComponent<PlayMenu>();
        EditorUtility.SetDirty(sw);

        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        Selection.activeGameObject = canvas.gameObject;
        Debug.Log("[PlayMenuSetup] " + hud.name + " now shows only in a match; the menu shows otherwise. MatchUiSwitcher is on " +
                  canvas.name + ". Save the scene to keep it.");
    }

    // Removes "SetActive(false) on the Play panel" from every session widget's Joined Session event.
    // MatchUiSwitcher already hides the Play panel when a match starts. Switching the panel off from inside
    // Joined Session unregisters the other widgets while the package is still looping over them, which throws
    // "Index was out of range" and stops Create Session's own Joined Session (the pre-game timer) from running.
    [MenuItem("Tools/BasicallyWASHB/Fix Session Join Events")]
    public static void FixSessionJoinEvents()
    {
        PlayMenu menu = Object.FindFirstObjectByType<PlayMenu>(FindObjectsInactive.Include);
        GameObject playPanel = menu != null && menu.panel != null ? menu.panel.gameObject : null;
        if (playPanel == null)
        {
            EditorUtility.DisplayDialog("Fix Session Join Events",
                "Couldn't find the Play panel (the PlayMenu's Panel) in the open scene.", "OK");
            return;
        }

        int removed = 0;
        var touched = new System.Collections.Generic.List<string>();
        foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            var so = new SerializedObject(mb);
            SerializedProperty calls = so.FindProperty("JoinedSession.m_PersistentCalls.m_Calls");
            if (calls == null || !calls.isArray) continue;

            bool changed = false;
            for (int i = calls.arraySize - 1; i >= 0; i--)
            {
                SerializedProperty call = calls.GetArrayElementAtIndex(i);
                Object target = call.FindPropertyRelative("m_Target").objectReferenceValue;
                string method = call.FindPropertyRelative("m_MethodName").stringValue;
                bool arg = call.FindPropertyRelative("m_Arguments.m_BoolArgument").boolValue;
                if (target == playPanel && method == "SetActive" && !arg)
                {
                    calls.DeleteArrayElementAtIndex(i);
                    changed = true;
                    removed++;
                }
            }
            if (changed)
            {
                so.ApplyModifiedProperties(); // undoable
                touched.Add(mb.gameObject.name);
            }
        }

        if (removed > 0) EditorSceneManager.MarkSceneDirty(playPanel.scene);
        Debug.Log("[PlayMenuSetup] Removed " + removed + " \"hide " + playPanel.name + "\" call(s) from Joined Session on: " +
                  (touched.Count > 0 ? string.Join(", ", touched) : "nothing (already clean)") + ". Save the scene to keep it.");
    }

    static Button FindButton(Transform parent, string name)
    {
        Transform t = parent.Find(name);
        return t != null ? t.GetComponent<Button>() : null;
    }

    static Button MakeButton(Transform parent, string name, string text, float fontSize, int layer, Color bg,
                             Vector2 corner, Vector2 offset, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.layer = layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = corner;
        rt.pivot = corner;
        rt.sizeDelta = size;
        rt.anchoredPosition = offset;
        rt.SetAsLastSibling();

        var img = go.GetComponent<Image>();
        img.color = bg;
        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        var colors = btn.colors;
        colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        btn.colors = colors;

        var labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.layer = layer;
        var lrt = (RectTransform)labelGo.transform;
        lrt.SetParent(rt, false);
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;
        var label = labelGo.AddComponent<TextMeshProUGUI>();
        label.text = text;
        label.fontSize = fontSize;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;

        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        return btn;
    }
}
