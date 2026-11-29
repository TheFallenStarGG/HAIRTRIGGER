using UnityEngine;
using UnityEngine.Rendering;

// AK rifle viewmodel using the downloaded gun model. Procedural animation: realistic hold with two articulated
// hands + arms, aim down sights, full magazine reload (eject, drop, fresh mag from the belt, seat, charging handle),
// hitscan shooting, muzzle flash, tracers, impact sparks.
public class WeaponController : MonoBehaviour
{
    public static float AdsBlend { get; private set; }

    const int MagSize = 30;
    const float Rpm = 600f;
    const float Damage = 34f;
    const int RayMask = ~(1 << 2);
    const float DurEmpty = 3.6f, DurTac = 2.9f, TSeated = 2.30f;

    PlayerController player;
    Camera cam;
    Transform camT, gun, muzzleTip, flashQuad;
    Light flashLight;
    AudioSource audioSrc;
    AudioClip shotClip, clickA, clickB, tickClip, dryClip;
    ParticleSystem sparks;
    LineRenderer[] tracers;
    float[] tracerTimer;
    int tracerIdx;

    GunParts parts;
    readonly Transform[] mags = new Transform[2];
    int inGun;
    HandRig lHand, rHand;
    readonly Transform[] arm = new Transform[4];
    Vector3 adsPos;
    Quaternion adsRot = Quaternion.identity;

    int ammo = MagSize, reserve = 150;
    float nextFire, reloadT, flashT, bloom, bobT, sprintBlend, wallPull, landDip, dryTimer, ads, reloadDur;
    bool reloading, reloadEmpty, fell;
    readonly bool[] cue = new bool[6];
    Vector3 kickPos, kickRot, swayRot, fellPos, fellVel;
    Quaternion fellRot = Quaternion.identity;
    readonly Vector3 basePos = new Vector3(0.17f, -0.19f, 0.30f);
    readonly Vector3 baseRot = new Vector3(1.5f, -2.5f, 0f);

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

    internal static Transform Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        var g = GameObject.CreatePrimitive(type);
        g.name = name;
        Object.Destroy(g.GetComponent<Collider>());
        var t = g.transform;
        t.SetParent(parent, false);
        t.localPosition = pos; t.localEulerAngles = euler; t.localScale = scale;
        var r = g.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return t;
    }

    // jointed hand: palm, four two-segment fingers, two-segment thumb. Fingers point +Z, palm faces -Y,
    // thumb on local +X for the left hand and -X for the right hand.
    class HandRig
    {
        public readonly Transform Root;
        readonly Transform[] prox = new Transform[4], dist = new Transform[4];
        readonly Transform th1, th2;
        readonly float side;

        public HandRig(Transform parent, string name, bool left, Material mat)
        {
            side = left ? 1f : -1f;
            Root = new GameObject(name).transform;
            Root.SetParent(parent, false);
            Prim(PrimitiveType.Cube, "Palm", Root, Vector3.zero, Vector3.zero, new Vector3(0.088f, 0.030f, 0.090f), mat);
            float[] l1 = { 0.040f, 0.044f, 0.042f, 0.034f }, l2 = { 0.030f, 0.034f, 0.032f, 0.026f };
            for (int i = 0; i < 4; i++)
            {
                float x = side * (0.031f - 0.0205f * i);
                var j1 = new GameObject("F" + i).transform;
                j1.SetParent(Root, false); j1.localPosition = new Vector3(x, 0f, 0.045f);
                Prim(PrimitiveType.Capsule, "A", j1, new Vector3(0f, 0f, l1[i] * 0.5f), new Vector3(90f, 0f, 0f), new Vector3(0.019f, l1[i] * 0.5f, 0.019f), mat);
                var j2 = new GameObject("G" + i).transform;
                j2.SetParent(j1, false); j2.localPosition = new Vector3(0f, 0f, l1[i]);
                Prim(PrimitiveType.Capsule, "B", j2, new Vector3(0f, 0f, l2[i] * 0.5f), new Vector3(90f, 0f, 0f), new Vector3(0.017f, l2[i] * 0.5f, 0.017f), mat);
                prox[i] = j1; dist[i] = j2;
            }
            th1 = new GameObject("T1").transform;
            th1.SetParent(Root, false); th1.localPosition = new Vector3(side * 0.046f, 0f, 0.006f);
            Prim(PrimitiveType.Capsule, "A", th1, new Vector3(0f, 0f, 0.02f), new Vector3(90f, 0f, 0f), new Vector3(0.021f, 0.02f, 0.021f), mat);
            th2 = new GameObject("T2").transform;
            th2.SetParent(th1, false); th2.localPosition = new Vector3(0f, 0f, 0.04f);
            Prim(PrimitiveType.Capsule, "B", th2, new Vector3(0f, 0f, 0.017f), new Vector3(90f, 0f, 0f), new Vector3(0.018f, 0.017f, 0.018f), mat);
            Curl(0.5f);
        }

        public void Curl(float c)
        {
            for (int i = 0; i < 4; i++)
            {
                prox[i].localRotation = Quaternion.Euler(c * (60f + i * 3f), 0f, 0f);
                dist[i].localRotation = Quaternion.Euler(c * 80f, 0f, 0f);
            }
            th1.localRotation = Quaternion.Euler(c * 20f, -side * (32f - c * 18f), 0f);
            th2.localRotation = Quaternion.Euler(c * 35f, 0f, 0f);
        }
    }

    void BuildViewmodel()
    {
        var sleeve = GameMaterials.Lit(new Color(0.18f, 0.24f, 0.16f), 0.1f, 0f);
        var glove = GameMaterials.Lit(new Color(0.12f, 0.11f, 0.10f), 0.2f, 0f);

        gun = new GameObject("Gun").transform;
        gun.SetParent(transform, false);
        gun.localPosition = basePos;

        Vector3 muzzleLocal = new Vector3(0f, 0.012f, 0.77f);
        bool modelGun = false;
        try { modelGun = AssetLibrary.TryGun(gun, out muzzleLocal); }
        catch (System.Exception e) { Debug.LogWarning("Gun model failed: " + e.Message); modelGun = false; }
        if (!modelGun) Debug.LogWarning("No gun model: the gun pack did not download.");

        parts = null;
        if (modelGun)
        {
            try { parts = GunMagSplit.Split(gun); }
            catch (System.Exception e) { Debug.LogWarning("Mag split failed: " + e.Message); parts = null; }
        }
        if (parts == null) parts = new GunParts();

        muzzleTip = new GameObject("MuzzleTip").transform;
        muzzleTip.SetParent(gun, false);
        muzzleTip.localPosition = muzzleLocal;

        if (parts.HasMag)
        {
            for (int i = 0; i < 2; i++) mags[i] = BuildMag(parts, "Mag" + i);
            mags[1].gameObject.SetActive(false);
        }

        // hands + arms
        rHand = new HandRig(gun, "RightHand", false, glove);
        rHand.Root.localPosition = parts.GripAnchor + new Vector3(0.034f, 0f, -0.030f);
        rHand.Root.localRotation = Quaternion.Euler(0f, 0f, -90f);
        rHand.Curl(0.9f);
        lHand = new HandRig(transform, "LeftHand", true, glove);
        for (int i = 0; i < 4; i++)
            arm[i] = Prim(PrimitiveType.Capsule, "Arm" + i, transform, Vector3.zero, Vector3.zero, Vector3.one * 0.05f, sleeve);

        // aim-down-sights pose: put the rear and front sight on the camera axis
        float th = Mathf.Atan2(parts.SightFront.y - parts.SightRear.y, parts.SightFront.z - parts.SightRear.z) * Mathf.Rad2Deg;
        adsRot = Quaternion.Euler(th, 0f, 0f);
        adsPos = new Vector3(0f, -0.013f, 0.27f) - adsRot * new Vector3(0f, parts.SightRear.y, parts.SightRear.z);
    }

    Transform BuildMag(GunParts p, string name)
    {
        var piv = new GameObject(name).transform;
        for (int i = 0; i < p.MagMeshes.Count; i++)
        {
            var g = new GameObject("Part" + i);
            g.transform.SetParent(piv, false);
            g.AddComponent<MeshFilter>().sharedMesh = p.MagMeshes[i];
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterials = p.MagMats[i];
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
        return piv;
    }

    void BuildEffects()
    {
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
        {
            float k = Mathf.Lerp(1f, 0.55f, ads);
            TouchControls.I.SetSpread((bloom * 38f + player.HorizontalSpeed * 2.2f + (player.IsGrounded ? 0f : 22f)) * k);
        }
    }

    void TryFire()
    {
        if (Time.time < nextFire) return;
        if (ammo <= 0)
        {
            if (Time.time > dryTimer) { audioSrc.pitch = 1f; audioSrc.PlayOneShot(dryClip, 0.6f); dryTimer = Time.time + 0.35f; }
            return;
        }
        nextFire = Time.time + 60f / Rpm;
        ammo--;

        float adsK = Mathf.Lerp(1f, 0.45f, ads);
        float spread = (0.1f + bloom * 1.8f + player.HorizontalSpeed * 0.06f + (player.IsGrounded ? 0f : 1.6f)) * adsK;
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

        float kk = Mathf.Lerp(1f, 0.6f, ads);
        kickPos += new Vector3(Random.Range(-0.003f, 0.003f), 0.004f, -0.028f) * kk;
        kickPos.z = Mathf.Max(kickPos.z, -0.07f);
        kickRot += new Vector3(-2.4f, Random.Range(-0.8f, 0.8f), Random.Range(-1.2f, 1.2f)) * kk;
        player.AddRecoil((0.55f + Random.Range(0f, 0.25f)) * Mathf.Lerp(1f, 0.75f, ads), Random.Range(-0.18f, 0.18f) * kk);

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

    // ------------------------------------------------------------------ reload
    void StartReload()
    {
        reloading = true; reloadT = 0f; fell = false;
        reloadEmpty = ammo == 0;
        reloadDur = reloadEmpty ? DurEmpty : DurTac;
        for (int i = 0; i < cue.Length; i++) cue[i] = false;
        TouchControls.CancelAds();
        UpdateHud();
    }

    void Cue(int i, float t, float at, AudioClip c, float vol, float pitch)
    {
        if (cue[i] || t < at) return;
        cue[i] = true;
        audioSrc.pitch = pitch;
        audioSrc.PlayOneShot(c, vol);
    }

    void UpdateReload(float dt)
    {
        if (!reloading) return;
        reloadT += dt;
        float t = reloadT;
        Cue(0, t, 0.55f, clickA, 0.7f, 1f);      // mag release
        Cue(1, t, 1.00f, clickB, 0.5f, 0.6f);    // old mag hits the ground
        Cue(2, t, 2.18f, clickA, 0.9f, 1.1f);    // mag hooks in
        Cue(3, t, TSeated, clickB, 0.9f, 1f);    // mag seated
        if (reloadEmpty)
        {
            Cue(4, t, 2.95f, clickA, 0.8f, 0.7f);  // bolt back
            Cue(5, t, 3.08f, clickB, 1.0f, 0.9f);  // bolt forward
        }
        if (t >= reloadDur)
        {
            int take = Mathf.Min(MagSize - ammo, reserve);
            ammo += take; reserve -= take;
            reloading = false; fell = false;
            if (mags[0] != null) { inGun = 1 - inGun; mags[1 - inGun].gameObject.SetActive(false); }
            UpdateHud();
        }
    }

    void UpdateHud()
    {
        if (TouchControls.I != null) TouchControls.I.SetAmmo(ammo, reserve, reloading);
    }

    static float Seg(float t, float a, float b) { return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t)); }

    // ------------------------------------------------------------------ viewmodel animation
    void LateUpdate()
    {
        if (player == null || gun == null) return;
        float dt = Time.deltaTime;
        bool grounded = player.IsGrounded;
        float walkAmt = grounded ? Mathf.Clamp01(player.HorizontalSpeed / 4.4f) : 0f;
        bool sprint = player.IsSprinting;

        ads = Mathf.MoveTowards(ads, (TouchControls.AdsOn && !reloading && !sprint) ? 1f : 0f, dt * 5.5f);
        AdsBlend = ads;
        float a = Mathf.SmoothStep(0f, 1f, ads);
        float hipK = 1f - 0.85f * a;

        bobT += dt * (sprint ? 11f : 8.5f) * walkAmt;
        Vector3 bob = new Vector3(Mathf.Sin(bobT) * 0.011f, -Mathf.Abs(Mathf.Sin(bobT)) * 0.012f, 0f) * (sprint ? 1.6f : 1f) * walkAmt * hipK;
        bob.y += Mathf.Sin(Time.time * 1.7f) * 0.0018f * hipK;

        sprintBlend = Mathf.MoveTowards(sprintBlend, (sprint && !reloading) ? 1f : 0f, dt * 5f);
        float s = Mathf.SmoothStep(0f, 1f, sprintBlend);
        Vector3 sprintPos = new Vector3(-0.07f, -0.075f, -0.02f) * s;
        Vector3 sprintRot = new Vector3(14f, -32f, -10f) * s;

        Vector2 ld = player.LookDeltaDeg;
        Vector3 swayTarget = new Vector3(Mathf.Clamp(ld.y * 0.35f, -4f, 4f), Mathf.Clamp(-ld.x * 0.35f, -4f, 4f), Mathf.Clamp(-ld.x * 0.15f, -3f, 3f)) * hipK;
        swayRot = Vector3.Lerp(swayRot, swayTarget, dt * 10f);

        Vector3 airPos = grounded ? Vector3.zero : new Vector3(0f, Mathf.Clamp(-player.VerticalVelocity * 0.0045f, -0.04f, 0.04f), 0f);
        float li = player.ConsumeLand();
        if (li > 0f) landDip = Mathf.Max(landDip, Mathf.Clamp(li * 0.0045f, 0f, 0.07f));
        landDip = Mathf.Lerp(landDip, 0f, dt * 9f);

        kickPos = Vector3.Lerp(kickPos, Vector3.zero, dt * 13f);
        kickRot = Vector3.Lerp(kickRot, Vector3.zero, dt * 13f);

        // reload: the gun cants so the magwell faces the hand; during the charging handle it lifts slightly
        Vector3 relPos = Vector3.zero, relRot = Vector3.zero;
        if (reloading)
        {
            float t = reloadT;
            float tilt = Seg(t, 0f, 0.35f) - Seg(t, TSeated - 0.05f, TSeated + 0.30f);
            relPos = new Vector3(-0.035f, 0.025f, -0.01f) * tilt;
            relRot = new Vector3(6f, 12f, -24f) * tilt;
            if (reloadEmpty)
            {
                float raise = Seg(t, 2.45f, 2.8f) - Seg(t, 3.2f, 3.5f);
                relPos += new Vector3(0f, 0.012f, 0f) * raise;
                relRot += new Vector3(-4f, 0f, 0f) * raise;
            }
            if (!parts.HasMag)
            {
                float lower = Seg(t, 0f, 0.4f) - Seg(t, reloadDur - 0.5f, reloadDur);
                relPos += new Vector3(0f, -0.08f, 0f) * lower;
            }
        }

        // keep the gun out of walls
        float dist = 1.4f;
        RaycastHit h;
        if (Physics.Raycast(camT.position, camT.forward, out h, 1.4f, RayMask, QueryTriggerInteraction.Ignore)) dist = h.distance;
        wallPull = Mathf.MoveTowards(wallPull, Mathf.Clamp01((1.15f - dist) / 0.7f), dt * 5f);
        Vector3 wallPos = new Vector3(0f, -0.03f, -0.45f) * wallPull * (1f - a);
        Vector3 wallRot = new Vector3(-26f, 18f, 0f) * wallPull * (1f - a);

        Vector3 hipPos = basePos + bob + sprintPos + relPos + kickPos + airPos + new Vector3(0f, -landDip, 0f) + wallPos;
        Quaternion hipRot = Quaternion.Euler(baseRot + sprintRot + relRot + kickRot + swayRot + wallRot);
        Vector3 aimPos = adsPos + kickPos * 0.6f + new Vector3(0f, -landDip * 0.3f, 0f);
        Quaternion aimRot = adsRot * Quaternion.Euler(kickRot * 0.5f);
        gun.localPosition = Vector3.Lerp(hipPos, aimPos, a);
        gun.localRotation = Quaternion.Slerp(hipRot, aimRot, a);

        UpdateRig(dt);
    }

    void PlaceMag(int i, Vector3 pos, Quaternion rot, bool vis)
    {
        var m = mags[i];
        if (m == null) return;
        if (m.gameObject.activeSelf != vis) m.gameObject.SetActive(vis);
        if (vis) m.SetPositionAndRotation(pos, rot);
    }

    void UpdateRig(float dt)
    {
        Quaternion gr = gun.rotation;
        Vector3 magSeat = gun.TransformPoint(parts.MagCenter);
        Vector3 axisW = gun.TransformDirection(parts.MagAxis).normalized;
        Vector3 magOff = gr * new Vector3(-0.034f, 0f, 0f);          // left palm sits on the left side of the mag
        Quaternion magRot = gr * Quaternion.Euler(0f, 0f, 90f);
        Vector3 hg = gun.TransformPoint(parts.ForeAnchor + new Vector3(0f, -0.045f, 0f));   // cupping the handguard from below
        Quaternion hgRot = gr * Quaternion.Euler(0f, 90f, 180f);

        Vector3 hPos = hg; Quaternion hRot = hgRot; float curl = 0.75f;
        int oldI = inGun, newI = 1 - inGun;
        bool oldVis = true, newVis = false;
        Vector3 oldPos = magSeat, newPos = magSeat;
        Quaternion oldRot = gr, newRot = gr;

        if (reloading)
        {
            float t = reloadT;
            Vector3 pulled = magSeat + axisW * 0.20f;
            Vector3 belt = transform.TransformPoint(new Vector3(-0.22f, -0.30f, 0.20f));
            Vector3 insStart = magSeat + axisW * 0.17f + gr * new Vector3(0f, 0f, -0.015f);
            Vector3 handle = gun.TransformPoint(parts.HandleAnchor) + gun.up * 0.045f;
            Vector3 fwd = gun.forward;
            Vector3 seatHand = magSeat + magOff;

            if (t >= 0.95f && !fell)
            {
                fell = true; fellPos = pulled;
                fellVel = axisW * 0.9f + gr * new Vector3(-0.35f, 0f, 0f);
                fellRot = gr * Quaternion.Euler(-10f, 0f, 0f);
            }

            if (t < 0.40f)
            {
                float w = Seg(t, 0f, 0.40f);
                hPos = Vector3.Lerp(hg, seatHand, w); hRot = Quaternion.Slerp(hgRot, magRot, w);
                curl = Mathf.Lerp(0.75f, 0.25f, w);
            }
            else if (t < 0.55f)
            {
                hPos = seatHand; hRot = magRot;
                curl = Mathf.Lerp(0.25f, 1f, Seg(t, 0.40f, 0.52f));
            }
            else if (t < 0.95f)
            {
                float p = Seg(t, 0.55f, 0.95f);
                Vector3 mp = magSeat + axisW * 0.20f * p;
                hPos = mp + magOff; hRot = magRot; curl = 1f;
                oldPos = mp; oldRot = gr * Quaternion.Euler(-10f * Seg(t, 0.50f, 0.65f), 0f, 0f);
            }
            else if (t < 1.45f)
            {
                float w = Seg(t, 0.95f, 1.45f);
                hPos = Vector3.Lerp(pulled + magOff, belt, w); hRot = magRot;
                curl = Mathf.Lerp(1f, 0.3f, Seg(t, 0.95f, 1.10f));
            }
            else if (t < 1.62f)
            {
                hPos = belt; hRot = magRot;
                curl = Mathf.Lerp(0.3f, 1f, Seg(t, 1.45f, 1.58f));
                newVis = true; newPos = belt - magOff; newRot = gr * Quaternion.Euler(-12f, 0f, 0f);
            }
            else if (t < 2.05f)
            {
                float w = Seg(t, 1.62f, 2.05f);
                Vector3 mp = Vector3.Lerp(belt - magOff, insStart, w);
                hPos = mp + magOff; hRot = magRot; curl = 1f;
                newVis = true; newPos = mp; newRot = gr * Quaternion.Euler(-12f, 0f, 0f);
            }
            else if (t < TSeated)
            {
                float w = Seg(t, 2.05f, TSeated);
                Vector3 mp = Vector3.Lerp(insStart, magSeat, w);
                hPos = mp + magOff; hRot = magRot; curl = 1f;
                newVis = true; newPos = mp;
                newRot = gr * Quaternion.Euler(Mathf.Lerp(-12f, 0f, Seg(t, 2.15f, TSeated)), 0f, 0f);
            }
            else
            {
                newVis = true; newPos = magSeat; newRot = gr;
                float c0 = Mathf.Lerp(1f, 0.3f, Seg(t, 2.45f, 2.55f));   // let go of the mag
                if (!reloadEmpty)
                {
                    float w = Seg(t, 2.45f, 2.90f);
                    hPos = Vector3.Lerp(seatHand, hg, w); hRot = Quaternion.Slerp(magRot, hgRot, w);
                    curl = Mathf.Lerp(c0, 0.75f, w);
                }
                else if (t < 2.85f)
                {
                    float w = Seg(t, 2.45f, 2.85f);
                    hPos = Vector3.Lerp(seatHand, handle, w); hRot = Quaternion.Slerp(magRot, gr, w);
                    curl = Mathf.Lerp(c0, 0.9f, Seg(t, 2.70f, 2.85f));
                }
                else if (t < 3.05f)
                {
                    float p = Seg(t, 2.85f, 3.05f);
                    hPos = handle - fwd * 0.09f * p; hRot = gr; curl = 0.9f;        // rack the bolt back
                }
                else if (t < 3.13f)
                {
                    float p = Seg(t, 3.05f, 3.13f);
                    hPos = handle - fwd * 0.09f * (1f - p); hRot = gr;                // let it slam forward
                    curl = Mathf.Lerp(0.9f, 0.4f, p);
                }
                else
                {
                    float w = Seg(t, 3.13f, 3.60f);
                    hPos = Vector3.Lerp(handle, hg, w); hRot = Quaternion.Slerp(gr, hgRot, w);
                    curl = Mathf.Lerp(0.4f, 0.75f, w);
                }
            }

            if (fell)
            {
                fellVel += Physics.gravity * dt;
                fellPos += fellVel * dt;
                fellRot = Quaternion.Euler(260f * dt, 90f * dt, 40f * dt) * fellRot;
                oldPos = fellPos; oldRot = fellRot;
                oldVis = fellPos.y > camT.position.y - 1.7f;
            }
        }

        PlaceMag(oldI, oldPos, oldRot, oldVis);
        PlaceMag(newI, newPos, newRot, newVis);

        lHand.Root.position = hPos;
        lHand.Root.rotation = Quaternion.Slerp(lHand.Root.rotation, hRot, 1f - Mathf.Exp(-dt * 20f));
        lHand.Curl(curl);

        // arms: two-bone IK from the shoulders to each wrist
        Vector3 wrR = transform.InverseTransformPoint(rHand.Root.TransformPoint(new Vector3(0f, 0f, -0.05f)));
        Vector3 wrL = transform.InverseTransformPoint(lHand.Root.TransformPoint(new Vector3(0f, 0f, -0.05f)));
        Vector3 shR = new Vector3(0.20f, -0.21f, -0.20f), shL = new Vector3(-0.21f, -0.21f, -0.20f);
        Vector3 elR = Elbow(shR, wrR, new Vector3(0.6f, -1f, -0.2f));
        Vector3 elL = Elbow(shL, wrL, new Vector3(-0.4f, -1f, -0.2f));
        PlaceLimb(arm[0], shR, elR, 0.040f); PlaceLimb(arm[1], elR, wrR, 0.034f);
        PlaceLimb(arm[2], shL, elL, 0.040f); PlaceLimb(arm[3], elL, wrL, 0.034f);
    }

    static Vector3 Elbow(Vector3 s, Vector3 w, Vector3 pole)
    {
        float l1 = 0.30f, l2 = 0.29f;
        Vector3 d = w - s;
        float dist = Mathf.Max(0.05f, d.magnitude);
        float reach = (l1 + l2) * 0.97f;
        if (dist > reach) { float k = dist / reach; l1 *= k; l2 *= k; }
        Vector3 dir = d / dist;
        float a = (l1 * l1 - l2 * l2 + dist * dist) / (2f * dist);
        float hh = Mathf.Sqrt(Mathf.Max(0.0001f, l1 * l1 - a * a));
        Vector3 perp = Vector3.ProjectOnPlane(pole, dir);
        perp = perp.sqrMagnitude < 1e-6f ? Vector3.down : perp.normalized;
        return s + dir * a + perp * hh;
    }

    static void PlaceLimb(Transform t, Vector3 a, Vector3 b, float r)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.001f) return;
        t.localPosition = (a + b) * 0.5f;
        t.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
        t.localScale = new Vector3(r * 2f, len * 0.5f, r * 2f);
    }
}
