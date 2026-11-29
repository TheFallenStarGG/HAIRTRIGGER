using System.Collections.Generic;
using UnityEngine;

// Builds the whole test arena from primitives at runtime (collision and gameplay layout never change).
// When the CI-downloaded packs exist (see tools/asset_sources.txt) it also dresses the arena with road tiles and
// city buildings and swaps the dummy targets for animated characters. Missing packs just mean the old look.
public static class LevelBuilder
{
    public static readonly Vector3 SpawnPos = new Vector3(0f, 0.05f, -25f);

    static Transform root;
    static Material mFloor, mWall, mConcrete, mCrate, mMetal, mAccent, mTargetBody, mTargetHead;
    static Material[] mContainers;
    static int charIndex;

    public static void Build()
    {
        root = new GameObject("Level").transform;
        charIndex = 0;

        mFloor = GameMaterials.Lit(Color.white, 0.12f, 0f, ProcTex.Concrete(new Color(0.52f, 0.53f, 0.55f), 256, 4, 0.12f, 1), 30f);
        mWall = GameMaterials.Lit(Color.white, 0.1f, 0f, ProcTex.Concrete(new Color(0.62f, 0.61f, 0.58f), 256, 0, 0.1f, 2), 1f);
        mConcrete = GameMaterials.Lit(Color.white, 0.12f, 0f, ProcTex.Concrete(new Color(0.46f, 0.47f, 0.49f), 256, 0, 0.14f, 3), 1f);
        mCrate = GameMaterials.Lit(Color.white, 0.2f, 0f, ProcTex.Concrete(new Color(0.55f, 0.37f, 0.19f), 128, 0, 0.22f, 4), 1f);
        mMetal = GameMaterials.Lit(new Color(0.22f, 0.24f, 0.27f), 0.55f, 0.75f);
        mAccent = GameMaterials.Lit(new Color(0.95f, 0.72f, 0.1f), 0.35f, 0.1f);
        mContainers = new[]
        {
            GameMaterials.Lit(new Color(0.70f, 0.17f, 0.13f), 0.5f, 0.35f),
            GameMaterials.Lit(new Color(0.12f, 0.33f, 0.62f), 0.5f, 0.35f),
            GameMaterials.Lit(new Color(0.16f, 0.50f, 0.28f), 0.5f, 0.35f),
            GameMaterials.Lit(new Color(0.88f, 0.52f, 0.12f), 0.5f, 0.35f),
        };
        mTargetBody = GameMaterials.Lit(new Color(0.85f, 0.22f, 0.16f), 0.3f, 0f);
        mTargetHead = GameMaterials.Lit(new Color(0.95f, 0.85f, 0.7f), 0.3f, 0f);

        // floor and outer walls
        Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(64f, 1f, 64f), mFloor);
        float wh = 8f;
        Box("WallN", new Vector3(0f, wh / 2f, 31.5f), new Vector3(66f, wh, 1f), mWall);
        Box("WallS", new Vector3(0f, wh / 2f, -31.5f), new Vector3(66f, wh, 1f), mWall);
        Box("WallE", new Vector3(31.5f, wh / 2f, 0f), new Vector3(1f, wh, 64f), mWall);
        Box("WallW", new Vector3(-31.5f, wh / 2f, 0f), new Vector3(1f, wh, 64f), mWall);

        // corner pillars
        foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
                Box("Pillar", new Vector3(sx * 27f, 3.5f, sz * 27f), new Vector3(1.6f, 7f, 1.6f), mConcrete);

        // central tower: platform on four posts, stairs on the +Z side
        Box("Platform", new Vector3(0f, 2.75f, 0f), new Vector3(10f, 0.5f, 10f), mConcrete);
        foreach (var sx in new[] { -4.5f, 4.5f })
            foreach (var sz in new[] { -4.5f, 4.5f })
                Box("Post", new Vector3(sx, 1.25f, sz), new Vector3(1f, 2.5f, 1f), mMetal);
        Box("RailBack", new Vector3(0f, 3.5f, -4.85f), new Vector3(10f, 1f, 0.3f), mMetal);
        Box("RailL", new Vector3(-4.85f, 3.5f, 0f), new Vector3(0.3f, 1f, 9.4f), mMetal);
        Box("RailR", new Vector3(4.85f, 3.5f, 0f), new Vector3(0.3f, 1f, 9.4f), mMetal);
        for (int i = 0; i < 12; i++)
        {
            float h = 0.25f * (i + 1);
            float z = 5f + (11 - i) * 0.8f + 0.4f;
            Box("Step", new Vector3(0f, h / 2f, z), new Vector3(4f, h, 0.8f), mConcrete);
        }

        // shipping containers (colored)
        Container(-18f, -11.8f, 0f, 0);
        Container(18f, -12f, 0f, 1);
        Container(-21f, 12f, 90f, 2);
        Container(21f, 10f, 90f, 3);
        Container(11f, -8f, 35f, 1);
        Container(-10f, -17f, 70f, 3);
        Container(9f, 21f, 0f, 0);
        Container(-8f, 22f, 20f, 2);

        // ramp up to the first container roof
        Box("Ramp", new Vector3(-18f, 1.2f, -18.55f), new Vector3(2.4f, 0.3f, 8f), mConcrete, new Vector3(-20f, 0f, 0f));

        // low cover walls
        LowWall(-10f, 0f, 0f, 6f);
        LowWall(11f, 2f, 90f, 5f);
        LowWall(0f, -11f, 0f, 8f);
        LowWall(15f, 17f, 30f, 6f);
        LowWall(-13f, 19f, -25f, 6f);

        // crates / stacks: x, z, size, stack height
        Crates(-4f, -19f, 1.6f, 1);
        Crates(-2.2f, -19.9f, 1.2f, 1);
        Crates(3f, -15f, 1.5f, 2);
        Crates(14f, -19f, 1.6f, 1);
        Crates(-14f, -6f, 1.6f, 2);
        Crates(24f, -3f, 1.5f, 1);
        Crates(-25f, 2f, 1.6f, 1);
        Crates(13f, 9f, 1.4f, 3);
        Crates(-6f, 12f, 1.5f, 2);
        Crates(26f, 24f, 1.6f, 2);
        Crates(-27f, -22f, 1.5f, 2);

        // yellow hazard strips on the platform edge
        Box("Hazard", new Vector3(0f, 3.02f, 4.6f), new Vector3(10f, 0.04f, 0.4f), mAccent);

        StaticBatchingUtility.Combine(root.gameObject);

        DressCity();
        BuildTargets();

        // make sure every collider is at its final position before the first physics query
        Physics.SyncTransforms();
    }

    static GameObject Box(string name, Vector3 pos, Vector3 size, Material m, Vector3 euler = default(Vector3))
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;

        // Make sure a BoxCollider exists. Reading/setting its properties below is what makes the
        // build keep the native BoxCollider class (a bare type reference was not enough).
        var col = g.GetComponent<BoxCollider>();
        if (col == null) col = g.AddComponent<BoxCollider>();
        if (col != null)
        {
            col.center = Vector3.zero;
            col.size = Vector3.one;
            col.isTrigger = false;
        }

        g.transform.SetParent(root, false);
        g.transform.localPosition = pos;
        g.transform.localScale = size;
        g.transform.localEulerAngles = euler;
        g.GetComponent<Renderer>().sharedMaterial = m;
        g.isStatic = true;
        return g;
    }

    static void Container(float x, float z, float yaw, int colorIdx)
    {
        Box("Container", new Vector3(x, 1.35f, z), new Vector3(2.4f, 2.7f, 6f), mContainers[colorIdx % mContainers.Length], new Vector3(0f, yaw, 0f));
    }

    static void LowWall(float x, float z, float yaw, float len)
    {
        Box("LowWall", new Vector3(x, 0.65f, z), new Vector3(len, 1.3f, 0.5f), mConcrete, new Vector3(0f, yaw, 0f));
    }

    static void Crates(float x, float z, float size, int stack)
    {
        for (int i = 0; i < stack; i++)
            Box("Crate", new Vector3(x, size * (i + 0.5f), z), new Vector3(size, size, size), mCrate, new Vector3(0f, 12f * i + x * 3f, 0f));
    }

    // ------------------------------------------------------------------ downloaded city dressing (visual only, no colliders)
    // Road tiles are laid over the floor and buildings from the city kits line the outside of the arena walls.
    static void DressCity()
    {
        try
        {
            var roadPrefab = AssetLibrary.Best("city-roads", n => n.Contains("road") && n.Contains("straight"));
            if (roadPrefab == null) roadPrefab = AssetLibrary.Best("city-roads", n => n.Contains("road"));
            var buildings = AssetLibrary.All("city-commercial", n => n.StartsWith("building"));
            buildings.AddRange(AssetLibrary.All("city-suburban", n => n.StartsWith("building")));
            if (roadPrefab == null && buildings.Count == 0) return;

            var city = new GameObject("City").transform;

            // kit scale: one road tile is 8 m wide; buildings from the same kits share that scale
            const float tile = 8f;
            float scale = 1f;
            GameObject reference = roadPrefab != null ? roadPrefab : buildings[0];
            float target = roadPrefab != null ? tile : 10f;
            var probe = AssetLibrary.Place(reference, null, 1f, false);
            var sz = AssetLibrary.SizeOf(probe.gameObject);
            Object.DestroyImmediate(probe.gameObject);
            float foot = Mathf.Max(sz.x, sz.z);
            if (foot > 0.001f) scale = target / foot;

            if (roadPrefab != null)
            {
                for (int ix = -4; ix < 4; ix++)
                    for (int iz = -4; iz < 4; iz++)
                    {
                        var t = AssetLibrary.Place(roadPrefab, city, scale, false);
                        t.position = new Vector3((ix + 0.5f) * tile, 0.02f, (iz + 0.5f) * tile);
                    }
            }

            if (buildings.Count > 0)
            {
                var rng = new System.Random(7);
                // north/south rows span the full width, east/west rows fit between them
                BuildingRow(city, buildings, rng, scale, 0, -50f, 50f);
                BuildingRow(city, buildings, rng, scale, 1, -50f, 50f);
                BuildingRow(city, buildings, rng, scale, 2, -33f, 33f);
                BuildingRow(city, buildings, rng, scale, 3, -33f, 33f);
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("City dressing skipped: " + e.Message);
        }
    }

    // side: 0 = north (+Z), 1 = south (-Z), 2 = east (+X), 3 = west (-X). Buildings face the arena.
    static void BuildingRow(Transform city, List<GameObject> list, System.Random rng, float scale, int side, float from, float to)
    {
        const float edge = 33f, gap = 1f;
        float cursor = from;
        int guard = 0, misses = 0;
        while (cursor < to && guard++ < 64)
        {
            var prefab = list[rng.Next(list.Count)];
            var b = AssetLibrary.Place(prefab, city, scale, true);
            var size = AssetLibrary.SizeOf(b.gameObject);
            float width = Mathf.Max(0.5f, size.x), depth = Mathf.Max(0.5f, size.z);
            if (cursor + width > to + 0.01f)
            {
                Object.DestroyImmediate(b.gameObject);
                if (++misses > 4) break;
                continue;
            }
            float along = cursor + width * 0.5f;
            float off = edge + depth * 0.5f;
            switch (side)
            {
                case 0: b.position = new Vector3(along, 0f, off); b.rotation = Quaternion.Euler(0f, 180f, 0f); break;
                case 1: b.position = new Vector3(along, 0f, -off); b.rotation = Quaternion.identity; break;
                case 2: b.position = new Vector3(off, 0f, along); b.rotation = Quaternion.Euler(0f, -90f, 0f); break;
                default: b.position = new Vector3(-off, 0f, along); b.rotation = Quaternion.Euler(0f, 90f, 0f); break;
            }
            cursor += width + gap;
        }
    }

    // ------------------------------------------------------------------ targets
    static void BuildTargets()
    {
        var troot = new GameObject("Targets").transform;
        Vector3[] spots =
        {
            new Vector3(0f, 0f, 18f), new Vector3(-12f, 0f, 10f), new Vector3(12f, 0f, 14f),
            new Vector3(-22f, 0f, -2f), new Vector3(22f, 0f, -6f), new Vector3(-8f, 0f, 26f),
            new Vector3(8f, 0f, 27f), new Vector3(25f, 0f, 18f), new Vector3(-26f, 0f, 22f),
            new Vector3(0f, 0f, -9f), new Vector3(0f, 3f, -3f), new Vector3(-3f, 3f, 2f),
            new Vector3(-18f, 2.7f, -11.8f),
        };
        foreach (var p in spots)
        {
            Vector3 look = SpawnPos - p; look.y = 0f;
            var rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;
            MakeTarget(troot, p, rot);
        }
    }

    static void MakeTarget(Transform parent, Vector3 pos, Quaternion rot)
    {
        var t = new GameObject("Target");
        t.transform.SetParent(parent, false);
        t.transform.position = pos;
        t.transform.rotation = rot;
        var cap = t.AddComponent<CapsuleCollider>();
        cap.height = 1.8f; cap.radius = 0.38f; cap.center = new Vector3(0f, 0.9f, 0f);

        // downloaded character model if there is one, otherwise the primitive dummy
        ModelAnim anim = null;
        bool model = false;
        try { model = AssetLibrary.TryCharacter(t.transform, charIndex++, 1.8f, out anim); }
        catch (System.Exception e) { Debug.LogWarning("Character skipped: " + e.Message); model = false; }

        if (!model)
        {
            Part(PrimitiveType.Cylinder, t.transform, new Vector3(0f, 0.75f, 0f), new Vector3(0.62f, 0.65f, 0.36f), mTargetBody);
            Part(PrimitiveType.Sphere, t.transform, new Vector3(0f, 1.62f, 0f), new Vector3(0.34f, 0.36f, 0.34f), mTargetHead);
            Part(PrimitiveType.Cube, t.transform, new Vector3(0f, 0.95f, -0.19f), new Vector3(0.36f, 0.36f, 0.03f), mAccent);
        }

        // Target.Awake collects the renderers, so the visuals above must already exist
        var tg = t.AddComponent<Target>();
        tg.anim = anim;
    }

    static void Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material m)
    {
        var g = GameObject.CreatePrimitive(type);
        Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = m;
    }
}
