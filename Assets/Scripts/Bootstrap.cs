using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Entry point. Runs automatically after the (empty) scene loads and builds the entire game in code.
public static class Bootstrap
{
    static bool built;
    static ColorAdjustments adj;
    static Vignette vig;
    static Bloom bloom;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        if (built) return;
        built = true;

        Application.targetFrameRate = 60;
        QualitySettings.vSyncCount = 0;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;

        SetupLighting();
        LevelBuilder.Build();

        var ui = new GameObject("TouchControls").AddComponent<TouchControls>();

        // player
        var pGo = new GameObject("Player");
        pGo.layer = 2; // Ignore Raycast, so shots never hit the player
        pGo.transform.position = LevelBuilder.SpawnPos;
        var cc = pGo.AddComponent<CharacterController>();
        cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0f, 0.9f, 0f);
        cc.stepOffset = 0.4f; cc.slopeLimit = 50f; cc.skinWidth = 0.05f;

        var camRoot = new GameObject("CameraRoot").transform;
        camRoot.SetParent(pGo.transform, false);
        camRoot.localPosition = new Vector3(0f, 1.62f, 0f);

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(camRoot, false);
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 72f; cam.nearClipPlane = 0.03f; cam.farClipPlane = 280f;
        cam.clearFlags = CameraClearFlags.Skybox;
        camGo.AddComponent<AudioListener>();
        var camData = camGo.GetComponent<UniversalAdditionalCameraData>();
        if (camData == null) camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;

        var player = pGo.AddComponent<PlayerController>();
        player.Init(cc, camRoot, cam);

        SetupPostFx();

        var wGo = new GameObject("Weapon");
        wGo.transform.SetParent(camGo.transform, false);
        var weapon = wGo.AddComponent<WeaponController>();
        weapon.Init(player, cam);

        var de = new GameObject("DeadEye").AddComponent<DeadEye>();
        de.Init(player, weapon);

        GameManager.Create(player, weapon, LevelBuilder.Zones, LevelBuilder.SpawnPos, LevelBuilder.SpawnYaw,
            LevelBuilder.ExtractBounds, LevelBuilder.Beacon, LevelBuilder.SpawnPickups);
    }

    // golden-hour dusk: low warm sun, long shadows, orange haze
    static void SetupLighting()
    {
        var sunGo = new GameObject("Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.72f, 0.48f);
        sun.intensity = 1.55f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.9f;
        sunGo.transform.rotation = Quaternion.Euler(22f, -38f, 0f);
        RenderSettings.sun = sun;

        var sky = Resources.Load<Material>("Sky");
        if (sky != null) RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.42f, 0.50f, 0.74f);
        RenderSettings.ambientEquatorColor = new Color(0.52f, 0.42f, 0.40f);
        RenderSettings.ambientGroundColor = new Color(0.17f, 0.15f, 0.15f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.0085f;
        RenderSettings.fogColor = new Color(0.78f, 0.60f, 0.52f);
    }

    static void SetupPostFx()
    {
        var go = new GameObject("PostFX");
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();

        bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(1.0f);
        bloom.intensity.Override(0.6f);
        bloom.scatter.Override(0.7f);

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);

        adj = profile.Add<ColorAdjustments>(true);
        adj.postExposure.Override(0.1f);
        adj.contrast.Override(16f);
        adj.saturation.Override(18f);
        adj.colorFilter.Override(Color.white);

        vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.28f);
        vig.smoothness.Override(0.5f);

        vol.sharedProfile = profile;
    }

    // Dead Eye drains the colour towards sepia; idling in slowed time cools it towards blue.
    public static void ApplyLook(float deadEye, float slow)
    {
        if (adj == null) return;
        adj.saturation.value = Mathf.Lerp(18f, -72f, deadEye) - slow * 22f;
        Color c = Color.Lerp(Color.white, new Color(1f, 0.82f, 0.58f), deadEye);
        c = Color.Lerp(c, new Color(0.82f, 0.92f, 1f), slow * 0.7f);
        adj.colorFilter.value = c;
        vig.intensity.value = Mathf.Lerp(0.28f, 0.5f, Mathf.Max(deadEye, slow * 0.6f));
        bloom.intensity.value = Mathf.Lerp(0.6f, 1.0f, deadEye);
    }
}
