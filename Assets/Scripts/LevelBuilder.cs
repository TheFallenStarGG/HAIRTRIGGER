using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// LEVEL 1: DEAD STREET.
// A gauntlet of five spaces connected by corridors, every fight sealed behind laser gates:
//   Loading Yard -> City Plaza (balcony snipers) -> Parking Garage (flanking shotgunners, ramp snipers)
//   -> stairwell -> Rooftop (boss, then extraction at the helipad).
// All collision is primitives built at runtime; the downloaded city kits (roads, buildings, cars) are dressing.
// The navmesh enemies walk on is baked at runtime from those colliders.
public static class LevelBuilder
{
    public static readonly Vector3 SpawnPos = new Vector3(0f, 0.05f, -6f);
    public const float SpawnYaw = 0f;

    public static List<LevelZone> Zones;
    public static Bounds ExtractBounds;
    public static GameObject Beacon;

    // Road tiles from the kit: if the lane markings run across the street instead of along it, flip this.
    const bool RoadsAlongX = false;

    static Transform root, dyn;
    static Material mAsphalt, mPaving, mWall, mConcrete, mCrate, mMetal, mAccent, mRoof, mGarage, mPlanter, mWater, mGlass;
    static Material mWhite, mRed, mGreen, mYellow;
    static Material[] mContainers, mCars;
    static readonly List<float[]> carSpecs = new List<float[]>();

    // ================================================================== build
    public static void Build()
    {
        root = new GameObject("Level").transform;
        dyn = new GameObject("LevelDynamic").transform;
        carSpecs.Clear();
        MakeMaterials();

        BuildYard();
        BuildCorridor(34.5f, 56.5f, "Corridor1");
        BuildPlaza();
        BuildCorridor(116.5f, 136.5f, "Corridor2");
        BuildGarage();
        BuildStairwell();
        BuildRoof();
        BuildSkyline();

        StaticBatchingUtility.Combine(root.gameObject);

        PlaceCars();
        DressCity();
        Physics.SyncTransforms();
        BakeNavMesh();
        BuildZones();     // gates + waves (gates are created after the bake so they never cut the navmesh)
    }

    static void MakeMaterials()
    {
        mAsphalt = GameMaterials.Lit(Color.white, 0.15f, 0f, ProcTex.Concrete(new Color(0.20f, 0.21f, 0.23f), 256, 0, 0.16f, 11), 14f);
        mPaving = GameMaterials.Lit(Color.white, 0.2f, 0f, ProcTex.Concrete(new Color(0.50f, 0.48f, 0.45f), 256, 4, 0.12f, 12), 20f);
        mWall = GameMaterials.Lit(Color.white, 0.1f, 0f, ProcTex.Concrete(new Color(0.58f, 0.55f, 0.52f), 256, 0, 0.12f, 13), 3f);
        mConcrete = GameMaterials.Lit(Color.white, 0.12f, 0f, ProcTex.Concrete(new Color(0.45f, 0.46f, 0.48f), 256, 0, 0.14f, 14), 1.5f);
        mCrate = GameMaterials.Lit(Color.white, 0.2f, 0f, ProcTex.Concrete(new Color(0.55f, 0.37f, 0.19f), 128, 0, 0.22f, 15), 1f);
        mMetal = GameMaterials.Lit(new Color(0.22f, 0.24f, 0.27f), 0.55f, 0.75f);
        mAccent = GameMaterials.Lit(new Color(0.95f, 0.72f, 0.1f), 0.35f, 0.1f);
        mRoof = GameMaterials.Lit(Color.white, 0.1f, 0f, ProcTex.Concrete(new Color(0.30f, 0.31f, 0.33f), 256, 4, 0.14f, 16), 22f);
        mGarage = GameMaterials.Lit(Color.white, 0.25f, 0f, ProcTex.Concrete(new Color(0.26f, 0.27f, 0.29f), 256, 0, 0.18f, 17), 14f);
        mPlanter = GameMaterials.Lit(new Color(0.18f, 0.38f, 0.17f), 0.1f, 0f);
        mWater = GameMaterials.Unlit(new Color(0.12f, 0.35f, 0.55f));
        mGlass = GameMaterials.Lit(new Color(0.12f, 0.2f, 0.28f), 0.9f, 0.6f);
        mWhite = GameMaterials.Unlit(new Color(2.4f, 2.3f, 2.0f));
        mRed = GameMaterials.Unlit(new Color(3.4f, 0.22f, 0.15f));
        mGreen = GameMaterials.Unlit(new Color(0.4f, 3.0f, 0.9f));
        mYellow = GameMaterials.Unlit(new Color(3.0f, 2.2f, 0.4f));
        mContainers = new[]
        {
            GameMaterials.Lit(new Color(0.70f, 0.17f, 0.13f), 0.5f, 0.35f),
            GameMaterials.Lit(new Color(0.12f, 0.33f, 0.62f), 0.5f, 0.35f),
            GameMaterials.Lit(new Color(0.16f, 0.50f, 0.28f), 0.5f, 0.35f),
            GameMaterials.Lit(new Color(0.88f, 0.52f, 0.12f), 0.5f, 0.35f),
        };
        mCars = new[]
        {
            GameMaterials.Lit(new Color(0.65f, 0.10f, 0.10f), 0.6f, 0.4f),
            GameMaterials.Lit(new Color(0.12f, 0.20f, 0.45f), 0.6f, 0.4f),
            GameMaterials.Lit(new Color(0.75f, 0.75f, 0.72f), 0.6f, 0.4f),
            GameMaterials.Lit(new Color(0.10f, 0.10f, 0.11f), 0.6f, 0.4f),
            GameMaterials.Lit(new Color(0.80f, 0.62f, 0.12f), 0.6f, 0.4f),
        };
    }

    // ================================================================== primitives
    static GameObject Box(string name, Vector3 pos, Vector3 size, Material m, Vector3 euler = default(Vector3))
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        var col = g.GetComponent<BoxCollider>();
        if (col == null) col = g.AddComponent<BoxCollider>();
        if (col != null) { col.center = Vector3.zero; col.size = Vector3.one; col.isTrigger = false; }
        g.transform.SetParent(root, false);
        g.transform.localPosition = pos;
        g.transform.localScale = size;
        g.transform.localEulerAngles = euler;
        g.GetComponent<Renderer>().sharedMaterial = m;
        g.isStatic = true;
        return g;
    }

    // visual only, no collider at all (the collider is removed immediately so the navmesh bake never sees it)
    static Transform Deco(PrimitiveType t, string name, Vector3 pos, Vector3 scale, Vector3 euler, Material m, Transform parent = null)
    {
        var g = GameObject.CreatePrimitive(t);
        g.name = name;
        var c = g.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);
        g.transform.SetParent(parent != null ? parent : root, false);
        g.transform.localPosition = pos;
        g.transform.localEulerAngles = euler;
        g.transform.localScale = scale;
        var r = g.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return g.transform;
    }

    // a round prop: cylinder to look at, box to collide with
    static void Round(string name, Vector3 pos, float radius, float height, Material m)
    {
        Deco(PrimitiveType.Cylinder, name, pos, new Vector3(radius * 2f, height * 0.5f, radius * 2f), Vector3.zero, m);
        var g = new GameObject(name + "Col");
        g.transform.SetParent(root, false);
        g.transform.localPosition = pos;
        var bc = g.AddComponent<BoxCollider>();
        bc.size = new Vector3(radius * 1.7f, height, radius * 1.7f);
    }

    static void FloorRect(string name, float x0, float x1, float z0, float z1, Material m, float topY = 0f)
    {
        Box(name, new Vector3((x0 + x1) * 0.5f, topY - 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 1f, z1 - z0), m);
    }

    static void WallAlongZ(string name, float x, float z0, float z1, float h, float thick, Material m, float baseY = 0f)
    {
        Box(name, new Vector3(x, baseY + h * 0.5f, (z0 + z1) * 0.5f), new Vector3(thick, h, z1 - z0), m);
    }

    static void WallAlongX(string name, float z, float x0, float x1, float h, float thick, Material m, float baseY = 0f)
    {
        Box(name, new Vector3((x0 + x1) * 0.5f, baseY + h * 0.5f, z), new Vector3(x1 - x0, h, thick), m);
    }

    // wall across the level (along X) with a doorway in the middle
    static void GapWall(string name, float z, float x0, float x1, float gapHalf, float h, float thick, Material m, float baseY = 0f)
    {
        WallAlongX(name + "L", z, x0, -gapHalf, h, thick, m, baseY);
        WallAlongX(name + "R", z, gapHalf, x1, h, thick, m, baseY);
    }

    static void StairsZ(string name, float x, float zStart, float dir, int steps, float rise, float run, float width, Material m)
    {
        for (int i = 0; i < steps; i++)
        {
            float top = rise * (i + 1);
            Box(name, new Vector3(x, top * 0.5f, zStart + dir * run * (i + 0.5f)), new Vector3(width, top, run), m);
        }
    }

    static void Container(float x, float z, float yaw, int colorIdx, float baseY = 0f)
    {
        Box("Container", new Vector3(x, baseY + 1.35f, z), new Vector3(2.4f, 2.7f, 6f), mContainers[colorIdx % mContainers.Length], new Vector3(0f, yaw, 0f));
    }

    static void LowWall(float x, float z, float yaw, float len, float baseY = 0f)
    {
        Box("LowWall", new Vector3(x, baseY + 0.65f, z), new Vector3(len, 1.3f, 0.5f), mConcrete, new Vector3(0f, yaw, 0f));
    }

    static void Crates(float x, float z, float size, int stack, float baseY = 0f)
    {
        for (int i = 0; i < stack; i++)
            Box("Crate", new Vector3(x, baseY + size * (i + 0.5f), z), new Vector3(size, size, size), mCrate, new Vector3(0f, 12f * i + x * 3f, 0f));
    }

    static void Planter(float x, float z, float yaw, float len)
    {
        Box("Planter", new Vector3(x, 0.45f, z), new Vector3(len, 0.9f, 1.5f), mConcrete, new Vector3(0f, yaw, 0f));
        Deco(PrimitiveType.Cube, "Shrub", new Vector3(x, 1.0f, z), new Vector3(len - 0.3f, 0.5f, 1.2f), new Vector3(0f, yaw, 0f), mPlanter);
    }

    static void Car(float x, float z, float yaw, int idx) { carSpecs.Add(new[] { x, z, yaw, idx }); }

    static void LightStrips(float x, float y, float z0, float z1, float step, float len)
    {
        for (float z = z0; z <= z1; z += step)
            Deco(PrimitiveType.Cube, "Strip", new Vector3(x, y, z), new Vector3(0.12f, 0.16f, len), Vector3.zero, mWhite);
    }

    // ================================================================== zone geometry
    // ---- 1. loading yard
    static void BuildYard()
    {
        FloorRect("YardFloor", -17f, 17f, -13f, 35f, mAsphalt);
        WallAlongZ("YardW", -16.5f, -13f, 35f, 7f, 1f, mWall);
        WallAlongZ("YardE", 16.5f, -13f, 35f, 7f, 1f, mWall);
        WallAlongX("YardS", -13f, -17f, 17f, 7f, 1f, mWall);
        GapWall("YardN", 34.5f, -17f, 17f, 4f, 7f, 1f, mWall);

        Container(-10f, 8f, 0f, 0);
        Container(10f, 12f, 0f, 1);
        Container(-3f, 20f, 90f, 2);
        Container(6f, 26f, 90f, 3);
        Container(-12f, 26f, 0f, 1);
        Container(12f, -2f, 90f, 0);
        Container(-11f, -4f, 0f, 3);

        LowWall(0f, 14f, 0f, 5f);
        LowWall(-7f, 15f, 35f, 4.5f);
        LowWall(9f, 20f, -30f, 4.5f);
        LowWall(0f, 30f, 0f, 6f);

        Crates(-5f, 4f, 1.6f, 2);
        Crates(4f, 6f, 1.5f, 1);
        Crates(14f, 8f, 1.6f, 2);
        Crates(-14f, 16f, 1.5f, 2);
        Crates(14f, 31f, 1.5f, 1);
        Crates(-15f, 32f, 1.6f, 2);

        // gate frame
        Box("GatePostL", new Vector3(-4.5f, 3f, 34.5f), new Vector3(0.8f, 6f, 1.2f), mMetal);
        Box("GatePostR", new Vector3(4.5f, 3f, 34.5f), new Vector3(0.8f, 6f, 1.2f), mMetal);
        Box("GateTop", new Vector3(0f, 6.1f, 34.5f), new Vector3(10f, 0.8f, 1.2f), mMetal);
        Deco(PrimitiveType.Cube, "GateSign", new Vector3(0f, 6.1f, 33.85f), new Vector3(6f, 0.3f, 0.05f), Vector3.zero, mAccent);
        LightStrips(-16f, 4.8f, 0f, 30f, 10f, 2.5f);
        LightStrips(16f, 4.8f, 0f, 30f, 10f, 2.5f);
    }

    // ---- corridors between arenas
    static void BuildCorridor(float z0, float z1, string name)
    {
        FloorRect(name + "Floor", -4.5f, 4.5f, z0 - 0.5f, z1 + 0.5f, mAsphalt);
        WallAlongZ(name + "W", -4.5f, z0 - 1f, z1 + 1f, 7f, 1f, mWall);
        WallAlongZ(name + "E", 4.5f, z0 - 1f, z1 + 1f, 7f, 1f, mWall);
        float mid = (z0 + z1) * 0.5f;
        Crates(-3.0f, mid - 4f, 1.5f, 2);
        Crates(3.1f, mid + 3f, 1.6f, 1);
        Box("Dumpster", new Vector3(-3.0f, 0.75f, mid + 6.5f), new Vector3(1.8f, 1.5f, 3f), mContainers[2]);
        LightStrips(-4.0f, 3.4f, z0 + 3f, z1 - 2f, 6f, 2f);
        LightStrips(4.0f, 3.4f, z0 + 3f, z1 - 2f, 6f, 2f);
    }

    // ---- 2. city plaza
    static void BuildPlaza()
    {
        FloorRect("PlazaFloor", -31f, 31f, 56f, 117f, mPaving);
        WallAlongZ("PlazaW", -30.5f, 56f, 117f, 8f, 1f, mWall);
        WallAlongZ("PlazaE", 30.5f, 56f, 117f, 8f, 1f, mWall);
        GapWall("PlazaS", 56.5f, -31f, 31f, 4f, 8f, 1f, mWall);
        GapWall("PlazaN", 116.5f, -31f, 31f, 4f, 8f, 1f, mWall);

        // fountain
        Round("Fountain", new Vector3(0f, 0.5f, 86f), 3.6f, 1f, mConcrete);
        Deco(PrimitiveType.Cylinder, "Water", new Vector3(0f, 0.97f, 86f), new Vector3(6.2f, 0.02f, 6.2f), Vector3.zero, mWater);
        Deco(PrimitiveType.Cylinder, "Spout", new Vector3(0f, 1.8f, 86f), new Vector3(0.6f, 0.9f, 0.6f), Vector3.zero, mConcrete);

        Planter(-9f, 70f, 0f, 4f);
        Planter(9f, 70f, 0f, 4f);
        Planter(-23f, 64f, 90f, 5f);
        Planter(23f, 64f, 90f, 5f);
        Planter(-16f, 111f, 0f, 5f);
        Planter(16f, 111f, 0f, 5f);
        Planter(-6f, 98f, 20f, 3.5f);
        Planter(6f, 99f, -20f, 3.5f);

        Car(-15f, 72f, 0f, 0);
        Car(14f, 74f, 90f, 1);
        Car(-8f, 92f, 20f, 2);
        Car(10f, 94f, -15f, 3);
        Car(-18f, 100f, 90f, 4);
        Car(17f, 104f, 0f, 2);

        // stage with steps
        Box("Stage", new Vector3(0f, 0.5f, 108f), new Vector3(16f, 1f, 8f), mConcrete);
        StairsZ("StageStep", 0f, 100.4f, 1f, 4, 0.25f, 0.9f, 6f, mConcrete);
        Box("StageBack", new Vector3(0f, 3.5f, 112.6f), new Vector3(16f, 7f, 0.6f), mWall);
        Deco(PrimitiveType.Cube, "StageSign", new Vector3(0f, 5.5f, 112.25f), new Vector3(10f, 1.2f, 0.1f), Vector3.zero, mYellow);

        // west balcony (snipers) - a solid block with a rail, reached by stairs from the plaza
        Box("BalconyW", new Vector3(-26.5f, 1.8f, 86f), new Vector3(7f, 3.6f, 20f), mWall);
        Box("RailW", new Vector3(-23.2f, 4.0f, 86f), new Vector3(0.3f, 0.8f, 20f), mMetal);
        StairsZ("BalconyStepW", -26.5f, 69.6f, 1f, 14, 0.25f, 0.46f, 3f, mConcrete);
        // east balcony
        Box("BalconyE", new Vector3(26.5f, 1.8f, 98f), new Vector3(7f, 3.6f, 20f), mWall);
        Box("RailE", new Vector3(23.2f, 4.0f, 98f), new Vector3(0.3f, 0.8f, 20f), mMetal);
        StairsZ("BalconyStepE", 26.5f, 114.4f, -1f, 14, 0.25f, 0.46f, 3f, mConcrete);

        // street lamps (visual)
        foreach (float lx in new[] { -20f, 20f })
            foreach (float lz in new[] { 62f, 80f, 110f })
            {
                Deco(PrimitiveType.Cylinder, "Pole", new Vector3(lx, 3f, lz), new Vector3(0.18f, 3f, 0.18f), Vector3.zero, mMetal);
                Deco(PrimitiveType.Cube, "Lamp", new Vector3(lx, 6.1f, lz), new Vector3(0.7f, 0.15f, 0.35f), Vector3.zero, mWhite);
            }
        Box("GatePostL", new Vector3(-5f, 3.5f, 56.5f), new Vector3(0.8f, 7f, 1.2f), mMetal);
        Box("GatePostR", new Vector3(5f, 3.5f, 56.5f), new Vector3(0.8f, 7f, 1.2f), mMetal);
        Box("GatePostL2", new Vector3(-5f, 3.5f, 116.5f), new Vector3(0.8f, 7f, 1.2f), mMetal);
        Box("GatePostR2", new Vector3(5f, 3.5f, 116.5f), new Vector3(0.8f, 7f, 1.2f), mMetal);
    }

    // ---- 3. parking garage
    static void BuildGarage()
    {
        FloorRect("GarageFloor", -25f, 25f, 136f, 193f, mGarage);
        WallAlongZ("GarageW", -24.5f, 136f, 193f, 6.2f, 1f, mWall);
        WallAlongZ("GarageE", 24.5f, 136f, 193f, 6.2f, 1f, mWall);
        GapWall("GarageS", 136.5f, -25f, 25f, 4f, 6.2f, 1f, mWall);
        GapWall("GarageN", 192.5f, -25f, 25f, 4f, 6.2f, 1f, mWall);
        Box("GarageCeiling", new Vector3(0f, 5.8f, 164.5f), new Vector3(50f, 0.8f, 57f), mConcrete);

        foreach (float px in new[] { -16f, -8f, 8f, 16f })
            foreach (float pz in new[] { 146f, 158f, 170f, 182f })
                Box("Pillar", new Vector3(px, 2.7f, pz), new Vector3(1.2f, 5.4f, 1.2f), mConcrete);
        // yellow safety bands on the pillars
        foreach (float px in new[] { -16f, -8f, 8f, 16f })
            foreach (float pz in new[] { 146f, 158f, 170f, 182f })
                Deco(PrimitiveType.Cube, "Band", new Vector3(px, 1.0f, pz), new Vector3(1.24f, 0.35f, 1.24f), Vector3.zero, mAccent);

        // raised ramps for snipers in the back corners
        Box("RampNW", new Vector3(-20.75f, 0.75f, 184f), new Vector3(6.5f, 1.5f, 12f), mConcrete);
        Box("RampNE", new Vector3(20.75f, 0.75f, 184f), new Vector3(6.5f, 1.5f, 12f), mConcrete);
        StairsZ("RampStepW", -20.75f, 172f, 1f, 6, 0.25f, 1f, 3.5f, mConcrete);
        StairsZ("RampStepE", 20.75f, 172f, 1f, 6, 0.25f, 1f, 3.5f, mConcrete);
        Box("RampRailW", new Vector3(-17.7f, 1.9f, 184f), new Vector3(0.3f, 0.8f, 12f), mMetal);
        Box("RampRailE", new Vector3(17.7f, 1.9f, 184f), new Vector3(0.3f, 0.8f, 12f), mMetal);

        Car(-12f, 152f, 0f, 1);
        Car(-12f, 164f, 0f, 3);
        Car(12f, 152f, 0f, 0);
        Car(12f, 172f, 0f, 2);
        Car(-20.5f, 148f, 0f, 4);
        Car(20.5f, 160f, 0f, 3);
        Car(3f, 164f, 90f, 1);
        Car(-20.5f, 166f, 0f, 2);

        Crates(0f, 150f, 1.5f, 1);
        Crates(-4f, 178f, 1.6f, 2);

        // ceiling light strips + exit signs
        foreach (float sx in new[] { -16f, -8f, 0f, 8f, 16f })
            for (float sz = 145f; sz <= 190f; sz += 15f)
                Deco(PrimitiveType.Cube, "CeilStrip", new Vector3(sx, 5.3f, sz), new Vector3(0.3f, 0.1f, 8f), Vector3.zero, mWhite);
        Deco(PrimitiveType.Cube, "ExitSign", new Vector3(0f, 4.4f, 192.0f), new Vector3(1.6f, 0.45f, 0.1f), Vector3.zero, mGreen);
        Deco(PrimitiveType.Cube, "EntrySign", new Vector3(0f, 4.4f, 137.0f), new Vector3(1.6f, 0.45f, 0.1f), Vector3.zero, mRed);

        foreach (float lz in new[] { 150f, 165f, 180f })
        {
            var lg = new GameObject("GarageLight");
            lg.transform.SetParent(dyn, false);
            lg.transform.position = new Vector3(0f, 4.8f, lz);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.range = 22f; l.intensity = 1.7f;
            l.color = new Color(1f, 0.88f, 0.7f); l.shadows = LightShadows.None;
        }
        Box("GatePostL", new Vector3(-5f, 3f, 136.5f), new Vector3(0.8f, 6f, 1.2f), mMetal);
        Box("GatePostR", new Vector3(5f, 3f, 136.5f), new Vector3(0.8f, 6f, 1.2f), mMetal);
        Box("GatePostL2", new Vector3(-5f, 3f, 192.5f), new Vector3(0.8f, 6f, 1.2f), mMetal);
        Box("GatePostR2", new Vector3(5f, 3f, 192.5f), new Vector3(0.8f, 6f, 1.2f), mMetal);
    }

    // ---- stairwell up to the roof
    static void BuildStairwell()
    {
        FloorRect("StairFloor", -4.5f, 4.5f, 192f, 205f, mAsphalt);
        WallAlongZ("StairW", -4.5f, 192f, 223.2f, 14f, 1f, mWall);
        WallAlongZ("StairE", 4.5f, 192f, 223.2f, 14f, 1f, mWall);
        StairsZ("Stair", 0f, 204f, 1f, 24, 0.25f, 0.8f, 8f, mConcrete);
        Crates(-3f, 199f, 1.5f, 1);
        LightStrips(-4.0f, 3.4f, 196f, 204f, 6f, 2f);
        LightStrips(4.0f, 3.4f, 196f, 204f, 6f, 2f);
        for (int i = 3; i < 24; i += 5)
        {
            float y = 0.25f * (i + 1) + 2.4f;
            float z = 204f + 0.8f * (i + 0.5f);
            Deco(PrimitiveType.Cube, "StairLight", new Vector3(-4.0f, y, z), new Vector3(0.12f, 0.16f, 1.6f), Vector3.zero, mWhite);
            Deco(PrimitiveType.Cube, "StairLight", new Vector3(4.0f, y, z), new Vector3(0.12f, 0.16f, 1.6f), Vector3.zero, mWhite);
        }
    }

    // ---- 4. rooftop
    static void BuildRoof()
    {
        const float top = 6f;
        Box("RoofBody", new Vector3(0f, top * 0.5f, 256.6f), new Vector3(44f, top, 66.8f), mRoof);
        // parapet
        WallAlongZ("ParapetW", -22.3f, 223f, 291f, 1.4f, 0.6f, mConcrete, top);
        WallAlongZ("ParapetE", 22.3f, 223f, 291f, 1.4f, 0.6f, mConcrete, top);
        WallAlongX("ParapetN", 290.7f, -22.6f, 22.6f, 1.4f, 0.6f, mConcrete, top);
        GapWall("ParapetS", 223.0f, -22.6f, 22.6f, 4f, 1.4f, 0.6f, mConcrete, top);

        // machinery and cover
        Box("HVAC1", new Vector3(-12f, top + 1f, 248f), new Vector3(5f, 2f, 3f), mMetal);
        Box("HVAC2", new Vector3(12f, top + 1f, 254f), new Vector3(5f, 2f, 3f), mMetal);
        Box("HVAC3", new Vector3(-14f, top + 1.1f, 272f), new Vector3(6f, 2.2f, 3f), mMetal);
        Box("HVAC4", new Vector3(14f, top + 1f, 270f), new Vector3(4f, 2f, 4f), mMetal);
        Box("Shack", new Vector3(18f, top + 2f, 236f), new Vector3(6f, 4f, 6f), mWall);
        Box("ShackDoor", new Vector3(14.95f, top + 1.1f, 236f), new Vector3(0.1f, 2.2f, 1.2f), mMetal);
        Round("WaterTank", new Vector3(-17f, top + 3f, 284f), 2.3f, 6f, mMetal);
        Crates(-6f, 238f, 1.6f, 2, top);
        Crates(7f, 243f, 1.5f, 1, top);
        Crates(-2f, 258f, 1.5f, 2, top);
        Crates(5f, 280f, 1.6f, 1, top);
        LowWall(0f, 250f, 0f, 5f, top);
        LowWall(-8f, 262f, 40f, 4.5f, top);
        LowWall(9f, 264f, -40f, 4.5f, top);

        // helipad
        Deco(PrimitiveType.Cylinder, "PadRing", new Vector3(0f, top + 0.03f, 278f), new Vector3(17f, 0.02f, 17f), Vector3.zero, mYellow);
        Deco(PrimitiveType.Cylinder, "Pad", new Vector3(0f, top + 0.05f, 278f), new Vector3(15f, 0.02f, 15f), Vector3.zero, mAsphalt);
        Deco(PrimitiveType.Cube, "HBarL", new Vector3(-2f, top + 0.08f, 278f), new Vector3(0.7f, 0.02f, 6f), Vector3.zero, mWhite);
        Deco(PrimitiveType.Cube, "HBarR", new Vector3(2f, top + 0.08f, 278f), new Vector3(0.7f, 0.02f, 6f), Vector3.zero, mWhite);
        Deco(PrimitiveType.Cube, "HBarM", new Vector3(0f, top + 0.08f, 278f), new Vector3(4f, 0.02f, 0.7f), Vector3.zero, mWhite);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            Deco(PrimitiveType.Cube, "PadLight", new Vector3(Mathf.Sin(a) * 8.3f, top + 0.12f, 278f + Mathf.Cos(a) * 8.3f), new Vector3(0.4f, 0.2f, 0.4f), Vector3.zero, mRed);
        }
        LightStrips(-21.8f, top + 1.0f, 230f, 286f, 14f, 1.4f);
        LightStrips(21.8f, top + 1.0f, 230f, 286f, 14f, 1.4f);

        // extraction beacon: only switched on once the boss is down
        Beacon = new GameObject("Beacon");
        Beacon.transform.SetParent(dyn, false);
        Beacon.transform.position = new Vector3(0f, top, 278f);
        Deco(PrimitiveType.Cube, "Column", new Vector3(0f, 22f, 0f), new Vector3(0.7f, 44f, 0.7f), Vector3.zero, mGreen, Beacon.transform);
        Deco(PrimitiveType.Cylinder, "Ring", new Vector3(0f, 0.2f, 0f), new Vector3(11f, 0.03f, 11f), Vector3.zero, mGreen, Beacon.transform);
        ExtractBounds = new Bounds(new Vector3(0f, top + 2f, 278f), new Vector3(12f, 6f, 12f));
    }

    // ---- far skyline so the level reads as a real city (unlit, lit windows, lost in the fog)
    static void BuildSkyline()
    {
        var rng = new System.Random(11);
        var texs = new[] { ProcTex.Windows(128, 1), ProcTex.Windows(128, 2), ProcTex.Windows(128, 3) };
        var sky = new GameObject("Skyline").transform;
        sky.SetParent(root, false);
        for (float z = -50f; z <= 345f; z += 17f)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (50f + (float)rng.NextDouble() * 40f);
                float w = 14f + (float)rng.NextDouble() * 10f, d = 14f + (float)rng.NextDouble() * 10f, h = 35f + (float)rng.NextDouble() * 70f;
                var m = GameMaterials.UnlitTex(texs[rng.Next(texs.Length)], w / 7f, h / 7f);
                Deco(PrimitiveType.Cube, "Tower", new Vector3(x, h * 0.5f, z), new Vector3(w, h, d), Vector3.zero, m, sky);
            }
        }
        for (float x = -70f; x <= 70f; x += 20f)
        {
            foreach (float z in new[] { -60f, 360f })
            {
                float h = 40f + (float)rng.NextDouble() * 60f;
                var m = GameMaterials.UnlitTex(texs[rng.Next(texs.Length)], 3f, h / 7f);
                Deco(PrimitiveType.Cube, "Tower", new Vector3(x, h * 0.5f, z), new Vector3(18f, h, 18f), Vector3.zero, m, sky);
            }
        }
        // ground far below the level so there is no void
        Deco(PrimitiveType.Cube, "FarGround", new Vector3(0f, -1.05f, 150f), new Vector3(500f, 2f, 700f), Vector3.zero, mAsphalt, sky);
    }

    // ================================================================== cars (after static batching)
    static void PlaceCars()
    {
        var carRoot = new GameObject("Cars").transform;
        foreach (var s in carSpecs)
        {
            float x = s[0], z = s[1], yaw = s[2];
            int idx = (int)s[3];
            var go = new GameObject("Car");
            go.transform.SetParent(carRoot, false);
            go.transform.position = new Vector3(x, 0f, z);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 size = new Vector3(1.9f, 1.5f, 4.4f);
            Vector3 modelSize;
            Transform model = null;
            try { model = AssetLibrary.PlaceCar(carRoot, idx, 4.4f, out modelSize); }
            catch (System.Exception) { model = null; modelSize = size; }
            if (model != null)
            {
                model.position = new Vector3(x, 0f, z);
                model.rotation = Quaternion.Euler(0f, yaw, 0f);
                size = new Vector3(Mathf.Max(1.6f, modelSize.x * 0.95f), Mathf.Max(1.2f, modelSize.y), modelSize.z * 0.97f);
            }
            else
            {
                var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(body.GetComponent<Collider>());
                body.transform.SetParent(go.transform, false);
                body.transform.localPosition = new Vector3(0f, 0.55f, 0f);
                body.transform.localScale = new Vector3(1.9f, 0.75f, 4.4f);
                body.GetComponent<Renderer>().sharedMaterial = mCars[idx % mCars.Length];
                var cab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(cab.GetComponent<Collider>());
                cab.transform.SetParent(go.transform, false);
                cab.transform.localPosition = new Vector3(0f, 1.2f, -0.2f);
                cab.transform.localScale = new Vector3(1.7f, 0.65f, 2.3f);
                cab.GetComponent<Renderer>().sharedMaterial = mGlass;
            }
            var bc = go.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, size.y * 0.5f, 0f);
            bc.size = size;
        }
    }

    // ================================================================== downloaded city dressing (visual only)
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
                RoadRect(city, roadPrefab, scale, tile, -16f, 16f, -12f, 36f);
                RoadRect(city, roadPrefab, scale, tile, -4f, 4f, 36f, 57f);
                RoadRect(city, roadPrefab, scale, tile, -30f, 30f, 57f, 117f);
                RoadRect(city, roadPrefab, scale, tile, -4f, 4f, 117f, 137f);
            }

            if (buildings.Count > 0)
            {
                var rng = new System.Random(7);
                // each flank: x edge of the arena wall, z range
                float[][] flanks =
                {
                    new[] { 17f, -13f, 35f }, new[] { 5f, 35f, 56f }, new[] { 31f, 56f, 117f },
                    new[] { 5f, 117f, 137f }, new[] { 25f, 136f, 193f }, new[] { 5f, 192f, 223f }, new[] { 23.5f, 223f, 291f }
                };
                foreach (var f in flanks)
                {
                    FlankRow(city, buildings, rng, scale, -1f, f[0], f[1], f[2]);
                    FlankRow(city, buildings, rng, scale, 1f, f[0], f[1], f[2]);
                }
                EndRow(city, buildings, rng, scale, -13.6f, -1f, -17f, 17f);
                EndRow(city, buildings, rng, scale, 291.6f, 1f, -23f, 23f);
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("City dressing skipped: " + e.Message);
        }
    }

    static void RoadRect(Transform city, GameObject prefab, float scale, float tile, float x0, float x1, float z0, float z1)
    {
        int ix0 = Mathf.FloorToInt(x0 / tile), ix1 = Mathf.CeilToInt(x1 / tile);
        int iz0 = Mathf.FloorToInt(z0 / tile), iz1 = Mathf.CeilToInt(z1 / tile);
        for (int ix = ix0; ix < ix1; ix++)
            for (int iz = iz0; iz < iz1; iz++)
            {
                var t = AssetLibrary.Place(prefab, city, scale, false);
                t.position = new Vector3((ix + 0.5f) * tile, 0.02f, (iz + 0.5f) * tile);
                t.rotation = Quaternion.Euler(0f, RoadsAlongX ? 90f : 0f, 0f);
            }
    }

    // buildings lined up behind an arena wall, facing the arena. side -1 = west (-X), +1 = east (+X)
    static void FlankRow(Transform city, List<GameObject> list, System.Random rng, float scale, float side, float edge, float from, float to)
    {
        float cursor = from;
        int guard = 0, misses = 0;
        while (cursor < to && guard++ < 40)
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
            float off = edge + 0.4f + depth * 0.5f;
            b.position = new Vector3(side * off, 0f, along);
            b.rotation = Quaternion.Euler(0f, side < 0f ? 90f : -90f, 0f);
            cursor += width + 1f;
        }
    }

    // buildings across the far ends. dirSign +1 faces -Z (north end), -1 faces +Z (south end)
    static void EndRow(Transform city, List<GameObject> list, System.Random rng, float scale, float zEdge, float dirSign, float from, float to)
    {
        float cursor = from;
        int guard = 0, misses = 0;
        while (cursor < to && guard++ < 20)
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
            b.position = new Vector3(along, 0f, zEdge + dirSign * depth * 0.5f);
            b.rotation = dirSign > 0f ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            cursor += width + 1f;
        }
    }

    // ================================================================== navmesh
    static void BakeNavMesh()
    {
        try
        {
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.4f;
            settings.agentHeight = 1.9f;
            settings.agentClimb = 0.45f;
            settings.agentSlope = 45f;
            settings.minRegionArea = 2f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.2f;
            var bounds = new Bounds(new Vector3(0f, 10f, 140f), new Vector3(80f, 40f, 320f));
            var sources = new List<NavMeshBuildSource>();
            var markups = new List<NavMeshBuildMarkup>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data != null) NavMesh.AddNavMeshData(data);
            else Debug.LogWarning("Navmesh bake returned no data: enemies will stand still.");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Navmesh bake failed: " + e.Message);
        }
    }

    // ================================================================== gates, zones, waves
    // A laser gate: a trigger-free blocker with glowing bars. Created closed or open by the caller.
    static GameObject MakeGate(string name, Vector3 center, float width, float height, bool alongX, bool active)
    {
        var g = new GameObject(name);
        g.layer = 9;
        g.transform.SetParent(dyn, false);
        g.transform.position = center;
        var bc = g.AddComponent<BoxCollider>();
        bc.size = alongX ? new Vector3(width, height, 0.5f) : new Vector3(0.5f, height, width);
        int bars = Mathf.RoundToInt(width / 0.7f) + 1;
        for (int i = 0; i < bars; i++)
        {
            float o = Mathf.Lerp(-width * 0.5f, width * 0.5f, i / (float)(bars - 1));
            Vector3 p = alongX ? new Vector3(o, 0f, 0f) : new Vector3(0f, 0f, o);
            Deco(PrimitiveType.Cube, "Bar", p, new Vector3(0.1f, height, 0.1f), Vector3.zero, mRed, g.transform);
        }
        foreach (float hy in new[] { -height * 0.5f + 0.6f, 0f, height * 0.5f - 0.6f })
        {
            Vector3 s = alongX ? new Vector3(width, 0.09f, 0.09f) : new Vector3(0.09f, 0.09f, width);
            Deco(PrimitiveType.Cube, "Beam", new Vector3(0f, hy, 0f), s, Vector3.zero, mRed, g.transform);
        }
        foreach (var r in g.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        g.SetActive(active);
        return g;
    }

    static void BuildZones()
    {
        Zones = new List<LevelZone>();
        const EnemyType G = EnemyType.Grunt, S = EnemyType.Shotgunner, N = EnemyType.Sniper, H = EnemyType.Heavy, B = EnemyType.Boss;

        // ---- A: loading yard
        var a = new LevelZone { Id = 0, Name = "LOADING YARD" };
        a.Trigger = new Bounds(new Vector3(0f, 2f, 22f), new Vector3(30f, 6f, 24f));
        a.CheckpointPos = new Vector3(0f, 0.05f, 6f);
        a.ClearPos = new Vector3(0f, 0.05f, 40.5f);
        a.HasReward = true; a.RewardPos = new Vector3(0f, 0f, 38f);
        a.ExitBarriers.Add(MakeGate("GateA_Exit", new Vector3(0f, 2.5f, 34.5f), 8f, 5f, true, true));
        a.Waves.Add(new Wave().Add(G, -7f, 0f, 22f).Add(G, 7f, 0f, 23f).Add(G, 0f, 0f, 31f));
        var aw2 = new Wave { Banner = "SECOND WAVE" };
        aw2.Add(G, -12f, 0f, 31f).Add(G, 12f, 0f, 31f).Add(G, -4f, 0f, 32f).Add(S, 4f, 0f, 32f);
        a.Waves.Add(aw2);
        Zones.Add(a);

        // ---- B: city plaza
        var b = new LevelZone { Id = 1, Name = "CITY PLAZA" };
        b.Trigger = new Bounds(new Vector3(0f, 3f, 62f), new Vector3(10f, 8f, 10f));
        b.CheckpointPos = new Vector3(0f, 0.05f, 60f);
        b.ClearPos = new Vector3(0f, 0.05f, 120.5f);
        b.HasReward = true; b.RewardPos = new Vector3(0f, 0f, 119f);
        b.LockBarriers.Add(MakeGate("GateB_Lock", new Vector3(0f, 2.5f, 56.5f), 8f, 5f, true, false));
        b.ExitBarriers.Add(MakeGate("GateB_Exit", new Vector3(0f, 2.5f, 116.5f), 8f, 5f, true, true));
        b.Waves.Add(new Wave().Add(G, -12f, 0f, 80f).Add(G, 12f, 0f, 84f).Add(G, -5f, 0f, 96f).Add(G, 6f, 0f, 98f).Add(N, -27f, 3.65f, 86f));
        var bw2 = new Wave { Banner = "FLANKERS INBOUND" };
        bw2.Add(S, -20f, 0f, 100f).Add(S, 20f, 0f, 100f).Add(G, -4f, 1.05f, 108f).Add(G, 4f, 1.05f, 108f).Add(G, 0f, 0f, 112f);
        b.Waves.Add(bw2);
        var bw3 = new Wave { Banner = "HEAVY ARMOR" };
        bw3.Add(H, 0f, 1.05f, 109f).Add(N, 27f, 3.65f, 98f).Add(G, -14f, 0f, 106f).Add(G, 14f, 0f, 108f).Add(G, 0f, 0f, 100f);
        b.Waves.Add(bw3);
        Zones.Add(b);

        // ---- C: parking garage
        var c = new LevelZone { Id = 2, Name = "PARKING GARAGE" };
        c.Trigger = new Bounds(new Vector3(0f, 2.5f, 142f), new Vector3(10f, 6f, 10f));
        c.CheckpointPos = new Vector3(0f, 0.05f, 140f);
        c.ClearPos = new Vector3(0f, 0.05f, 196.5f);
        c.HasReward = true; c.RewardPos = new Vector3(0f, 0f, 195f);
        c.LockBarriers.Add(MakeGate("GateC_Lock", new Vector3(0f, 2.5f, 136.5f), 8f, 5f, true, false));
        c.ExitBarriers.Add(MakeGate("GateC_Exit", new Vector3(0f, 2.5f, 192.5f), 8f, 5f, true, true));
        c.Waves.Add(new Wave().Add(S, -18f, 0f, 160f).Add(S, 18f, 0f, 160f).Add(S, 0f, 0f, 172f).Add(G, -12f, 0f, 178f).Add(G, 12f, 0f, 178f));
        var cw2 = new Wave { Banner = "SNIPERS ON THE RAMPS" };
        cw2.Add(N, -20.75f, 1.55f, 184f).Add(N, 20.75f, 1.55f, 184f).Add(G, -12f, 0f, 188f).Add(G, -5f, 0f, 188f).Add(G, 5f, 0f, 188f).Add(G, 12f, 0f, 188f);
        c.Waves.Add(cw2);
        var cw3 = new Wave { Banner = "HEAVY ASSAULT" };
        cw3.Add(H, -8f, 0f, 187f).Add(H, 8f, 0f, 187f).Add(S, -22f, 0f, 154f).Add(S, 22f, 0f, 154f);
        c.Waves.Add(cw3);
        Zones.Add(c);

        // ---- D: rooftop boss
        var d = new LevelZone { Id = 3, Name = "THE WARDEN", IsFinal = true, Objective = "TAKE DOWN THE WARDEN" };
        d.Trigger = new Bounds(new Vector3(0f, 8.5f, 232f), new Vector3(30f, 6f, 14f));
        d.CheckpointPos = new Vector3(0f, 6.05f, 229f);
        d.ClearPos = new Vector3(0f, 6.05f, 229f);
        d.LockBarriers.Add(MakeGate("GateD_Lock", new Vector3(0f, 8.5f, 224.0f), 8f, 5f, true, false));
        d.Waves.Add(new Wave().Add(B, 0f, 6.05f, 268f).Add(G, -12f, 6.05f, 262f).Add(G, 12f, 6.05f, 262f));
        d.Summons.Add(new SpawnDef(G, new Vector3(-19f, 6.05f, 250f)));
        d.Summons.Add(new SpawnDef(G, new Vector3(19f, 6.05f, 250f)));
        d.Summons.Add(new SpawnDef(G, new Vector3(-19f, 6.05f, 278f)));
        d.Summons.Add(new SpawnDef(S, new Vector3(19f, 6.05f, 278f)));
        d.Summons.Add(new SpawnDef(S, new Vector3(0f, 6.05f, 286f)));
        Zones.Add(d);
    }

    // ================================================================== pickups placed in the level
    public static void SpawnPickups()
    {
        Pickup.Create(PickupType.Ammo, new Vector3(-13f, 0f, -9f));
        Pickup.Create(PickupType.Health, new Vector3(0f, 0f, 46f));
        Pickup.Create(PickupType.Ammo, new Vector3(-2f, 0f, 50f));
        Pickup.Create(PickupType.Ammo, new Vector3(-20f, 0f, 64f));
        Pickup.Create(PickupType.Ammo, new Vector3(20f, 0f, 64f));
        Pickup.Create(PickupType.Health, new Vector3(0f, 0f, 126f));
        Pickup.Create(PickupType.Ammo, new Vector3(2f, 0f, 130f));
        Pickup.Create(PickupType.Ammo, new Vector3(-22f, 0f, 142f));
        Pickup.Create(PickupType.Health, new Vector3(22f, 0f, 142f));
        Pickup.Create(PickupType.Health, new Vector3(0f, 0f, 198f));
        Pickup.Create(PickupType.Ammo, new Vector3(2.5f, 0f, 196f));
        Pickup.Create(PickupType.Health, new Vector3(-3f, 6f, 228f));
        Pickup.Create(PickupType.Ammo, new Vector3(3f, 6f, 229f));
    }
}
