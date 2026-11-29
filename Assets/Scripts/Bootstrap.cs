using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Entry point. Runs automatically after the (empty) scene loads and builds the entire game in code.
public static class Bootstrap
{
    static bool built;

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
        cam.fieldOfView = 72f; cam.nearClipPlane = 0.03f; cam.farClipPlane = 140f;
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
        wGo.AddComponent<WeaponController>().Init(player, cam);
    }

    static void SetupLighting()
    {
        var sunGo = new GameObject("Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.95f, 0.84f);
        sun.intensity = 1.35f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.85f;
        sunGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
        RenderSettings.sun = sun;

        var sky = Resources.Load<Material>("Sky");
        if (sky != null) RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.68f, 0.88f);
        RenderSettings.ambientEquatorColor = new Color(0.50f, 0.50f, 0.48f);
        RenderSettings.ambientGroundColor = new Color(0.22f, 0.20f, 0.18f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.007f;
        RenderSettings.fogColor = new Color(0.72f, 0.80f, 0.90f);
    }

    static void SetupPostFx()
    {
        var go = new GameObject("PostFX");
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();

        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(1.0f);
        bloom.intensity.Override(0.5f);
        bloom.scatter.Override(0.65f);

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);

        var adj = profile.Add<ColorAdjustments>(true);
        adj.postExposure.Override(0.1f);
        adj.contrast.Override(14f);
        adj.saturation.Override(12f);

        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.26f);
        vig.smoothness.Override(0.5f);

        vol.sharedProfile = profile;
    }
}
