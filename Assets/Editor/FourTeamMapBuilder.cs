using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds a 4-team suburban cul-de-sac map (in the spirit of a small "two houses across a street" map,
// expanded to four houses around a roundabout) in the currently open scene.
//
// Run it from the menu: Tools > BasicallyWASHB > Build 4-Team Map
//
// Layout (top-down, map is 80 x 80 m, centre at the origin):
//   - Red house in the south, Blue in the north (the first two teams face each other across the street),
//     Green in the west, Yellow in the east.
//   - Each team spawns in its fenced backyard behind its house (4 spawn pads per team, using your
//     redSpawn / blueSpawn / greenSpawn / yellowSpawn prefabs).
//   - Two-storey houses with a ramp staircase, open windows, an attached garage and a porch roof you can
//     jump onto. Cars and trucks in the street and a centre island for cover.
//   - Each corner between two houses has a side yard with a shed, hedges, barriers, crates and trees,
//     giving flanking routes between backyards.
//
// Everything is put on the "whatIsGround" layer so the player's ground check works on every surface.
public static class FourTeamMapBuilder
{
    const string RootName = "FourTeamMap";
    const string MatFolder = "Assets/MapGen/Materials";
    const float Half = 40f; // half the map size

    static int groundLayer;
    static Dictionary<string, Material> mats;

    struct Gap
    {
        public float at, width, bottom, top;
        public Gap(float at, float width, float bottom, float top)
        {
            this.at = at; this.width = width; this.bottom = bottom; this.top = top;
        }
    }

    [MenuItem("Tools/BasicallyWASHB/Build 4-Team Map")]
    public static void Build()
    {
        var existing = GameObject.Find(RootName);
        if (existing != null)
        {
            if (!EditorUtility.DisplayDialog("Rebuild map?",
                    "This scene already has a " + RootName + ". Replace it?", "Replace", "Cancel"))
                return;
            Undo.DestroyObjectImmediate(existing);
        }

        groundLayer = LayerMask.NameToLayer("whatIsGround");
        if (groundLayer < 0)
        {
            Debug.LogWarning("[MapBuilder] No 'whatIsGround' layer found; using Default. The player's ground check may not work.");
            groundLayer = 0;
        }

        LoadMaterials();

        var root = new GameObject(RootName);
        Transform r = root.transform;

        BuildGround(r);
        BuildStreet(r);
        BuildBoundary(r);

        string[] teams = { "Red", "Blue", "Green", "Yellow" };
        float[] angles = { 0f, 180f, 90f, 270f }; // Red south, Blue north, Green west, Yellow east
        var spawns = new Dictionary<string, List<GameObject>>();
        for (int i = 0; i < teams.Length; i++)
        {
            Transform q = Group("Team_" + teams[i], r, Vector3.zero, angles[i]);
            spawns[teams[i]] = BuildQuadrant(q, teams[i]);
        }

        Undo.RegisterCreatedObjectUndo(root, "Build 4-Team Map");
        WireGameManager(spawns);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;

        var sv = SceneView.lastActiveSceneView;
        if (sv != null)
        {
            sv.LookAt(Vector3.zero, Quaternion.Euler(55f, 35f, 0f), 60f);
            sv.Repaint();
        }

        Debug.Log("[MapBuilder] Built " + RootName + " with 4 spawn pads per team. Save the scene to keep it.");
    }

    // ---------------------------------------------------------------- materials

    static void LoadMaterials()
    {
        mats = new Dictionary<string, Material>();
        EnsureFolder("Assets/MapGen");
        EnsureFolder(MatFolder);

        MakeMat("Grass", new Color(0.33f, 0.55f, 0.24f));
        MakeMat("Asphalt", new Color(0.17f, 0.17f, 0.19f));
        MakeMat("Sidewalk", new Color(0.72f, 0.71f, 0.68f));
        MakeMat("Concrete", new Color(0.56f, 0.56f, 0.55f));
        MakeMat("WallCream", new Color(0.93f, 0.88f, 0.74f));
        MakeMat("WallTrim", new Color(0.96f, 0.96f, 0.94f));
        MakeMat("Roof", new Color(0.36f, 0.21f, 0.16f));
        MakeMat("WoodFloor", new Color(0.55f, 0.40f, 0.26f));
        MakeMat("Fence", new Color(0.58f, 0.43f, 0.29f));
        MakeMat("Picket", new Color(0.95f, 0.95f, 0.92f));
        MakeMat("Hedge", new Color(0.16f, 0.36f, 0.16f));
        MakeMat("Trunk", new Color(0.40f, 0.28f, 0.18f));
        MakeMat("Foliage", new Color(0.22f, 0.46f, 0.20f));
        MakeMat("Tire", new Color(0.07f, 0.07f, 0.07f));
        MakeMat("Window", new Color(0.16f, 0.21f, 0.27f), 0.8f);
        MakeMat("CarSilver", new Color(0.70f, 0.72f, 0.75f), 0.6f);
        MakeMat("CarTan", new Color(0.76f, 0.66f, 0.48f), 0.5f);
        MakeMat("Boundary", new Color(0.46f, 0.46f, 0.50f));

        mats["Red"] = TeamMat("Assets/matts/RED.mat", "TeamRed", new Color(0.80f, 0.12f, 0.12f));
        mats["Blue"] = TeamMat("Assets/matts/BLUE.mat", "TeamBlue", new Color(0.15f, 0.30f, 0.85f));
        mats["Green"] = TeamMat("Assets/matts/Green.mat", "TeamGreen", new Color(0.15f, 0.70f, 0.20f));
        mats["Yellow"] = TeamMat("Assets/matts/Yellow.mat", "TeamYellow", new Color(0.95f, 0.85f, 0.15f));
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }

    static void MakeMat(string key, Color c, float smoothness = 0.15f)
    {
        string path = MatFolder + "/" + key + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        mats[key] = m;
    }

    static Material TeamMat(string path, string fallbackKey, Color fallback)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        MakeMat(fallbackKey, fallback);
        return mats[fallbackKey];
    }

    // ---------------------------------------------------------------- primitives

    static Transform Group(string name, Transform parent, Vector3 pos, float yaw = 0f)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return go.transform;
    }

    static void Setup(GameObject go, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, string mat)
    {
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mats[mat];
        go.layer = groundLayer;
    }

    static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, string mat, float yaw = 0f)
    {
        return BoxR(name, parent, pos, size, mat, Quaternion.Euler(0f, yaw, 0f));
    }

    static GameObject BoxR(string name, Transform parent, Vector3 pos, Vector3 size, string mat, Quaternion rot)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Setup(go, name, parent, pos, rot, size, mat);
        return go;
    }

    // Cylinder with its real shape as the collider (the default capsule collider is wrong for flat discs).
    static GameObject Cyl(string name, Transform parent, Vector3 pos, float radius, float height, string mat,
                          bool solid = true, float zRot = 0f)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Setup(go, name, parent, pos, Quaternion.Euler(0f, 0f, zRot), new Vector3(radius * 2f, height * 0.5f, radius * 2f), mat);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        if (solid)
        {
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            mc.convex = true;
        }
        return go;
    }

    static GameObject Ball(string name, Transform parent, Vector3 pos, float diameter, string mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Setup(go, name, parent, pos, Quaternion.identity, Vector3.one * diameter, mat);
        return go;
    }

    // A straight wall from a to b (x/z in the parent's space), with optional openings.
    // Each Gap's "at" is the distance from a to the centre of the opening; bottom/top are heights above y0.
    static void Wall(string name, Transform parent, Vector2 a, Vector2 b, float y0, float height, float thick,
                     string mat, params Gap[] gaps)
    {
        Vector2 d = b - a;
        float len = d.magnitude;
        Vector2 dir = d / len;
        float yaw = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg; // local X runs along the wall
        var list = new List<Gap>(gaps);
        list.Sort((p, q) => p.at.CompareTo(q.at));

        int n = 0;
        void Seg(float s0, float s1, float h0, float h1)
        {
            if (s1 - s0 < 0.01f || h1 - h0 < 0.01f) return;
            Vector2 p = a + dir * ((s0 + s1) * 0.5f);
            Box(name + "_" + (n++), parent, new Vector3(p.x, y0 + (h0 + h1) * 0.5f, p.y),
                new Vector3(s1 - s0, h1 - h0, thick), mat, yaw);
        }

        float cursor = 0f;
        foreach (Gap g in list)
        {
            float l = g.at - g.width * 0.5f;
            float rr = g.at + g.width * 0.5f;
            Seg(cursor, l, 0f, height);
            Seg(l, rr, 0f, g.bottom);
            Seg(l, rr, g.top, height);
            cursor = rr;
        }
        Seg(cursor, len, 0f, height);
    }

    // Team-coloured frame around a door in a wall that runs along X.
    static void DoorFrame(Transform parent, float x, float z, float width, float height, string mat)
    {
        Box("DoorFrame_L", parent, new Vector3(x - width * 0.5f - 0.06f, height * 0.5f, z), new Vector3(0.12f, height, 0.45f), mat);
        Box("DoorFrame_R", parent, new Vector3(x + width * 0.5f + 0.06f, height * 0.5f, z), new Vector3(0.12f, height, 0.45f), mat);
        Box("DoorFrame_Top", parent, new Vector3(x, height + 0.06f, z), new Vector3(width + 0.24f, 0.12f, 0.45f), mat);
    }

    // ---------------------------------------------------------------- props

    static void Tree(Transform parent, Vector3 pos, float scale = 1f)
    {
        Transform t = Group("Tree", parent, pos);
        Cyl("Trunk", t, new Vector3(0f, 1.3f * scale, 0f), 0.25f * scale, 2.6f * scale, "Trunk");
        Ball("Leaves", t, new Vector3(0f, 3.3f * scale, 0f), 3.0f * scale, "Foliage");
        Ball("Leaves_Top", t, new Vector3(0.3f * scale, 4.4f * scale, 0.2f * scale), 2.0f * scale, "Foliage");
    }

    static void Wheels(Transform car, float halfTrack, float frontZ, float backZ, float radius)
    {
        foreach (float z in new[] { frontZ, backZ })
            foreach (float side in new[] { -1f, 1f })
                Cyl("Wheel", car, new Vector3(side * halfTrack, radius, z), radius, 0.3f, "Tire", false, 90f);
    }

    // Forward is +Z.
    static void Pickup(Transform parent, Vector3 pos, float yaw, string body)
    {
        Transform c = Group("PickupTruck", parent, pos, yaw);
        Box("Chassis", c, new Vector3(0f, 0.75f, 0f), new Vector3(2.0f, 0.7f, 5.2f), body);
        Box("Cab", c, new Vector3(0f, 1.5f, 0.9f), new Vector3(1.9f, 0.8f, 1.8f), body);
        Box("Windshield", c, new Vector3(0f, 1.55f, 1.81f), new Vector3(1.7f, 0.55f, 0.04f), "Window");
        Box("Bed_L", c, new Vector3(-0.95f, 1.35f, -1.4f), new Vector3(0.1f, 0.5f, 2.4f), body);
        Box("Bed_R", c, new Vector3(0.95f, 1.35f, -1.4f), new Vector3(0.1f, 0.5f, 2.4f), body);
        Box("Tailgate", c, new Vector3(0f, 1.35f, -2.55f), new Vector3(2.0f, 0.5f, 0.1f), body);
        Wheels(c, 0.95f, 1.7f, -1.7f, 0.42f);
    }

    static void Sedan(Transform parent, Vector3 pos, float yaw, string body)
    {
        Transform c = Group("Car", parent, pos, yaw);
        Box("Body", c, new Vector3(0f, 0.65f, 0f), new Vector3(1.8f, 0.6f, 4.3f), body);
        Box("Cabin", c, new Vector3(0f, 1.2f, -0.2f), new Vector3(1.6f, 0.55f, 2.2f), "Window");
        Box("CarRoof", c, new Vector3(0f, 1.51f, -0.2f), new Vector3(1.62f, 0.08f, 2.0f), body);
        Wheels(c, 0.85f, 1.35f, -1.35f, 0.35f);
    }

    static void Crate(Transform parent, Vector3 basePos)
    {
        Box("Crate", parent, basePos + new Vector3(0f, 0.5f, 0f), Vector3.one, "Fence");
    }

    // ---------------------------------------------------------------- shared areas

    static void BuildGround(Transform r)
    {
        Box("Ground", r, new Vector3(0f, -0.5f, 0f), new Vector3(Half * 2f + 2f, 1f, Half * 2f + 2f), "Grass");
    }

    static void BuildStreet(Transform r)
    {
        Transform s = Group("Street", r, Vector3.zero);
        Cyl("Sidewalk", s, new Vector3(0f, 0.005f, 0f), 14.5f, 0.01f, "Sidewalk");
        Cyl("Asphalt", s, new Vector3(0f, 0.012f, 0f), 13f, 0.012f, "Asphalt");

        // Centre island with a monument (each team's colour faces its house)
        Cyl("Island_Curb", s, new Vector3(0f, 0.225f, 0f), 3.4f, 0.45f, "Concrete");
        Cyl("Island_Grass", s, new Vector3(0f, 0.235f, 0f), 3.15f, 0.47f, "Grass");
        Box("Monument", s, new Vector3(0f, 1.47f, 0f), new Vector3(1.0f, 2.0f, 1.0f), "Concrete");
        Box("Monument_Cap", s, new Vector3(0f, 2.55f, 0f), new Vector3(1.3f, 0.16f, 1.3f), "WallTrim");
    }

    static void BuildBoundary(Transform r)
    {
        Transform b = Group("Boundary", r, Vector3.zero);
        float h = 8f, t = 1f, len = Half * 2f + 2f * t;
        Box("Wall_N", b, new Vector3(0f, h * 0.5f, Half + t * 0.5f), new Vector3(len, h, t), "Boundary");
        Box("Wall_S", b, new Vector3(0f, h * 0.5f, -Half - t * 0.5f), new Vector3(len, h, t), "Boundary");
        Box("Wall_E", b, new Vector3(Half + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, len), "Boundary");
        Box("Wall_W", b, new Vector3(-Half - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, len), "Boundary");
    }

    // ---------------------------------------------------------------- one team's quarter

    // Built in a frame where this team's house sits south of the centre (z = -24) and faces +Z (the street).
    // The same quarter is rotated four times, so every team gets an identical layout.
    static List<GameObject> BuildQuadrant(Transform q, string team)
    {
        // Monument panel and island bush facing this team
        Box("MonumentPanel", q, new Vector3(0f, 1.6f, -0.52f), new Vector3(0.7f, 0.7f, 0.05f), team);
        Ball("IslandBush", q, new Vector3(2.0f, 0.95f, -2.0f), 1.1f, "Hedge");

        // Street cover
        Pickup(q, new Vector3(6.4f, 0f, -6.4f), 45f, "CarSilver");
        Sedan(q, new Vector3(-4.5f, 0f, -11.2f), 100f, "CarTan");

        BuildHouse(q, team);
        List<GameObject> spawns = BuildYards(q, team);
        BuildCorner(q);
        return spawns;
    }

    static void BuildHouse(Transform q, string team)
    {
        Transform h = Group("House", q, new Vector3(0f, 0f, -24f));

        const float W = 12f, D = 9f, t = 0.3f;
        const float h1 = 3.0f;   // ground floor wall height (= height of the upstairs floor)
        const float slab = 0.2f; // upstairs floor thickness
        const float up = 3.2f;   // upstairs wall height (covers the slab edge)
        float hx = W * 0.5f, hz = D * 0.5f;
        float e = hx + t * 0.5f; // front/back walls run past the corners
        float iz = hz - t * 0.5f;
        float ix = hx - t * 0.5f;

        Box("Floor", h, new Vector3(0f, 0.01f, 0f), new Vector3(W, 0.02f, D), "WoodFloor");

        // Ground floor
        Wall("F1_Front", h, new Vector2(-e, hz), new Vector2(e, hz), 0f, h1, t, "WallCream",
            new Gap(e - 2f, 1.4f, 0f, 2.3f),          // front door at x = -2
            new Gap(e + 3f, 2.2f, 1.0f, 2.3f));       // window at x = +3
        Wall("F1_Back", h, new Vector2(e, -hz), new Vector2(-e, -hz), 0f, h1, t, "WallCream",
            new Gap(e - 2f, 1.4f, 0f, 2.3f),          // back door at x = +2
            new Gap(e + 3f, 2.2f, 1.0f, 2.3f));       // window at x = -3
        Wall("F1_Left", h, new Vector2(-hx, -iz), new Vector2(-hx, iz), 0f, h1, t, "WallCream",
            new Gap(iz, 2.0f, 1.0f, 2.3f));           // side window
        Wall("F1_Right", h, new Vector2(hx, iz), new Vector2(hx, -iz), 0f, h1, t, "WallCream",
            new Gap(iz + 1.5f, 1.4f, 0f, 2.3f));      // door into the garage at z = -1.5
        Wall("F1_Partition", h, new Vector2(1.5f, -2.85f), new Vector2(1.5f, iz), 0f, h1, 0.2f, "WallTrim",
            new Gap(3.85f, 1.4f, 0f, 2.3f));          // interior doorway at z = +1

        DoorFrame(h, -2f, hz, 1.4f, 2.3f, team);
        DoorFrame(h, 2f, -hz, 1.4f, 2.3f, team);

        // Upstairs floor, with a hole above the ramp
        Box("F2_Floor_A", h, new Vector3(0f, h1 + slab * 0.5f, (-2.85f + iz) * 0.5f),
            new Vector3(ix * 2f, slab, iz + 2.85f), "WoodFloor");
        Box("F2_Floor_B", h, new Vector3((-ix - 3.2f) * 0.5f, h1 + slab * 0.5f, (-iz - 2.85f) * 0.5f),
            new Vector3(ix - 3.2f, slab, iz - 2.85f), "WoodFloor");
        Box("F2_Floor_C", h, new Vector3((0.4f + ix) * 0.5f, h1 + slab * 0.5f, (-iz - 2.85f) * 0.5f),
            new Vector3(ix - 0.4f, slab, iz - 2.85f), "WoodFloor");
        Box("F2_Railing", h, new Vector3(-1.4f, h1 + slab + 0.5f, -2.85f), new Vector3(3.6f, 1.0f, 0.12f), "WallTrim");

        // Ramp staircase along the back wall, rising towards +X (about 28 degrees)
        {
            float x0 = -5.6f, x1 = 0.4f, rise = h1 + slab;
            float run = x1 - x0;
            float len = Mathf.Sqrt(run * run + rise * rise);
            float ang = Mathf.Atan2(rise, run);
            float thick = 0.2f;
            Vector3 mid = new Vector3((x0 + x1) * 0.5f, rise * 0.5f - (thick * 0.5f) / Mathf.Cos(ang), -3.6f);
            BoxR("Stairs", h, mid, new Vector3(len, thick, 1.4f), "Concrete", Quaternion.Euler(0f, 0f, ang * Mathf.Rad2Deg));
        }

        // Upstairs walls
        Wall("F2_Front", h, new Vector2(-e, hz), new Vector2(e, hz), h1, up, t, "WallCream",
            new Gap(e - 3.2f, 2.2f, 1.0f, 2.4f),
            new Gap(e + 3.2f, 2.2f, 1.0f, 2.4f));
        Wall("F2_Back", h, new Vector2(e, -hz), new Vector2(-e, -hz), h1, up, t, "WallCream",
            new Gap(e - 3f, 2.0f, 1.0f, 2.4f));
        Wall("F2_Left", h, new Vector2(-hx, -iz), new Vector2(-hx, iz), h1, up, t, "WallCream",
            new Gap(iz, 2.0f, 1.0f, 2.4f));
        Wall("F2_Right", h, new Vector2(hx, iz), new Vector2(hx, -iz), h1, up, t, "WallCream",
            new Gap(iz, 2.0f, 1.0f, 2.4f));

        // Team shutters beside the upstairs front windows, and a team banner on the back wall
        foreach (float wx in new[] { -3.2f, 3.2f })
            foreach (float side in new[] { -1f, 1f })
                Box("Shutter", h, new Vector3(wx + side * 1.4f, h1 + 1.7f, hz + 0.18f), new Vector3(0.5f, 1.4f, 0.06f), team);
        Box("TeamBanner", h, new Vector3(-1.5f, h1 + 1.7f, -hz - 0.18f), new Vector3(1.6f, 1.6f, 0.06f), team);

        // Ceiling and pitched roof (ridge runs along X)
        float top = h1 + up; // 6.2
        Box("Ceiling", h, new Vector3(0f, top + 0.1f, 0f), new Vector3(W + t, 0.2f, D + t), "WallTrim");
        {
            float eave = hz + 0.6f, ridgeH = 2.0f, roofY = top + 0.2f;
            float slope = Mathf.Sqrt(eave * eave + ridgeH * ridgeH);
            float ang = Mathf.Atan2(ridgeH, eave) * Mathf.Rad2Deg;
            BoxR("Roof_Front", h, new Vector3(0f, roofY + ridgeH * 0.5f, eave * 0.5f), new Vector3(W + 1.2f, 0.2f, slope), "Roof", Quaternion.Euler(ang, 0f, 0f));
            BoxR("Roof_Back", h, new Vector3(0f, roofY + ridgeH * 0.5f, -eave * 0.5f), new Vector3(W + 1.2f, 0.2f, slope), "Roof", Quaternion.Euler(-ang, 0f, 0f));
            for (int k = 0; k < 4; k++) // stepped gable ends
            {
                float halfW = hz * (1f - (k + 1) / 4f) + 0.2f;
                foreach (float side in new[] { -1f, 1f })
                    Box("Gable", h, new Vector3(side * hx, roofY + 0.25f + 0.5f * k, 0f), new Vector3(t, 0.5f, halfW * 2f), "WallCream");
            }
        }

        // Porch roof over the front door (you can jump onto it and climb in the upstairs window)
        Box("PorchRoof", h, new Vector3(-2f, 2.9f, hz + 1.1f), new Vector3(3.2f, 0.15f, 2.2f), "WallTrim");
        Box("PorchPost_L", h, new Vector3(-3.4f, 1.45f, hz + 2.0f), new Vector3(0.2f, 2.9f, 0.2f), "WallTrim");
        Box("PorchPost_R", h, new Vector3(-0.6f, 1.45f, hz + 2.0f), new Vector3(0.2f, 2.9f, 0.2f), "WallTrim");

        // Attached garage on the +X side, open at the front
        {
            float gx0 = hx + t * 0.5f, gx1 = 11.65f;
            float gh = 2.8f;
            Box("Garage_Floor", h, new Vector3((gx0 + gx1) * 0.5f, 0.01f, 0f), new Vector3(gx1 - gx0, 0.02f, D), "Concrete");
            Wall("Garage_Back", h, new Vector2(gx0, -hz), new Vector2(gx1, -hz), 0f, gh, t, "WallCream",
                new Gap(9f - gx0, 1.2f, 0f, 2.2f));
            Wall("Garage_Side", h, new Vector2(11.5f, -iz), new Vector2(11.5f, hz), 0f, gh, t, "WallCream",
                new Gap(iz, 1.6f, 1.0f, 2.0f));
            Box("Garage_Roof", h, new Vector3((gx0 + gx1) * 0.5f, gh + 0.1f, 0.15f), new Vector3(gx1 - gx0 + 0.3f, 0.2f, D + 0.6f), "Roof");
            Box("Garage_Door", h, new Vector3((gx0 + 11.35f) * 0.5f, 2.45f, hz), new Vector3(11.35f - gx0, 0.7f, 0.1f), team);
            Box("Workbench", h, new Vector3(10.8f, 0.5f, -3.4f), new Vector3(1.0f, 1.0f, 1.8f), "Fence");
            Crate(h, new Vector3(7.2f, 0f, -3.6f));
            Crate(h, new Vector3(7.2f, 1f, -3.6f));
            Crate(h, new Vector3(8.3f, 0f, -3.6f));
        }

        // Driveway, walkway and a car in the driveway
        Box("Driveway", h, new Vector3(8.85f, 0.015f, 8.5f), new Vector3(4.6f, 0.03f, 8f), "Concrete");
        Box("Walkway", h, new Vector3(-2f, 0.015f, 7.25f), new Vector3(1.4f, 0.03f, 5.5f), "Sidewalk");
        Sedan(h, new Vector3(8.85f, 0f, hz + 3.2f), 0f, "CarSilver");
    }

    // Front yard, side paths and the fenced backyard with the spawn pads. Coordinates are relative to the house.
    static List<GameObject> BuildYards(Transform q, string team)
    {
        Transform y = Group("Yards", q, new Vector3(0f, 0f, -24f));

        // Front yard: low picket fence with a gap at the walkway, a hedge and a mailbox
        Wall("PicketFence", y, new Vector2(-9f, 8.5f), new Vector2(6.0f, 8.5f), 0f, 0.9f, 0.08f, "Picket",
            new Gap(7.0f, 1.6f, 0f, 0.9f));
        Box("FrontHedge", y, new Vector3(-5.5f, 0.6f, 6.6f), new Vector3(4.0f, 1.2f, 1.0f), "Hedge");
        Box("MailboxPost", y, new Vector3(6.3f, 0.6f, 9.3f), new Vector3(0.12f, 1.2f, 0.12f), "Fence");
        Box("Mailbox", y, new Vector3(6.3f, 1.3f, 9.3f), new Vector3(0.3f, 0.3f, 0.5f), team);

        // Side fences (1.8 m, with a gate into the corner yard), running back to the boundary wall
        Wall("SideFence_L", y, new Vector2(-9f, -16f), new Vector2(-9f, 8.5f), 0f, 1.8f, 0.12f, "Fence",
            new Gap(6f, 2.2f, 0f, 1.8f));
        Wall("SideFence_R", y, new Vector2(13.5f, -16f), new Vector2(13.5f, 4.5f), 0f, 1.8f, 0.12f, "Fence",
            new Gap(6f, 2.2f, 0f, 1.8f));

        // Backyard: patio, swing set, dog house, flag
        Box("Patio", y, new Vector3(2f, 0.015f, -6.2f), new Vector3(4f, 0.03f, 3f), "Concrete");
        Box("SwingPost_L", y, new Vector3(-7.5f, 1.2f, -7f), new Vector3(0.15f, 2.4f, 0.15f), "Fence");
        Box("SwingPost_R", y, new Vector3(-4.5f, 1.2f, -7f), new Vector3(0.15f, 2.4f, 0.15f), "Fence");
        Box("SwingBeam", y, new Vector3(-6f, 2.45f, -7f), new Vector3(3.3f, 0.15f, 0.15f), "Fence");
        Box("Swing", y, new Vector3(-6f, 0.5f, -7f), new Vector3(0.6f, 0.06f, 0.35f), team);
        Box("DogHouse", y, new Vector3(11.3f, 0.55f, -7.5f), new Vector3(1.3f, 1.1f, 1.3f), "Fence");
        Box("PlanterWall", y, new Vector3(2f, 0.45f, -9.2f), new Vector3(4f, 0.9f, 0.5f), "Concrete");
        Cyl("FlagPole", y, new Vector3(9f, 3f, -14f), 0.06f, 6f, "Concrete");
        Box("Flag", y, new Vector3(9.62f, 5.5f, -14f), new Vector3(1.2f, 0.8f, 0.04f), team);

        // Spawn pads (your team spawn prefabs, flattened into pads on the ground)
        string prefabPath = "Assets/PREFABS/Spawns/" + team.ToLower() + "Spawn.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
            Debug.LogWarning("[MapBuilder] Couldn't find " + prefabPath + "; using plain cubes for " + team + " spawns.");

        var spawns = new List<GameObject>();
        float[] xs = { -5f, -1.5f, 2f, 5.5f };
        for (int i = 0; i < xs.Length; i++)
        {
            GameObject sp;
            if (prefab != null)
            {
                sp = (GameObject)PrefabUtility.InstantiatePrefab(prefab, y);
            }
            else
            {
                sp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                sp.transform.SetParent(y, false);
                sp.GetComponent<Renderer>().sharedMaterial = mats[team];
            }
            sp.name = team + "Spawn_" + (i + 1);
            sp.transform.localPosition = new Vector3(xs[i], 0.03f, -12.5f);
            sp.transform.localRotation = Quaternion.identity;
            sp.transform.localScale = new Vector3(1.6f, 0.05f, 1.6f);
            sp.layer = groundLayer;
            var rend = sp.GetComponent<Renderer>();
            if (rend != null) rend.sharedMaterial = mats[team]; // colour the pad in the team colour
            spawns.Add(sp);
        }
        return spawns;
    }

    // The corner yard between this team's garage side and the next house: flanking routes and cover.
    static void BuildCorner(Transform q)
    {
        Transform c = Group("CornerYard", q, Vector3.zero);

        // Shed with an open door facing the street
        Transform shed = Group("Shed", c, new Vector3(27f, 0f, -33f));
        Wall("Shed_Front", shed, new Vector2(-2.15f, 1.75f), new Vector2(2.15f, 1.75f), 0f, 2.6f, 0.2f, "WallCream",
            new Gap(2.15f, 1.2f, 0f, 2.1f));
        Wall("Shed_Back", shed, new Vector2(2.15f, -1.75f), new Vector2(-2.15f, -1.75f), 0f, 2.6f, 0.2f, "WallCream");
        Wall("Shed_Left", shed, new Vector2(-2f, -1.65f), new Vector2(-2f, 1.65f), 0f, 2.6f, 0.2f, "WallCream",
            new Gap(1.65f, 1.2f, 1.0f, 1.8f));
        Wall("Shed_Right", shed, new Vector2(2f, 1.65f), new Vector2(2f, -1.65f), 0f, 2.6f, 0.2f, "WallCream");
        Box("Shed_Roof", shed, new Vector3(0f, 2.68f, 0f), new Vector3(4.8f, 0.16f, 4.2f), "Roof");
        Box("Shed_Floor", shed, new Vector3(0f, 0.01f, 0f), new Vector3(4f, 0.02f, 3.3f), "WoodFloor");

        Pickup(c, new Vector3(20.5f, 0f, -15.5f), 30f, "CarTan");
        Box("Hedge", c, new Vector3(31f, 0.7f, -21f), new Vector3(7f, 1.4f, 1.0f), "Hedge");
        Box("Barrier_1", c, new Vector3(18.5f, 0.45f, -25f), new Vector3(0.6f, 0.9f, 3.0f), "Concrete");
        Box("Barrier_2", c, new Vector3(35f, 0.45f, -14f), new Vector3(3.0f, 0.9f, 0.6f), "Concrete");
        Box("Barrier_3", c, new Vector3(36f, 0.45f, -28f), new Vector3(0.6f, 0.9f, 3.0f), "Concrete");
        Crate(c, new Vector3(20f, 0f, -36.5f));
        Crate(c, new Vector3(21.1f, 0f, -36.5f));
        Crate(c, new Vector3(20.5f, 1f, -36.5f));
        Tree(c, new Vector3(16.5f, 0f, -37.5f));
        Tree(c, new Vector3(37.5f, 0f, -11.5f), 0.9f);
        Tree(c, new Vector3(37f, 0f, -37f), 1.1f);
    }

    // ---------------------------------------------------------------- GameManager

    // If this scene has a GameManager, point its team spawn lists at the new spawn pads.
    static void WireGameManager(Dictionary<string, List<GameObject>> spawns)
    {
        var gm = Object.FindFirstObjectByType<GameManager>();
        if (gm == null)
        {
            Debug.Log("[MapBuilder] No GameManager in this scene, so team spawn lists weren't assigned.");
            return;
        }

        Undo.RecordObject(gm, "Assign map spawns");
        gm.redSpawns = spawns["Red"].ToArray();
        gm.blueSpawns = spawns["Blue"].ToArray();
        gm.greenSpawns = spawns["Green"].ToArray();
        gm.yellowSpawns = spawns["Yellow"].ToArray();
        EditorUtility.SetDirty(gm);
        Debug.Log("[MapBuilder] Assigned the new spawn pads to the GameManager's team spawn lists.");
    }
}
