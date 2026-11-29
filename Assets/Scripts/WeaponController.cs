using UnityEngine;
using UnityEngine.Rendering;

// AK-style rifle: viewmodel + procedural animation (idle, walk bob, sprint pose,
// jump/land, look sway, recoil, reload), hitscan shooting, muzzle flash, tracers, impact sparks.
// The gun mesh is a downloaded model when the "guns" pack exists (see tools/asset_sources.txt),
// otherwise the original primitive rifle.
public class WeaponController : MonoBehaviour
{
    const int MagSize = 30;
    const float Rpm = 600f;
    const float Damage = 34f;
    const float ReloadDuration = 2.4f;
    const int RayMask = ~(1 << 2);

    PlayerController player;
    Camera cam;
    Transform camT, gun, magHolder, leftArm, muzzleTip, flashQuad;
    Light flashLight;
    AudioSource audioSrc;
    AudioClip shotClip, clickA, clickB, tickClip, dryClip;
    ParticleSystem sparks;
    LineRenderer[] tracers;
    float[] tracerTimer;
    int tracerIdx;

    int ammo = MagSize, reserve = 150;
    float nextFire, reloadT, flashT, bloom, bobT, sprintBlend, wallPull, landDip, dryTimer;
    bool reloading, rl1, rl2, rl3;
    Vector3 kickPos, kickRot, swayRot, magBasePos;
    readonly Vector3 basePos = new Vector3(0.15f, -0.17f, 0.34f);

    // ------------------------------------------------------------------ setup
    public void Init(PlayerController p, Camera c)
    {
        player = p; cam = c; camT = c.transform;
        audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.spatialBlend = 0f; audioSrc.playOnAwake = false; audioSrc.volume = 0.8f;
        shotClip = ProcAudio.Shot();
        clickA = ProcAudio.Click(900f);
        clickB = ProcAudio.Click(620f);
        dryClip = ProcAudio.Click(1400f);
        tickClip = ProcAudio.Tick();
        BuildViewmodel();
        BuildEffects();
        UpdateHud();
    }

    Transform Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        var g = GameObject.CreatePrimitive(type);
        g.name = name;
        Destroy(g.GetComponent<Collider>());
        var t = g.transform;
        t.SetParent(parent, false);
        t.localPosition = pos; t.localEulerAngles = euler; t.localScale = scale;
        var r = g.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return t;
    }

    void Limb(Transform parent, Vector3 a, Vector3 b, float radius, Material mat)
    {
        var t = Part(PrimitiveType.Capsule, "Limb", parent, (a + b) * 0.5f, Vector3.zero,
                     new Vector3(radius * 2f, (b - a).magnitude * 0.5f, radius * 2f), mat);
        t.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
    }

    void BuildViewmodel()
    {
        var steel = GameMaterials.Lit(new Color(0.14f, 0.14f, 0.15f), 0.5f, 0.8f);
        var wood = GameMaterials.Lit(new Color(0.42f, 0.22f, 0.10f), 0.45f, 0f);
        var poly = GameMaterials.Lit(new Color(0.07f, 0.07f, 0.08f), 0.3f, 0f);
        var sleeve = GameMaterials.Lit(new Color(0.18f, 0.24f, 0.16f), 0.1f, 0f);
        var glove = GameMaterials.Lit(new Color(0.12f, 0.11f, 0.10f), 0.2f, 0f);

        gun = new GameObject("Gun").transform;
        gun.SetParent(transform, false);
        gun.localPosition = basePos;

        // downloaded gun model if available (the magazine can't be animated separately on a one-piece mesh,
        // so a model gun just dips and tilts during reload)
        Vector3 muzzleLocal = new Vector3(0f, 0.012f, 0.83f);
        bool modelGun = false;
        try { modelGun = AssetLibrary.TryGun(gun, out muzzleLocal); }
        catch (System.Exception e) { Debug.LogWarning("Gun model failed: " + e.Message); modelGun = false; }

        if (!modelGun)
        {
            muzzleLocal = new Vector3(0f, 0.012f, 0.83f);
            Part(PrimitiveType.Cube, "Receiver", gun, new Vector3(0f, 0f, 0.04f), Vector3.zero, new Vector3(0.048f, 0.07f, 0.34f), steel);
            Part(PrimitiveType.Cube, "TopCover", gun, new Vector3(0f, 0.04f, 0.06f), Vector3.zero, new Vector3(0.044f, 0.02f, 0.30f), steel);
            Part(PrimitiveType.Cube, "RearSight", gun, new Vector3(0f, 0.056f, 0.17f), Vector3.zero, new Vector3(0.03f, 0.014f, 0.04f), steel);
            Part(PrimitiveType.Cube, "HandguardLow", gun, new Vector3(0f, -0.006f, 0.31f), Vector3.zero, new Vector3(0.054f, 0.048f, 0.22f), wood);
            Part(PrimitiveType.Cube, "HandguardUp", gun, new Vector3(0f, 0.032f, 0.31f), Vector3.zero, new Vector3(0.046f, 0.026f, 0.22f), wood);
            Part(PrimitiveType.Cylinder, "GasTube", gun, new Vector3(0f, 0.058f, 0.36f), new Vector3(90f, 0f, 0f), new Vector3(0.022f, 0.15f, 0.022f), steel);
            Part(PrimitiveType.Cylinder, "Barrel", gun, new Vector3(0f, 0.012f, 0.6f), new Vector3(90f, 0f, 0f), new Vector3(0.013f, 0.2f, 0.013f), steel);
            Part(PrimitiveType.Cube, "FrontSight", gun, new Vector3(0f, 0.04f, 0.66f), Vector3.zero, new Vector3(0.014f, 0.05f, 0.014f), steel);
            Part(PrimitiveType.Cylinder, "MuzzleBrake", gun, new Vector3(0f, 0.012f, 0.79f), new Vector3(90f, 0f, 0f), new Vector3(0.02f, 0.03f, 0.02f), steel);
            Part(PrimitiveType.Cube, "Stock", gun, new Vector3(0f, -0.02f, -0.24f), new Vector3(-4f, 0f, 0f), new Vector3(0.045f, 0.085f, 0.24f), wood);
            Part(PrimitiveType.Cube, "Grip", gun, new Vector3(0f, -0.085f, -0.04f), new Vector3(-18f, 0f, 0f), new Vector3(0.035f, 0.10f, 0.045f), poly);
        }

        muzzleTip = new GameObject("MuzzleTip").transform;
        muzzleTip.SetParent(gun, false);
        muzzleTip.localPosition = muzzleLocal;

        magBasePos = new Vector3(0f, -0.04f, 0.11f);
        magHolder = new GameObject("MagHolder").transform;
        magHolder.SetParent(gun, false);
        magHolder.localPosition = magBasePos;
        if (!modelGun)
            Part(PrimitiveType.Cube, "Mag", magHolder, new Vector3(0f, -0.065f, -0.01f), new Vector3(-20f, 0f, 0f), new Vector3(0.038f, 0.15f, 0.07f), poly);

        // left arm (moves during reload)
        leftArm = new GameObject("LeftArm").transform;
        leftArm.SetParent(gun, false);
        Limb(leftArm, new Vector3(-0.14f, -0.28f, -0.12f), new Vector3(-0.02f, -0.045f, 0.30f), 0.038f, sleeve);
        Part(PrimitiveType.Sphere, "LeftHand", leftArm, new Vector3(-0.015f, -0.04f, 0.31f), Vector3.zero, new Vector3(0.085f, 0.085f, 0.085f), glove);

        // right arm
        Limb(gun, new Vector3(0.18f, -0.30f, -0.22f), new Vector3(0f, -0.085f, -0.04f), 0.038f, sleeve);
        Part(PrimitiveType.Sphere, "RightHand", gun, new Vector3(0f, -0.09f, -0.03f), Vector3.zero, new Vector3(0.085f, 0.085f, 0.085f), glove);
    }

    void BuildEffects()
    {
        // muzzle flash: quad + light
        var fq = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(fq.GetComponent<Collider>());
        fq.name = "MuzzleFlash";
        flashQuad = fq.transform;
        flashQuad.SetParent(muzzleTip, false);
        flashQuad.localPosition = new Vector3(0f, 0f, 0.04f);
        flashQuad.localScale = Vector3.one * 0.2f;
        var fr = fq.GetComponent<Renderer>();
        fr.sharedMaterial = GameMaterials.Unlit(new Color(4f, 3f, 1.5f));
        fr.shadowCastingMode = ShadowCastingMode.Off;
        fq.SetActive(false);

        var lgo = new GameObject("FlashLight");
        lgo.transform.SetParent(muzzleTip, false);
        flashLight = lgo.AddComponent<Light>();
        flashLight.type = LightType.Point;
        flashLight.color = new Color(1f, 0.7f, 0.35f);
        flashLight.range = 8f; flashLight.intensity = 3.5f;
        flashLight.shadows = LightShadows.None;
        flashLight.enabled = false;

        // impact sparks (one shared particle system, re-positioned per hit)
        var go = new GameObject("ImpactSparks");
        sparks = go.AddComponent<ParticleSystem>();
        var main = sparks.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = 0.35f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
        main.gravityModifier = 1.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 300;
        var em = sparks.emission;
        em.enabled = true;
        em.rateOverTime = 0f;
        var shape = sparks.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.01f;
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = GameMaterials.Particle(Color.white);
        pr.shadowCastingMode = ShadowCastingMode.Off;
        sparks.Play();

        // tracers
        tracers = new LineRenderer[6];
        tracerTimer = new float[6];
        var tmat = GameMaterials.Unlit(new Color(3f, 2.4f, 1.2f));
        for (int i = 0; i < tracers.Length; i++)
        {
            var tgo = new GameObject("Tracer" + i);
            var lr = tgo.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.startWidth = 0.012f; lr.endWidth = 0.004f;
            lr.sharedMaterial = tmat;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.alignment = LineAlignment.View;
            lr.enabled = false;
            tracers[i] = lr;
        }
    }

    // ------------------------------------------------------------------ gameplay
    void Update()
    {
        float dt = Time.deltaTime;
        if (player == null) return;

        if (TouchControls.ConsumeReload() && !reloading && ammo < MagSize && reserve > 0) StartReload();
        if (!reloading && ammo == 0 && reserve > 0) StartReload();

        bool fireHeld = TouchControls.FireHeld;
        if (fireHeld && !reloading) TryFire();
        if (!fireHeld) bloom = Mathf.MoveTowards(bloom, 0f, dt * 2.5f);

        UpdateReload(dt);

        // muzzle flash + tracers timers
        if (flashT > 0f)
        {
            flashT -= dt;
            if (flashT <= 0f) { flashQuad.gameObject.SetActive(false); flashLight.enabled = false; }
        }
        for (int i = 0; i < tracers.Length; i++)
        {
            if (tracerTimer[i] > 0f)
            {
                tracerTimer[i] -= dt;
                if (tracerTimer[i] <= 0f) tracers[i].enabled = false;
            }
        }

        if (TouchControls.I != null)
            TouchControls.I.SetSpread(bloom * 38f + player.HorizontalSpeed * 2.2f + (player.IsGrounded ? 0f : 22f));
    }

    void TryFire()
    {
        if (Time.time < nextFire) return;
        if (ammo <= 0)
        {
            if (Time.time > dryTimer) { audioSrc.PlayOneShot(dryClip, 0.6f); dryTimer = Time.time + 0.35f; }
            return;
        }
        nextFire = Time.time + 60f / Rpm;
        ammo--;

        float spread = 0.1f + bloom * 1.8f + player.HorizontalSpeed * 0.06f + (player.IsGrounded ? 0f : 1.6f);
        bloom = Mathf.Min(1f, bloom + 0.07f);
        Vector2 r = Random.insideUnitCircle * Mathf.Tan(spread * Mathf.Deg2Rad);
        Vector3 dir = (camT.forward + camT.right * r.x + camT.up * r.y).normalized;
        Vector3 end = camT.position + dir * 120f;

        RaycastHit hit;
        if (Physics.Raycast(camT.position, dir, out hit, 120f, RayMask, QueryTriggerInteraction.Ignore))
        {
            end = hit.point;
            var tgt = hit.collider.GetComponentInParent<Target>();
            if (tgt != null)
            {
                bool killed = tgt.Hit(Damage);
                ImpactFx(hit.point, hit.normal, new Color(1f, 0.25f, 0.2f), 7);
                if (TouchControls.I != null) TouchControls.I.ShowHit(killed);
                audioSrc.pitch = 1f;
                audioSrc.PlayOneShot(tickClip, 0.5f);
            }
            else ImpactFx(hit.point, hit.normal, new Color(1f, 0.85f, 0.5f), 6);
        }

        ShowTracer(muzzleTip.position, end);

        audioSrc.pitch = Random.Range(0.96f, 1.04f);
        audioSrc.PlayOneShot(shotClip, 1f);

        flashT = 0.045f;
        flashQuad.gameObject.SetActive(true);
        flashQuad.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        flashQuad.localScale = Vector3.one * Random.Range(0.14f, 0.24f);
        flashLight.enabled = true;

        kickPos += new Vector3(Random.Range(-0.003f, 0.003f), 0.004f, -0.028f);
        kickPos.z = Mathf.Max(kickPos.z, -0.07f);
        kickRot += new Vector3(-2.4f, Random.Range(-0.8f, 0.8f), Random.Range(-1.2f, 1.2f));
        player.AddRecoil(0.55f + Random.Range(0f, 0.25f), Random.Range(-0.18f, 0.18f));

        UpdateHud();
    }

    void ImpactFx(Vector3 p, Vector3 n, Color c, int count)
    {
        sparks.transform.position = p + n * 0.02f;
        sparks.transform.rotation = Quaternion.LookRotation(n);
        var ep = new ParticleSystem.EmitParams();
        ep.startColor = c;
        sparks.Emit(ep, count);
    }

    void ShowTracer(Vector3 a, Vector3 b)
    {
        var lr = tracers[tracerIdx];
        lr.SetPosition(0, a);
        lr.SetPosition(1, b);
        lr.enabled = true;
        tracerTimer[tracerIdx] = 0.035f;
        tracerIdx = (tracerIdx + 1) % tracers.Length;
    }

    void StartReload()
    {
        reloading = true; reloadT = 0f; rl1 = rl2 = rl3 = false;
        UpdateHud();
    }

    void UpdateReload(float dt)
    {
        if (!reloading) return;
        reloadT += dt;
        float t = reloadT / ReloadDuration;
        audioSrc.pitch = 1f;
        if (!rl1 && t > 0.22f) { rl1 = true; audioSrc.PlayOneShot(clickA, 0.7f); }
        if (!rl2 && t > 0.62f) { rl2 = true; audioSrc.PlayOneShot(clickB, 0.8f); }
        if (!rl3 && t > 0.88f) { rl3 = true; audioSrc.PlayOneShot(clickA, 0.9f); }
        if (t >= 1f)
        {
            int take = Mathf.Min(MagSize - ammo, reserve);
            ammo += take; reserve -= take;
            reloading = false;
            UpdateHud();
        }
    }

    void UpdateHud()
    {
        if (TouchControls.I != null) TouchControls.I.SetAmmo(ammo, reserve, reloading);
    }

    static float Env(float t, float a, float b) { return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t)); }

    // ------------------------------------------------------------------ viewmodel animation
    void LateUpdate()
    {
        if (player == null || gun == null) return;
        float dt = Time.deltaTime;
        bool grounded = player.IsGrounded;
        float walkAmt = grounded ? Mathf.Clamp01(player.HorizontalSpeed / 4.4f) : 0f;
        bool sprint = player.IsSprinting;

        bobT += dt * (sprint ? 11f : 8.5f) * walkAmt;
        Vector3 bob = new Vector3(Mathf.Sin(bobT) * 0.011f, -Mathf.Abs(Mathf.Sin(bobT)) * 0.012f, 0f) * (sprint ? 1.6f : 1f) * walkAmt;
        bob.y += Mathf.Sin(Time.time * 1.7f) * 0.0018f;

        sprintBlend = Mathf.MoveTowards(sprintBlend, (sprint && !reloading) ? 1f : 0f, dt * 5f);
        float s = Mathf.SmoothStep(0f, 1f, sprintBlend);
        Vector3 sprintPos = new Vector3(-0.07f, -0.075f, -0.02f) * s;
        Vector3 sprintRot = new Vector3(14f, -32f, -10f) * s;

        Vector2 ld = player.LookDeltaDeg;
        Vector3 swayTarget = new Vector3(Mathf.Clamp(ld.y * 0.35f, -4f, 4f), Mathf.Clamp(-ld.x * 0.35f, -4f, 4f), Mathf.Clamp(-ld.x * 0.15f, -3f, 3f));
        swayRot = Vector3.Lerp(swayRot, swayTarget, dt * 10f);

        Vector3 airPos = grounded ? Vector3.zero : new Vector3(0f, Mathf.Clamp(-player.VerticalVelocity * 0.0045f, -0.04f, 0.04f), 0f);
        float li = player.ConsumeLand();
        if (li > 0f) landDip = Mathf.Max(landDip, Mathf.Clamp(li * 0.0045f, 0f, 0.07f));
        landDip = Mathf.Lerp(landDip, 0f, dt * 9f);

        kickPos = Vector3.Lerp(kickPos, Vector3.zero, dt * 13f);
        kickRot = Vector3.Lerp(kickRot, Vector3.zero, dt * 13f);

        // reload pose
        Vector3 relPos = Vector3.zero, relRot = Vector3.zero, magOff = Vector3.zero, handOff = Vector3.zero;
        if (reloading)
        {
            float t = reloadT / ReloadDuration;
            float lower = Env(t, 0f, 0.2f) - Env(t, 0.8f, 1f);
            relPos = new Vector3(-0.025f, -0.11f, -0.02f) * lower;
            relRot = new Vector3(24f, 14f, -18f) * lower;
            float magOut = Env(t, 0.2f, 0.34f) - Env(t, 0.58f, 0.72f);
            float handOut = Env(t, 0.12f, 0.28f) - Env(t, 0.72f, 0.86f);
            magOff = new Vector3(-0.04f, -0.30f, -0.06f) * magOut;
            handOff = new Vector3(-0.04f, -0.30f, -0.06f) * handOut;
        }

        // keep the gun out of walls
        float dist = 1.4f;
        RaycastHit h;
        if (Physics.Raycast(camT.position, camT.forward, out h, 1.4f, RayMask, QueryTriggerInteraction.Ignore)) dist = h.distance;
        wallPull = Mathf.MoveTowards(wallPull, Mathf.Clamp01((1.15f - dist) / 0.7f), dt * 5f);
        Vector3 wallPos = new Vector3(0f, -0.03f, -0.45f) * wallPull;
        Vector3 wallRot = new Vector3(-26f, 18f, 0f) * wallPull;

        gun.localPosition = basePos + bob + sprintPos + relPos + kickPos + airPos + new Vector3(0f, -landDip, 0f) + wallPos;
        gun.localRotation = Quaternion.Euler(sprintRot + relRot + kickRot + swayRot + wallRot);
        magHolder.localPosition = magBasePos + magOff;
        leftArm.localPosition = handOff;
    }
}
