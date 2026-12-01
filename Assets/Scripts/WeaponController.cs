using UnityEngine;
using UnityEngine.Rendering;

// -------------------------------------------------------------------------------------------------------------
// A pose for one hand, described relative to the thing it holds. The hand wraps around a cross-section:
//   C  centre of the held section          W  long axis of the held object (fingers line up along it)
//   U  direction the fingers wrap towards  V  from the palm towards the object
//   HU / HV  half size of the object along U / V
//   Open  0 = closed round the object, 1 = fingers spread (used while reaching)
//   IndexSign  +1 index finger at the -W end, -1 at the +W end
// -------------------------------------------------------------------------------------------------------------
public struct HandPose
{
    public Vector3 C, U, V, W;
    public float HU, HV, Open, IndexSign, Pull;
    public bool UseTrigger;
    public Vector3 Trigger;

    public static HandPose Lerp(HandPose a, HandPose b, float t, float openBoost)
    {
        HandPose r = a;
        r.C = Vector3.Lerp(a.C, b.C, t);
        r.U = Vector3.Slerp(a.U, b.U, t);
        r.V = Vector3.Slerp(a.V, b.V, t);
        r.W = Vector3.Slerp(a.W, b.W, t);
        r.HU = Mathf.Lerp(a.HU, b.HU, t);
        r.HV = Mathf.Lerp(a.HV, b.HV, t);
        r.Open = Mathf.Lerp(a.Open, b.Open, t) + openBoost * Mathf.Sin(Mathf.PI * t);
        r.IndexSign = t < 0.5f ? a.IndexSign : b.IndexSign;
        r.UseTrigger = a.UseTrigger && b.UseTrigger;
        r.Trigger = Vector3.Lerp(a.Trigger, b.Trigger, t);
        r.Pull = Mathf.Lerp(a.Pull, b.Pull, t);
        return r;
    }
}

// A glove built from capsules that is laid onto the surface of whatever the HandPose describes, so the fingers
// really sit on the gun instead of floating near it.
public class HandWrap
{
    readonly Transform root, palm;
    readonly Transform[] fing = new Transform[12];
    readonly Transform[] thumb = new Transform[2];
    public Vector3 Wrist { get; private set; }     // world space

    const float Glove = 0.010f;
    const float FingerR = 0.0085f;

    public HandWrap(Transform parent, string name, Material mat)
    {
        root = parent;
        palm = WeaponController.Prim(PrimitiveType.Cube, name + "Palm", parent, Vector3.zero, Vector3.zero, new Vector3(0.088f, 0.028f, 0.09f), mat);
        for (int i = 0; i < fing.Length; i++)
            fing[i] = WeaponController.Prim(PrimitiveType.Capsule, name + "F" + i, parent, Vector3.zero, Vector3.zero, Vector3.one * 0.02f, mat);
        for (int i = 0; i < thumb.Length; i++)
            thumb[i] = WeaponController.Prim(PrimitiveType.Capsule, name + "T" + i, parent, Vector3.zero, Vector3.zero, Vector3.one * 0.02f, mat);
    }

    void Limb(Transform t, Vector3 aW, Vector3 bW, float r)
    {
        Vector3 a = root.InverseTransformPoint(aW), b = root.InverseTransformPoint(bW);
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.001f) return;
        t.localPosition = (a + b) * 0.5f;
        t.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
        t.localScale = new Vector3(r * 2f, len * 0.5f, r * 2f);
    }

    public void Apply(HandPose p)
    {
        Vector3 W = p.W.normalized;
        Vector3 U = Vector3.ProjectOnPlane(p.U, W).normalized;
        Vector3 V = Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(p.V, W), U).normalized;
        if (U.sqrMagnitude < 0.5f || V.sqrMagnitude < 0.5f) return;

        float o = Mathf.Clamp01(p.Open);
        float t = Glove + o * 0.045f;
        float hu = Mathf.Max(0.012f, p.HU), hv = Mathf.Max(0.012f, p.HV);
        float R = hu + t, S = hv + t;
        const float sp = 0.0215f;
        Vector3 C = p.C;

        for (int i = 0; i < 4; i++)
        {
            float along = p.IndexSign * (i - 1.5f) * sp;
            float lk = i == 3 ? 0.82f : (i == 1 ? 1.06f : 1f);
            Vector3 A = C + W * along;
            Vector3 P0 = A + U * (-hu * 0.25f) + V * (-S);
            Vector3 P1 = A + U * R + V * (-S);
            Vector3 P2 = A + U * R + V * (S * 0.55f);
            Vector3 P3 = A + U * (hu * 0.35f) + V * S;

            if (i == 0 && p.UseTrigger)
            {
                // index finger lies along the frame and rests on the trigger; pulling it moves the tip back
                Vector3 trig = p.Trigger - U * (0.005f * p.Pull);
                P1 = Vector3.Lerp(P0, trig, 0.40f) - V * 0.004f;
                P2 = Vector3.Lerp(P0, trig, 0.75f);
                P3 = trig;
            }

            if (o > 0f)
            {
                Vector3 O1 = P0 + U * (0.036f * lk);
                Vector3 O2 = O1 + U * (0.028f * lk) + V * 0.006f;
                Vector3 O3 = O2 + U * (0.022f * lk) + V * 0.012f;
                P1 = Vector3.Lerp(P1, O1, o);
                P2 = Vector3.Lerp(P2, O2, o);
                P3 = Vector3.Lerp(P3, O3, o);
            }
            Limb(fing[i * 3 + 0], P0, P1, FingerR);
            Limb(fing[i * 3 + 1], P1, P2, FingerR);
            Limb(fing[i * 3 + 2], P2, P3, FingerR * 0.92f);
        }

        // thumb wraps the opposite side from the fingers
        float aT = p.IndexSign * (-1.5f * sp - 0.012f);
        Vector3 AT = C + W * aT;
        Vector3 T0 = AT + U * (-hu * 0.30f) + V * (-S);
        Vector3 T1 = AT + U * (-R) + V * (-S * 0.85f);
        Vector3 T2 = AT + U * (-R) + V * (S * 0.45f);
        if (o > 0f)
        {
            Vector3 TO1 = T0 - U * 0.030f - V * 0.004f;
            Vector3 TO2 = TO1 - U * 0.025f + V * 0.010f;
            T1 = Vector3.Lerp(T1, TO1, o);
            T2 = Vector3.Lerp(T2, TO2, o);
        }
        Limb(thumb[0], T0, T1, 0.0095f);
        Limb(thumb[1], T1, T2, 0.0090f);

        // palm sits on the palm side, behind the knuckles
        Vector3 palmC = C + U * (-hu * 0.25f - 0.040f) + V * (-(hv + 0.016f));
        palm.localPosition = root.InverseTransformPoint(palmC);
        palm.localRotation = Quaternion.Inverse(root.rotation) * Quaternion.LookRotation(U, V);
        Wrist = C + U * (-hu * 0.25f - 0.10f) + V * (-(hv + 0.016f));
    }
}

// -------------------------------------------------------------------------------------------------------------
// AK rifle viewmodel using the downloaded gun model. Spring-driven animation (recoil, sway, bob, draw, dash),
// gloved hands that wrap the real grip / handguard / magazine, aim down sights, full magazine reload, shell
// ejection, hitscan shooting with head/body zones, and the hook Dead Eye uses to fire guaranteed shots.
// -------------------------------------------------------------------------------------------------------------
public class WeaponController : MonoBehaviour
{
    public static float AdsBlend { get; private set; }
    public static WeaponController I { get; private set; }

    const int MagSize = 30;
    const float Rpm = 650f;
    const float Damage = 30f;
    const int RayMask = ~((1 << 2) | (1 << 9));
    const int WorldMask = ~((1 << 2) | (1 << 8) | (1 << 9));
    const float DurEmpty = 3.6f, DurTac = 2.9f, TSeated = 2.30f;

    struct Spring3
    {
        public Vector3 p, v;
        public void Step(Vector3 target, float k, float c, float dt)
        {
            int n = dt > 0.02f ? 2 : 1;
            float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                v += ((target - p) * k - v * c) * h;
                p += v * h;
            }
        }
    }

    class Casing
    {
        public Transform T; public Vector3 V, Spin; public float Life; public bool Ground;
    }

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
    Casing[] casings;
    int casingIdx;

    GunParts parts;
    readonly Transform[] mags = new Transform[2];
    int inGun;
    HandWrap lHand, rHand;
    readonly Transform[] arm = new Transform[4];
    Vector3 adsPos;
    Quaternion adsRot = Quaternion.identity;

    int ammo = MagSize, reserve = 150;
    float nextFire, reloadT, flashT, bloom, bobT, sprintBlend, wallPull, landDip, dryTimer, ads, reloadDur, drawT = 1f, trigPull, lastFire = -10f, strafeLean;
    bool reloading, reloadEmpty, fell;
    readonly bool[] cue = new bool[6];
    Spring3 kickPos, kickRot, swayRot;
    Vector3 fellPos, fellVel;
    Quaternion fellRot = Quaternion.identity;
    readonly Vector3 basePos = new Vector3(0.135f, -0.168f, 0.17f);
    readonly Vector3 baseRot = new Vector3(0.8f, -1.2f, 0f);

    public int Ammo { get { return ammo; } }
    public int Reserve { get { return reserve; } }
    public bool Reloading { get { return reloading; } }
    public bool RecentlyFired { get { return Time.unscaledTime - lastFire < 0.25f; } }

    // ------------------------------------------------------------------ setup
    public void Init(PlayerController p, Camera c)
    {
        I = this;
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

    void BuildViewmodel()
    {
        var sleeve = GameMaterials.Lit(new Color(0.16f, 0.20f, 0.15f), 0.1f, 0f);
        var glove = GameMaterials.Lit(new Color(0.10f, 0.10f, 0.10f), 0.25f, 0f);

        gun = new GameObject("Gun").transform;
        gun.SetParent(transform, false);
        gun.localPosition = basePos;

        Vector3 muzzleLocal = new Vector3(0f, 0.012f, 0.70f);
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

        // hands + arms (all children of this transform, which is the camera)
        rHand = new HandWrap(transform, "R", glove);
        lHand = new HandWrap(transform, "L", glove);
        for (int i = 0; i < 4; i++)
            arm[i] = Prim(PrimitiveType.Capsule, "Arm" + i, transform, Vector3.zero, Vector3.zero, Vector3.one * 0.05f, sleeve);

        // aim-down-sights pose: put the rear and front sight on the camera axis
        float th = Mathf.Atan2(parts.SightFront.y - parts.SightRear.y, parts.SightFront.z - parts.SightRear.z) * Mathf.Rad2Deg;
        adsRot = Quaternion.Euler(th, 0f, 0f);
        adsPos = new Vector3(0f, -0.011f, 0.30f) - adsRot * new Vector3(0f, parts.SightRear.y, parts.SightRear.z);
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
        main.maxParticles = 400;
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

        tracers = new LineRenderer[8];
        tracerTimer = new float[8];
        var tmat = GameMaterials.Unlit(new Color(3f, 2.4f, 1.2f));
        for (int i = 0; i < tracers.Length; i++)
        {
            var tgo = new GameObject("Tracer" + i);
            var lr = tgo.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.startWidth = 0.014f; lr.endWidth = 0.004f;
            lr.sharedMaterial = tmat;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.alignment = LineAlignment.View;
            lr.enabled = false;
            tracers[i] = lr;
        }

        // spent brass
        var brass = GameMaterials.Lit(new Color(0.85f, 0.62f, 0.2f), 0.7f, 0.9f);
        casings = new Casing[12];
        for (int i = 0; i < casings.Length; i++)
        {
            var t = Prim(PrimitiveType.Cylinder, "Casing" + i, null, Vector3.zero, Vector3.zero, new Vector3(0.009f, 0.012f, 0.009f), brass);
            t.gameObject.SetActive(false);
            casings[i] = new Casing { T = t };
        }
    }

    // ------------------------------------------------------------------ public hooks
    public void AddReserve(int n)
    {
        reserve = Mathf.Min(300, reserve + n);
        UpdateHud();
    }

    public void PlayDraw()
    {
        drawT = 0f;
        if (audioSrc != null) { audioSrc.pitch = 0.9f; audioSrc.PlayOneShot(clickB, 0.7f); }
    }

    // after dying: fresh mag, enough spare ammo to fight on, gun comes back up
    public void OnRespawn()
    {
        reloading = false; fell = false;
        ammo = MagSize;
        reserve = Mathf.Max(reserve, 120);
        if (mags[0] != null) { inGun = 0; mags[0].gameObject.SetActive(true); mags[1].gameObject.SetActive(false); }
        PlayDraw();
        UpdateHud();
    }

    public void ResetAll()
    {
        ammo = MagSize; reserve = 150;
        OnRespawn();
    }

    // Dead Eye shot: aimed straight at a marked point. If nothing solid is in the way the mark is guaranteed to hit.
    public bool FireAt(Vector3 point, HitZone zone)
    {
        if (ammo <= 0) return false;
        ammo--;
        Vector3 o = camT.position;
        Vector3 d = point - o;
        float dist = d.magnitude;
        Vector3 dir = d / Mathf.Max(0.001f, dist);
        Vector3 end = point;
        RaycastHit hit;
        if (Physics.Raycast(o, dir, out hit, Mathf.Max(0.1f, dist - 0.05f), WorldMask, QueryTriggerInteraction.Ignore))
        {
            end = hit.point;
            ImpactFx(hit.point, hit.normal, new Color(1f, 0.85f, 0.5f), 6);
        }
        else if (zone != null && zone.Owner != null && !zone.Owner.IsDead)
        {
            ApplyHit(zone, point, -dir, true);
        }
        FireFx(end, 0.55f);
        return true;
    }

    // ------------------------------------------------------------------ gameplay
    void Update()
    {
        float dt = GameTime.RealDt;
        if (player == null) return;
        var gm = GameManager.I;
        bool live = gm != null && gm.Active && !player.Frozen;
        bool deadEye = DeadEye.I != null && (DeadEye.I.Active || DeadEye.I.Executing);

        if (live && !deadEye)
        {
            if (TouchControls.ConsumeReload() && !reloading && ammo < MagSize && reserve > 0) StartReload();
            if (!reloading && ammo == 0 && reserve > 0) StartReload();
            if (TouchControls.FireHeld && !reloading && drawT >= 0.7f) TryFire();
        }
        else TouchControls.ConsumeReload();
        if (!TouchControls.FireHeld) bloom = Mathf.MoveTowards(bloom, 0f, dt * 2.5f);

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
        if (Time.unscaledTime < nextFire) return;
        if (ammo <= 0)
        {
            if (Time.unscaledTime > dryTimer) { audioSrc.pitch = 1f; audioSrc.PlayOneShot(dryClip, 0.6f); dryTimer = Time.unscaledTime + 0.35f; }
            return;
        }
        nextFire = Time.unscaledTime + 60f / Rpm;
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
            var zone = hit.collider.GetComponent<HitZone>();
            if (zone != null && zone.Owner != null && !zone.Owner.IsDead) ApplyHit(zone, hit.point, hit.normal, false);
            else ImpactFx(hit.point, hit.normal, new Color(1f, 0.85f, 0.5f), 6);
        }

        FireFx(end, 1f);
        float kk = Mathf.Lerp(1f, 0.6f, ads);
        player.AddRecoil((0.5f + Random.Range(0f, 0.25f)) * Mathf.Lerp(1f, 0.75f, ads), Random.Range(-0.18f, 0.18f) * kk);
    }

    void ApplyHit(HitZone zone, Vector3 point, Vector3 normal, bool deadEye)
    {
        bool head = zone.Head;
        bool killed = zone.Owner.TakeHit(Damage, head, deadEye, point);
        ImpactFx(point, normal, head ? new Color(1f, 0.85f, 0.2f) : new Color(1f, 0.25f, 0.2f), head ? 10 : 7);
        if (TouchControls.I != null) TouchControls.I.ShowHit(killed, head);
        audioSrc.pitch = head ? 1.5f : 1f;
        audioSrc.PlayOneShot(tickClip, head ? 0.8f : 0.5f);
    }

    // muzzle flash, tracer, sound, kick, brass: shared by normal and Dead Eye shots
    void FireFx(Vector3 end, float power)
    {
        lastFire = Time.unscaledTime;
        ShowTracer(muzzleTip.position, end);

        audioSrc.pitch = Random.Range(0.96f, 1.04f) * GameTime.AudioPitch;
        audioSrc.PlayOneShot(shotClip, 1f);

        flashT = 0.045f;
        flashQuad.gameObject.SetActive(true);
        flashQuad.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        flashQuad.localScale = Vector3.one * Random.Range(0.14f, 0.24f);
        flashLight.enabled = true;

        float kk = Mathf.Lerp(1f, 0.6f, ads) * power;
        kickPos.v += new Vector3(Random.Range(-0.12f, 0.12f), 0.10f, -0.75f) * kk;
        kickRot.v += new Vector3(-62f + Random.Range(-8f, 8f), Random.Range(-14f, 14f), Random.Range(-22f, 22f)) * kk;
        trigPull = 1f;

        EjectCasing();
        if (GameManager.I != null) GameManager.I.OnShotFired();
        UpdateHud();
    }

    void EjectCasing()
    {
        if (casings == null || gun == null) return;
        var c = casings[casingIdx];
        casingIdx = (casingIdx + 1) % casings.Length;
        c.T.gameObject.SetActive(true);
        c.T.position = gun.TransformPoint(parts.EjectPoint);
        c.T.rotation = gun.rotation * Quaternion.Euler(90f, 0f, 0f);
        c.V = gun.right * Random.Range(1.6f, 2.4f) + gun.up * Random.Range(1.0f, 1.8f) - gun.forward * Random.Range(0.1f, 0.5f) + player.Velocity * 0.5f;
        c.Spin = new Vector3(Random.Range(-900f, 900f), Random.Range(-900f, 900f), Random.Range(-900f, 900f));
        c.Life = 2.2f;
        c.Ground = false;
    }

    void UpdateCasings(float wdt)
    {
        if (casings == null) return;
        float floorY = player.transform.position.y + 0.012f;
        for (int i = 0; i < casings.Length; i++)
        {
            var c = casings[i];
            if (!c.T.gameObject.activeSelf) continue;
            c.Life -= GameTime.RealDt;
            if (c.Life <= 0f) { c.T.gameObject.SetActive(false); continue; }
            if (c.Ground) continue;
            c.V += Physics.gravity * wdt;
            c.T.position += c.V * wdt;
            c.T.Rotate(c.Spin * wdt, Space.Self);
            if (c.T.position.y <= floorY)
            {
                Vector3 p = c.T.position; p.y = floorY;
                c.T.position = p;
                c.Ground = true;
                c.T.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
            }
        }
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
        tracerTimer[tracerIdx] = 0.05f;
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
        // a reload is cancelled if the player dies or Dead Eye takes over
        if (player.Frozen) { reloading = false; fell = false; UpdateHud(); return; }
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
        float dt = GameTime.RealDt;
        UpdateCasings(GameTime.Dt);

        bool grounded = player.IsGrounded;
        float walkAmt = grounded ? Mathf.Clamp01(player.HorizontalSpeed / player.WalkSpeed) : 0f;
        bool sprint = player.IsSprinting;

        ads = Mathf.MoveTowards(ads, (TouchControls.AdsOn && !reloading && !sprint) ? 1f : 0f, dt * 6f);
        AdsBlend = ads;
        float a = Mathf.SmoothStep(0f, 1f, ads);
        float hipK = 1f - 0.85f * a;

        // walking: figure-eight bob with a little roll, plus slow breathing
        bobT += dt * (sprint ? 11f : 8.5f) * walkAmt;
        Vector3 bob = new Vector3(Mathf.Sin(bobT) * 0.012f, -Mathf.Abs(Mathf.Cos(bobT)) * 0.010f, Mathf.Sin(bobT * 2f) * 0.004f)
                      * (sprint ? 1.7f : 1f) * walkAmt * hipK;
        bob.y += Mathf.Sin(Time.unscaledTime * 1.6f) * 0.0016f * (0.4f + 0.6f * hipK);
        bob.x += Mathf.Sin(Time.unscaledTime * 0.9f) * 0.0008f * hipK;
        Vector3 bobRot = new Vector3(Mathf.Sin(bobT * 2f) * 0.5f, Mathf.Sin(bobT) * 0.9f, -Mathf.Sin(bobT) * 1.6f) * walkAmt * hipK * (sprint ? 1.8f : 1f);

        sprintBlend = Mathf.MoveTowards(sprintBlend, (sprint && !reloading) ? 1f : 0f, dt * 5f);
        float s = Mathf.SmoothStep(0f, 1f, sprintBlend);
        Vector3 sprintPos = new Vector3(-0.08f, -0.07f, -0.03f) * s;
        Vector3 sprintRot = new Vector3(12f, -34f, -12f) * s;

        // look sway: the gun lags behind the camera and settles back on a spring
        Vector2 ld = player.LookDeltaDeg;
        Vector3 swayTarget = new Vector3(Mathf.Clamp(ld.y * 1.4f, -9f, 9f), Mathf.Clamp(-ld.x * 1.4f, -9f, 9f), Mathf.Clamp(-ld.x * 0.6f, -6f, 6f)) * hipK;
        swayRot.Step(swayTarget * 0.6f, 85f, 11f, dt);

        // strafing leans the gun
        strafeLean = Mathf.Lerp(strafeLean, TouchControls.Move.x, dt * 8f);
        Vector3 leanRot = new Vector3(0f, 0f, -strafeLean * 3.5f) * hipK;
        Vector3 leanPos = new Vector3(-strafeLean * 0.006f, 0f, 0f) * hipK;

        Vector3 airPos = grounded ? Vector3.zero : new Vector3(0f, Mathf.Clamp(-player.VerticalVelocity * 0.0045f, -0.04f, 0.04f), 0f);
        float li = player.ConsumeLand();
        if (li > 0f) landDip = Mathf.Max(landDip, Mathf.Clamp(li * 0.0045f, 0f, 0.07f));
        landDip = Mathf.Lerp(landDip, 0f, dt * 9f);

        kickPos.Step(Vector3.zero, 190f, 17f, dt);
        kickRot.Step(Vector3.zero, 190f, 17f, dt);
        trigPull = Mathf.MoveTowards(trigPull, TouchControls.FireHeld ? 0.7f : 0f, dt * 10f);

        // draw: the gun comes up from below with a small flick
        drawT = Mathf.Min(1f, drawT + dt / 0.65f);
        float dw = 1f - Mathf.SmoothStep(0f, 1f, drawT);
        Vector3 drawPos = new Vector3(0.03f, -0.26f, -0.06f) * dw;
        Vector3 drawRot = new Vector3(52f, -16f, 12f) * dw;

        // dash: the gun is thrown back and tilted
        float db = player.DashBlend;
        Vector3 dashPos = new Vector3(0f, -0.025f, -0.05f) * db;
        Vector3 dashRot = new Vector3(-7f, 0f, 9f) * db;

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
        if (Physics.Raycast(camT.position, camT.forward, out h, 1.4f, WorldMask, QueryTriggerInteraction.Ignore)) dist = h.distance;
        wallPull = Mathf.MoveTowards(wallPull, Mathf.Clamp01((1.0f - dist) / 0.6f), dt * 5f);
        Vector3 wallPos = new Vector3(0f, -0.03f, -0.40f) * wallPull * (1f - a);
        Vector3 wallRot = new Vector3(-26f, 18f, 0f) * wallPull * (1f - a);

        Vector3 hipPos = basePos + bob + sprintPos + relPos + kickPos.p + airPos + new Vector3(0f, -landDip, 0f) + wallPos + drawPos + dashPos + leanPos;
        Quaternion hipRot = Quaternion.Euler(baseRot + bobRot + sprintRot + relRot + kickRot.p + swayRot.p + wallRot + drawRot + dashRot + leanRot);
        Vector3 aimPos = adsPos + kickPos.p * 0.6f + new Vector3(0f, -landDip * 0.3f, 0f) + drawPos * 0.5f;
        Quaternion aimRot = adsRot * Quaternion.Euler(kickRot.p * 0.5f + swayRot.p * 0.3f + drawRot * 0.5f);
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

    // ---- hand poses -------------------------------------------------------------------------------------
    HandPose ForePose(float open)
    {
        HandPose p = new HandPose();
        p.C = gun.TransformPoint(parts.ForeCenter);
        p.U = gun.TransformDirection(Vector3.right);
        p.V = gun.TransformDirection(Vector3.up);
        p.W = gun.TransformDirection(Vector3.forward);
        p.HU = parts.ForeHalf.x; p.HV = parts.ForeHalf.y;
        p.Open = open; p.IndexSign = -1f;
        return p;
    }

    HandPose RightGripPose()
    {
        HandPose p = new HandPose();
        p.C = gun.TransformPoint(parts.GripPoint);
        p.W = gun.TransformDirection(parts.GripAxis);
        p.U = gun.TransformDirection(Vector3.forward);
        p.V = gun.TransformDirection(Vector3.left);
        p.HU = parts.GripHalf.y; p.HV = parts.GripHalf.x;
        p.Open = 0f; p.IndexSign = 1f;
        p.UseTrigger = true;
        p.Trigger = gun.TransformPoint(parts.TriggerPoint);
        p.Pull = trigPull;
        return p;
    }

    HandPose MagPose(Vector3 pos, Quaternion rot, float open)
    {
        HandPose p = new HandPose();
        p.C = pos;
        p.U = rot * Vector3.forward;
        p.V = rot * Vector3.right;
        p.W = rot * parts.MagAxis.normalized;
        p.HU = parts.MagHalf.y; p.HV = parts.MagHalf.x;
        p.Open = open; p.IndexSign = 1f;
        return p;
    }

    HandPose HandlePose(Vector3 pos, float open)
    {
        HandPose p = new HandPose();
        p.C = pos;
        p.U = gun.TransformDirection(Vector3.forward);
        p.V = gun.TransformDirection(Vector3.down);
        p.W = gun.TransformDirection(Vector3.right);
        p.HU = 0.014f; p.HV = 0.014f;
        p.Open = open; p.IndexSign = 1f;
        return p;
    }

    void UpdateRig(float dt)
    {
        Quaternion gr = gun.rotation;
        Vector3 magSeat = gun.TransformPoint(parts.MagCenter);
        Vector3 axisW = gun.TransformDirection(parts.MagAxis).normalized;
        HandPose fore = ForePose(0f);
        HandPose lp = fore;

        int oldI = inGun, newI = 1 - inGun;
        bool oldVis = true, newVis = false;
        Vector3 oldPos = magSeat, newPos = magSeat;
        Quaternion oldRot = gr, newRot = gr;

        if (reloading && parts.HasMag)
        {
            float t = reloadT;
            Vector3 pulled = magSeat + axisW * 0.20f;
            Vector3 belt = transform.TransformPoint(new Vector3(-0.22f, -0.30f, 0.20f));
            Vector3 insStart = magSeat + axisW * 0.17f + gr * new Vector3(0f, 0f, -0.015f);
            Vector3 handle = gun.TransformPoint(parts.HandleAnchor) + gun.up * 0.045f;
            Vector3 fwd = gun.forward;
            Quaternion pulledRot = gr * Quaternion.Euler(-10f, 0f, 0f);
            Quaternion beltRot = gr * Quaternion.Euler(-12f, 0f, 0f);

            if (t >= 0.95f && !fell)
            {
                fell = true; fellPos = pulled;
                fellVel = axisW * 0.9f + gr * new Vector3(-0.35f, 0f, 0f);
                fellRot = pulledRot;
            }

            if (t < 0.40f)
            {
                lp = HandPose.Lerp(fore, MagPose(magSeat, gr, 0.5f), Seg(t, 0f, 0.40f), 0.3f);
            }
            else if (t < 0.55f)
            {
                lp = MagPose(magSeat, gr, Mathf.Lerp(0.5f, 0f, Seg(t, 0.40f, 0.52f)));
            }
            else if (t < 0.95f)
            {
                float p = Seg(t, 0.55f, 0.95f);
                Vector3 mp = magSeat + axisW * 0.20f * p;
                oldPos = mp; oldRot = gr * Quaternion.Euler(-10f * Seg(t, 0.50f, 0.65f), 0f, 0f);
                lp = MagPose(mp, oldRot, 0f);
            }
            else if (t < 1.45f)
            {
                HandPose a0 = MagPose(pulled, pulledRot, 0.8f * Seg(t, 0.95f, 1.10f));
                HandPose b0 = MagPose(belt, beltRot, 0.6f);
                lp = HandPose.Lerp(a0, b0, Seg(t, 0.95f, 1.45f), 0.2f);
            }
            else if (t < 1.62f)
            {
                lp = MagPose(belt, beltRot, Mathf.Lerp(0.6f, 0f, Seg(t, 1.45f, 1.58f)));
                newVis = true; newPos = belt; newRot = beltRot;
            }
            else if (t < 2.05f)
            {
                Vector3 mp = Vector3.Lerp(belt, insStart, Seg(t, 1.62f, 2.05f));
                lp = MagPose(mp, beltRot, 0f);
                newVis = true; newPos = mp; newRot = beltRot;
            }
            else if (t < TSeated)
            {
                Vector3 mp = Vector3.Lerp(insStart, magSeat, Seg(t, 2.05f, TSeated));
                Quaternion rr = gr * Quaternion.Euler(Mathf.Lerp(-12f, 0f, Seg(t, 2.15f, TSeated)), 0f, 0f);
                lp = MagPose(mp, rr, 0f);
                newVis = true; newPos = mp; newRot = rr;
            }
            else
            {
                newVis = true; newPos = magSeat; newRot = gr;
                HandPose release = MagPose(magSeat, gr, Mathf.Lerp(0f, 0.7f, Seg(t, 2.45f, 2.60f)));
                if (!reloadEmpty)
                {
                    lp = HandPose.Lerp(release, fore, Seg(t, 2.45f, 2.90f), 0.1f);
                }
                else if (t < 2.85f)
                {
                    lp = HandPose.Lerp(release, HandlePose(handle, 0.5f), Seg(t, 2.45f, 2.85f), 0.1f);
                }
                else if (t < 3.05f)
                {
                    float p = Seg(t, 2.85f, 3.05f);
                    lp = HandlePose(handle - fwd * 0.09f * p, Mathf.Lerp(0.5f, 0f, p));      // rack the bolt back
                }
                else if (t < 3.13f)
                {
                    float p = Seg(t, 3.05f, 3.13f);
                    lp = HandlePose(handle - fwd * 0.09f * (1f - p), 0f);                    // let it slam forward
                }
                else
                {
                    lp = HandPose.Lerp(HandlePose(handle, 0.3f), fore, Seg(t, 3.13f, 3.60f), 0.1f);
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

        lHand.Apply(lp);
        rHand.Apply(RightGripPose());

        // arms: two-bone IK from the shoulders to each wrist
        Vector3 wrR = transform.InverseTransformPoint(rHand.Wrist);
        Vector3 wrL = transform.InverseTransformPoint(lHand.Wrist);
        Vector3 shR = new Vector3(0.20f, -0.23f, -0.06f), shL = new Vector3(-0.21f, -0.23f, -0.06f);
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
