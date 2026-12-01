using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

public enum EnemyType { Grunt, Shotgunner, Sniper, Heavy, Boss }

// A hit box on an enemy. Every enemy has a body zone and a head zone; the head zone is where Dead Eye one-shots.
public class HitZone : MonoBehaviour
{
    public Enemy Owner;
    public bool Head;
    public float AimUp;      // body zones: aim this far above the collider centre (chest instead of belly)

    public Vector3 Center
    {
        get
        {
            var c = GetComponent<Collider>();
            Vector3 p = c != null ? c.bounds.center : transform.position;
            return p + Vector3.up * AimUp;
        }
    }
}

// A slow, visible, dodgeable bullet. Moves on world time, so it crawls while time is slowed and freezes in Dead Eye.
public class EnemyBullet : MonoBehaviour
{
    public static readonly List<EnemyBullet> All = new List<EnemyBullet>();
    static Material mat;
    const int Mask = ~((1 << 2) | (1 << 8) | (1 << 9));

    Vector3 vel;
    float damage, life;
    bool grazed;

    public static void Spawn(Vector3 pos, Vector3 dir, float speed, float damage, float size)
    {
        if (mat == null) mat = GameMaterials.Unlit(new Color(5f, 1.6f, 0.5f));
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "EnemyBullet";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * size;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        var b = go.AddComponent<EnemyBullet>();
        b.vel = dir.normalized * speed;
        b.damage = damage;
        b.life = 6f;
        var tr = go.AddComponent<TrailRenderer>();
        tr.time = 0.18f;
        tr.startWidth = size * 0.8f;
        tr.endWidth = 0f;
        tr.sharedMaterial = mat;
        tr.shadowCastingMode = ShadowCastingMode.Off;
    }

    public static void ClearAll()
    {
        for (int i = All.Count - 1; i >= 0; i--)
            if (All[i] != null) Destroy(All[i].gameObject);
        All.Clear();
    }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    static float PointSegDist(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
        return Vector3.Distance(p, a + ab * t);
    }

    void Update()
    {
        float dt = GameTime.Dt;
        if (dt <= 0f) return;
        life -= dt;
        if (life <= 0f) { Destroy(gameObject); return; }

        Vector3 from = transform.position;
        Vector3 step = vel * dt;
        float len = step.magnitude;
        if (len < 0.00001f) return;
        Vector3 to = from + step;

        RaycastHit hit;
        if (Physics.Raycast(from, step / len, out hit, len + 0.05f, Mask, QueryTriggerInteraction.Ignore))
        {
            Destroy(gameObject);
            return;
        }

        var gm = GameManager.I;
        if (gm != null && gm.Player != null && gm.Active)
        {
            var pl = gm.Player;
            Vector3 a0 = pl.transform.position + Vector3.up * 0.3f;
            Vector3 a1 = pl.transform.position + Vector3.up * 1.55f;
            float minD = 1e9f;
            for (int i = 0; i <= 2; i++)
                minD = Mathf.Min(minD, PointSegDist(Vector3.Lerp(from, to, i * 0.5f), a0, a1));
            if (minD < 0.42f)
            {
                if (pl.Invulnerable)
                {
                    if (!grazed) { grazed = true; gm.OnGraze(true); }
                }
                else
                {
                    pl.TakeDamage(damage, from);
                    Destroy(gameObject);
                    return;
                }
            }
            else if (minD < 1.1f && !grazed)
            {
                grazed = true;
                gm.OnGraze(false);
            }
        }
        transform.position = to;
    }
}

// One hostile. Uses a NavMeshAgent for movement (baked at runtime by LevelBuilder), telegraphs every attack with a
// laser line so the player can read and dodge it, and does everything on world time (GameTime.Dt).
public class Enemy : MonoBehaviour
{
    public static readonly List<Enemy> All = new List<Enemy>();
    static int charCounter;
    static Material laserMat, flashMat, gunMat;
    static AudioClip shotClip, bossClip;
    const int LosMask = ~((1 << 2) | (1 << 8) | (1 << 9));

    enum Atk { Cool, Tele, Burst }

    public EnemyType Type;
    public int ZoneId;
    public HitZone HeadZone, BodyZone;
    public bool IsDead { get; private set; }
    public bool IsAwake { get; private set; }
    public float Telegraph01 { get; private set; }
    public float HeightScale { get { return k; } }

    // ---- stats
    float hp, maxHp, headMult, speed, height, k, bulletSpeed, bulletDmg, bulletSize, spread, telegraph, lockTime;
    float coolMin, coolMax, rangeLo, rangeHi, burstGap, leadK, turnRate, maxRange;
    int burst, pellets;
    bool stationary;
    Color tint = Color.white;
    string[] gunKeys;
    float gunLen;
    int dropAmmoPct, dropHealthPct;

    // ---- parts
    Transform tr;
    NavMeshAgent agent;
    bool agentOk;
    CharacterAnim anim;
    CharacterRig rig;          // two-handed weapon hold (spine twist + arm IK)
    Transform handBone, gunT, muzzleT;
    LineRenderer laser;
    Transform flashObj;
    float flashObjT;
    readonly List<Material> mats = new List<Material>();
    readonly List<Color> baseCols = new List<Color>();
    bool hasModel;
    float yawAtDeath;

    // ---- state
    Atk atk = Atk.Cool;
    float atkT, shotT, reactDelay, losT, repathT, strafeT, flash, deadT;
    int shotsLeft, attackCount;
    bool hasLos, sum1, sum2, animatedDeath, fanAttack;
    Vector3 aimPos, gunDirCur = Vector3.forward;

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public Vector3 MuzzlePos
    {
        get { return muzzleT != null ? muzzleT.position : transform.position + Vector3.up * 1.4f * k; }
    }

    // ------------------------------------------------------------------ creation
    public static Enemy Spawn(EnemyType type, Vector3 pos, int zoneId)
    {
        NavMeshHit nh;
        if (NavMesh.SamplePosition(pos, out nh, 2.5f, NavMesh.AllAreas)) pos = nh.position;
        var go = new GameObject(type.ToString());
        go.layer = 8;
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, 180f, 0f);   // facing back towards where the player comes from
        var e = go.AddComponent<Enemy>();
        e.Type = type;
        e.ZoneId = zoneId;
        e.Setup();
        return e;
    }

    public static void DestroyZone(int zoneId)
    {
        var copy = new List<Enemy>(All);
        foreach (var e in copy)
            if (e != null && e.ZoneId == zoneId) Destroy(e.gameObject);
    }

    void Setup()
    {
        tr = transform;
        switch (Type)
        {
            case EnemyType.Grunt:
                hp = 100f; headMult = 2.2f; speed = 4.4f; height = 1.8f; bulletSpeed = 26f; bulletDmg = 9f; bulletSize = 0.17f;
                burst = 3; burstGap = 0.13f; spread = 2.2f; telegraph = 0.60f; lockTime = 0.22f; coolMin = 1.3f; coolMax = 2.4f;
                rangeLo = 9f; rangeHi = 17f; leadK = 0.55f; turnRate = 360f; maxRange = 45f;
                tint = new Color(1.0f, 0.55f, 0.50f);
                gunKeys = new[] { "assaultrifle_2", "assaultrifle_1", "assault", "rifle", "smg" }; gunLen = 0.78f;
                dropAmmoPct = 30; dropHealthPct = 8;
                break;
            case EnemyType.Shotgunner:
                hp = 120f; headMult = 2.0f; speed = 6.4f; height = 1.85f; bulletSpeed = 30f; bulletDmg = 8f; bulletSize = 0.13f;
                burst = 1; pellets = 9; burstGap = 0.1f; spread = 6.5f; telegraph = 0.55f; lockTime = 0.25f; coolMin = 1.7f; coolMax = 2.6f;
                rangeLo = 5f; rangeHi = 9f; leadK = 0.3f; turnRate = 420f; maxRange = 16f;
                tint = new Color(1.0f, 0.78f, 0.35f);
                gunKeys = new[] { "shotgun_1", "shotgun", "pump" }; gunLen = 0.85f;
                dropAmmoPct = 40; dropHealthPct = 12;
                break;
            case EnemyType.Sniper:
                hp = 80f; headMult = 2.2f; speed = 0f; height = 1.8f; bulletSpeed = 75f; bulletDmg = 38f; bulletSize = 0.2f;
                burst = 1; burstGap = 0.1f; spread = 0.15f; telegraph = 1.45f; lockTime = 0.45f; coolMin = 2.6f; coolMax = 3.6f;
                rangeLo = 0f; rangeHi = 999f; leadK = 0.9f; turnRate = 240f; maxRange = 90f; stationary = true;
                tint = new Color(0.55f, 0.85f, 1.0f);
                gunKeys = new[] { "sniper_1", "sniper", "rifle" }; gunLen = 1.05f;
                dropAmmoPct = 30; dropHealthPct = 25;
                break;
            case EnemyType.Heavy:
                hp = 300f; headMult = 1.25f; speed = 2.8f; height = 2.05f; bulletSpeed = 24f; bulletDmg = 7f; bulletSize = 0.2f;
                burst = 8; burstGap = 0.09f; spread = 3.6f; telegraph = 0.75f; lockTime = 0.3f; coolMin = 1.5f; coolMax = 2.2f;
                rangeLo = 8f; rangeHi = 14f; leadK = 0.4f; turnRate = 200f; maxRange = 40f;
                tint = new Color(0.55f, 0.58f, 0.65f);
                gunKeys = new[] { "smg_1", "machinegun", "lmg", "smg", "assault" }; gunLen = 0.85f;
                dropAmmoPct = 50; dropHealthPct = 60;
                break;
            default:
                hp = 1600f; headMult = 1.2f; speed = 4.0f; height = 2.5f; bulletSpeed = 27f; bulletDmg = 10f; bulletSize = 0.24f;
                burst = 6; burstGap = 0.10f; spread = 2.6f; telegraph = 0.65f; lockTime = 0.25f; coolMin = 1.1f; coolMax = 1.7f;
                rangeLo = 9f; rangeHi = 16f; leadK = 0.6f; turnRate = 240f; maxRange = 55f;
                tint = new Color(1.0f, 0.82f, 0.30f);
                gunKeys = new[] { "assaultrifle_5", "assaultrifle_4", "assault" }; gunLen = 1.1f;
                dropAmmoPct = 100; dropHealthPct = 100;
                break;
        }
        maxHp = hp;
        speed *= Random.Range(0.93f, 1.07f);
        k = height / 1.8f;

        // ---- hit zones
        var body = new GameObject("Body");
        body.layer = 8;
        body.transform.SetParent(tr, false);
        var cap = body.AddComponent<CapsuleCollider>();
        cap.height = 1.45f * k; cap.radius = 0.34f * k; cap.center = new Vector3(0f, 0.725f * k, 0f);
        BodyZone = body.AddComponent<HitZone>();
        BodyZone.Owner = this; BodyZone.Head = false; BodyZone.AimUp = 0.22f * k;

        var head = new GameObject("Head");
        head.layer = 8;
        head.transform.SetParent(tr, false);
        head.transform.localPosition = new Vector3(0f, 1.62f * k, 0f);
        var sph = head.AddComponent<SphereCollider>();
        sph.radius = 0.19f * k;
        HeadZone = head.AddComponent<HitZone>();
        HeadZone.Owner = this; HeadZone.Head = true;

        // ---- visuals
        try { hasModel = AssetLibrary.TryCharacter(tr, charCounter++, height, out anim, out handBone); }
        catch (System.Exception e) { Debug.LogWarning("Enemy model failed: " + e.Message); hasModel = false; anim = null; }
        if (!hasModel) BuildPrimitiveBody();
        if (hasModel) rig = CharacterRig.Build(tr.Find("Character"));

        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            foreach (var m in r.materials)
            {
                if (m != null && m.HasProperty("_BaseColor")) { mats.Add(m); baseCols.Add(m.GetColor("_BaseColor")); }
            }
            r.shadowCastingMode = ShadowCastingMode.On;
        }
        SetTint(0f);

        BuildGun();

        // ---- navigation
        if (!stationary)
        {
            agent = gameObject.AddComponent<NavMeshAgent>();
            agent.radius = 0.35f * Mathf.Max(1f, k * 0.85f);
            agent.height = height;
            agent.speed = speed;
            agent.acceleration = 40f;
            agent.angularSpeed = 0f;
            agent.updateRotation = false;
            agent.stoppingDistance = 0.3f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            agent.avoidancePriority = Random.Range(30, 70);
            agentOk = agent.isOnNavMesh;
            if (!agentOk) { agent.Warp(tr.position); agentOk = agent.isOnNavMesh; }
            if (agentOk) agent.isStopped = true;
            else agent.enabled = false;
        }
        atkT = Random.Range(0.6f, 1.6f);
    }

    void BuildPrimitiveBody()
    {
        var m = GameMaterials.Lit(new Color(0.55f, 0.55f, 0.55f), 0.2f);
        WeaponController.Prim(PrimitiveType.Capsule, "Torso", tr, new Vector3(0f, 0.75f * k, 0f), Vector3.zero, new Vector3(0.62f * k, 0.72f * k, 0.5f * k), m);
        WeaponController.Prim(PrimitiveType.Sphere, "HeadVis", tr, new Vector3(0f, 1.62f * k, 0f), Vector3.zero, Vector3.one * 0.34f * k, m);
    }

    void BuildGun()
    {
        var root = new GameObject("Gun").transform;
        root.SetParent(tr, false);
        gunT = root;
        Vector3 muzzleLocal = new Vector3(0f, 0f, gunLen * 0.5f);
        GameObject model = null;
        try { model = AssetLibrary.BuildEnemyGun(root, gunKeys, gunLen, out muzzleLocal); }
        catch (System.Exception) { model = null; }
        if (model == null)
        {
            if (gunMat == null) gunMat = GameMaterials.Lit(new Color(0.08f, 0.08f, 0.08f), 0.3f, 0.5f);
            var g = WeaponController.Prim(PrimitiveType.Cube, "GunBox", root, new Vector3(0f, 0f, gunLen * 0.3f), Vector3.zero, new Vector3(0.07f, 0.1f, gunLen), gunMat);
            muzzleLocal = new Vector3(0f, 0f, gunLen * 0.8f);
        }
        muzzleT = new GameObject("Muzzle").transform;
        muzzleT.SetParent(root, false);
        muzzleT.localPosition = muzzleLocal;

        if (laserMat == null) laserMat = GameMaterials.Unlit(new Color(4f, 0.25f, 0.18f));
        var lgo = new GameObject("Laser");
        lgo.transform.SetParent(root, false);
        laser = lgo.AddComponent<LineRenderer>();
        laser.positionCount = 2;
        laser.useWorldSpace = true;
        laser.startWidth = 0.02f; laser.endWidth = 0.02f;
        laser.sharedMaterial = laserMat;
        laser.shadowCastingMode = ShadowCastingMode.Off;
        laser.alignment = LineAlignment.View;
        laser.enabled = false;

        if (flashMat == null) flashMat = GameMaterials.Unlit(new Color(5f, 3.2f, 1.2f));
        flashObj = WeaponController.Prim(PrimitiveType.Sphere, "Flash", muzzleT, Vector3.zero, Vector3.zero, Vector3.one * 0.28f, flashMat);
        flashObj.gameObject.SetActive(false);
    }

    void SetTint(float flashAmt)
    {
        for (int i = 0; i < mats.Count; i++)
        {
            if (mats[i] == null) continue;
            Color c = baseCols[i];
            c = new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, 1f);
            if (flashAmt > 0f) c = Color.Lerp(c, new Color(3f, 3f, 3f, 1f), flashAmt);
            mats[i].SetColor("_BaseColor", c);
        }
    }

    // ------------------------------------------------------------------ control
    public void Wake(float delay)
    {
        if (IsAwake || IsDead) return;
        IsAwake = true;
        reactDelay = delay;
        GameManager.PlaySfx(GameManager.AlertClip, tr.position, 0.5f, Random.Range(0.9f, 1.15f));
    }

    public bool TakeHit(float dmg, bool head, bool deadEye, Vector3 point)
    {
        if (IsDead) return false;
        float d = head ? dmg * headMult : dmg;
        if (head && deadEye) d = Type == EnemyType.Boss ? maxHp * 0.28f : hp + 1f;   // Dead Eye headshot = instant kill
        hp -= d;
        flash = 0.08f;
        if (!IsAwake) Wake(0f);
        var gm = GameManager.I;
        if (gm != null) gm.OnEnemyHit(this, head, deadEye);
        if (hp <= 0f) { Die(head, deadEye); return true; }
        if (anim != null) anim.Hit();
        if (Type == EnemyType.Boss && gm != null)
        {
            float f = hp / maxHp;
            if (!sum1 && f <= 0.66f) { sum1 = true; gm.Summon(ZoneId); }
            if (!sum2 && f <= 0.33f) { sum2 = true; gm.Summon(ZoneId); }
        }
        return false;
    }

    void Die(bool head, bool deadEye)
    {
        IsDead = true;
        Telegraph01 = 0f;
        deadT = 0f;
        yawAtDeath = tr.eulerAngles.y;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        if (agent != null && agent.enabled) agent.enabled = false;
        if (laser != null) laser.enabled = false;
        if (gunT != null) gunT.gameObject.SetActive(false);
        animatedDeath = anim != null && anim.Die();
        SetTint(0f);
        if (GameManager.I != null) GameManager.I.OnEnemyKilled(this, head, deadEye);
        if (Type == EnemyType.Boss) GameManager.PlaySfx(GameManager.BossClip, tr.position, 1f, 1f);
    }

    // chance-based drop, decided by GameManager
    public int AmmoDropPct { get { return dropAmmoPct; } }
    public int HealthDropPct { get { return dropHealthPct; } }

    // ------------------------------------------------------------------ per frame
    void Update()
    {
        float rdt = GameTime.RealDt, dt = GameTime.Dt;
        if (flash > 0f)
        {
            flash -= rdt;
            SetTint(flash > 0f ? Mathf.Clamp01(flash / 0.08f) * 0.8f : 0f);
        }
        if (flashObjT > 0f)
        {
            flashObjT -= rdt;
            if (flashObjT <= 0f && flashObj != null) flashObj.gameObject.SetActive(false);
        }
        if (IsDead) { UpdateDead(dt, rdt); return; }

        var gm = GameManager.I;
        if (gm == null || gm.Player == null) return;
        var pl = gm.Player;
        if (!IsAwake || !gm.Active) { Idle(dt); return; }

        Vector3 myPos = tr.position;
        Vector3 flat = pl.transform.position - myPos; flat.y = 0f;
        float dist = flat.magnitude;

        if (reactDelay > 0f)
        {
            reactDelay -= dt;
            FaceToward(flat, turnRate);
            if (anim != null) anim.Tick(dt, false, true);
            return;
        }

        // line of sight (a few times a second is plenty)
        losT -= rdt;
        if (losT <= 0f)
        {
            losT = 0.15f + Random.value * 0.05f;
            Vector3 eye = myPos + Vector3.up * (1.55f * k);
            Vector3 dd = pl.EyePos - eye;
            hasLos = !Physics.Raycast(eye, dd.normalized, dd.magnitude, LosMask, QueryTriggerInteraction.Ignore);
        }

        // ---- attack state machine
        switch (atk)
        {
            case Atk.Cool:
                atkT -= dt;
                Telegraph01 = 0f;
                if (atkT <= 0f && hasLos && dist < maxRange && dist > 1.5f)
                {
                    atk = Atk.Tele;
                    atkT = telegraph;
                    aimPos = ComputeAim(pl);
                    attackCount++;
                    fanAttack = Type == EnemyType.Boss && attackCount % 3 == 0;
                }
                break;
            case Atk.Tele:
                atkT -= dt;
                Telegraph01 = Mathf.Clamp01(1f - atkT / telegraph);
                if (atkT > lockTime) aimPos = Vector3.Lerp(aimPos, ComputeAim(pl), 1f - Mathf.Exp(-dt * 9f));
                UpdateLaser();
                if (atkT <= 0f)
                {
                    atk = Atk.Burst;
                    shotsLeft = fanAttack ? 1 : burst;
                    shotT = 0f;
                    laser.enabled = false;
                }
                break;
            case Atk.Burst:
                shotT -= dt;
                Telegraph01 = 0f;
                if (shotT <= 0f)
                {
                    FireShot(pl);
                    shotsLeft--;
                    shotT = burstGap;
                    if (shotsLeft <= 0) { atk = Atk.Cool; atkT = Random.Range(coolMin, coolMax); }
                }
                break;
        }

        // ---- movement
        bool moving = false;
        if (agentOk && agent.enabled)
        {
            agent.speed = speed * GameTime.Scale;
            agent.acceleration = 60f * Mathf.Max(GameTime.Scale, 0.05f);
            bool holdPos = atk == Atk.Tele || (atk == Atk.Burst && Type != EnemyType.Heavy && Type != EnemyType.Boss);
            agent.isStopped = holdPos;
            if (!holdPos) Navigate(pl, dist);
            moving = !agent.isStopped && agent.hasPath && !agent.pathPending && agent.remainingDistance > agent.stoppingDistance + 0.35f;
        }

        // ---- facing
        bool engaged = (hasLos && dist < 45f) || atk != Atk.Cool;
        if (engaged || stationary) FaceToward(flat, turnRate);
        else if (agentOk && agent.enabled && agent.desiredVelocity.sqrMagnitude > 0.01f)
        {
            Vector3 dv = agent.desiredVelocity; dv.y = 0f;
            FaceToward(dv, turnRate);
        }

        if (anim != null) anim.Tick(dt, moving, engaged || atk != Atk.Cool);
    }

    void Idle(float dt)
    {
        Telegraph01 = 0f;
        if (laser != null && laser.enabled) laser.enabled = false;
        if (agentOk && agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
        if (anim != null) anim.Tick(dt, false, false);
    }

    void UpdateDead(float dt, float rdt)
    {
        deadT += rdt;
        if (anim != null) anim.Tick(dt, false, false);
        if (!animatedDeath)
        {
            float f = Mathf.Clamp01(deadT * 2.5f);
            tr.rotation = Quaternion.Euler(-85f * f, yawAtDeath, 0f);
        }
        if (deadT > 8f) tr.position += Vector3.down * (rdt * 0.4f);
        if (deadT > 11f) Destroy(gameObject);
    }

    void FaceToward(Vector3 dirFlat, float degPerSec)
    {
        dirFlat.y = 0f;
        if (dirFlat.sqrMagnitude < 0.0001f) return;
        Quaternion want = Quaternion.LookRotation(dirFlat.normalized, Vector3.up);
        tr.rotation = Quaternion.RotateTowards(tr.rotation, want, degPerSec * GameTime.Dt);
    }

    // ------------------------------------------------------------------ navigation
    void Navigate(PlayerController pl, float dist)
    {
        repathT -= GameTime.Dt;
        Vector3 pp = pl.transform.position;

        if (Type == EnemyType.Shotgunner || Type == EnemyType.Heavy)
        {
            // rush the player
            if (repathT <= 0f)
            {
                repathT = 0.35f;
                agent.stoppingDistance = Mathf.Max(0.5f, rangeLo * 0.8f);
                agent.SetDestination(pp);
            }
            return;
        }

        bool good = hasLos && dist >= rangeLo && dist <= rangeHi;
        if (good)
        {
            strafeT -= GameTime.Dt;
            if (strafeT <= 0f)
            {
                strafeT = Random.Range(1.2f, 2.6f);
                Vector3 to = pp - tr.position; to.y = 0f;
                Vector3 perp = Vector3.Cross(Vector3.up, to.normalized) * (Random.value < 0.5f ? -1f : 1f) * Random.Range(2.5f, 4.5f);
                NavMeshHit h;
                if (NavMesh.SamplePosition(tr.position + perp, out h, 2f, NavMesh.AllAreas))
                {
                    agent.stoppingDistance = 0.3f;
                    agent.SetDestination(h.position);
                }
            }
            return;
        }

        if (repathT <= 0f)
        {
            repathT = 0.7f;
            FindCombatSpot(pp);
        }
    }

    // a spot at a good range from the player that has a clear line of fire; the nearest one wins
    void FindCombatSpot(Vector3 pp)
    {
        Vector3 best = pp;
        float bestD = 1e9f;
        bool found = false;
        for (int i = 0; i < 7; i++)
        {
            float ang = Random.Range(0f, 360f) * Mathf.Deg2Rad;
            float r = Random.Range(rangeLo, rangeHi);
            Vector3 cand = pp + new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * r;
            NavMeshHit h;
            if (!NavMesh.SamplePosition(cand, out h, 3f, NavMesh.AllAreas)) continue;
            if (Physics.Linecast(h.position + Vector3.up * 1.6f, pp + Vector3.up * 1.4f, LosMask, QueryTriggerInteraction.Ignore)) continue;
            float d = (h.position - tr.position).sqrMagnitude;
            if (d < bestD) { bestD = d; best = h.position; found = true; }
        }
        agent.stoppingDistance = found ? 0.3f : Mathf.Max(0.5f, rangeLo * 0.8f);
        agent.SetDestination(best);
    }

    // ------------------------------------------------------------------ shooting
    Vector3 ComputeAim(PlayerController pl)
    {
        Vector3 target = pl.transform.position + Vector3.up * 1.15f;
        float d = Vector3.Distance(MuzzlePos, target);
        float tWorld = d / Mathf.Max(1f, bulletSpeed);
        float lead = Mathf.Min(tWorld / Mathf.Max(GameTime.Scale, 0.3f), 0.7f) * leadK;
        Vector3 v = pl.Velocity; v.y = 0f;
        return target + v * lead;
    }

    void UpdateLaser()
    {
        if (laser == null) return;
        Vector3 o = MuzzlePos;
        Vector3 dir = (aimPos - o).normalized;
        float len = Mathf.Min(Vector3.Distance(o, aimPos) * 1.15f + 4f, 90f);
        laser.enabled = true;
        laser.SetPosition(0, o);
        laser.SetPosition(1, o + dir * len);
        float w = Mathf.Lerp(0.012f, 0.045f, Telegraph01);
        laser.startWidth = w; laser.endWidth = w;
    }

    void FireShot(PlayerController pl)
    {
        Vector3 origin = MuzzlePos;
        if (!fanAttack && burst > 1) aimPos = Vector3.Lerp(aimPos, ComputeAim(pl), 0.08f);   // bursts creep after a moving target
        Vector3 baseDir = (aimPos - origin).normalized;

        if (Type == EnemyType.Shotgunner)
        {
            for (int i = 0; i < pellets; i++)
                EnemyBullet.Spawn(origin, Scatter(baseDir, spread), bulletSpeed * Random.Range(0.9f, 1.1f), bulletDmg, bulletSize);
        }
        else if (fanAttack)
        {
            int n = 11;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(-26f, 26f, i / (float)(n - 1));
                Vector3 d = Quaternion.AngleAxis(a, Vector3.up) * baseDir;
                EnemyBullet.Spawn(origin, d, bulletSpeed * 0.9f, bulletDmg * 0.8f, bulletSize);
            }
        }
        else
        {
            EnemyBullet.Spawn(origin, Scatter(baseDir, spread), bulletSpeed, bulletDmg, bulletSize);
        }

        if (shotClip == null) shotClip = ProcAudio.EnemyShot();
        if (bossClip == null) bossClip = ProcAudio.BossShot();
        GameManager.PlaySfx(Type == EnemyType.Boss ? bossClip : shotClip, origin, Type == EnemyType.Sniper ? 1f : 0.7f,
            Type == EnemyType.Sniper ? 0.7f : Random.Range(0.9f, 1.1f));
        if (flashObj != null) { flashObj.gameObject.SetActive(true); flashObjT = 0.05f; }
    }

    static Vector3 Scatter(Vector3 dir, float deg)
    {
        return (dir + Random.insideUnitSphere * Mathf.Tan(deg * Mathf.Deg2Rad)).normalized;
    }

    // The gun is held with both hands (CharacterRig: spine twist + two-bone arm IK) and always points where the
    // enemy is aiming. Falls back to the old hand-attached gun if the arm bones can't be found.
    void LateUpdate()
    {
        if (gunT == null || IsDead) return;
        bool rigOk = rig != null && rig.Ready;
        Vector3 pos;
        if (rigOk) pos = rig.ShoulderPos;
        else if (handBone != null) pos = handBone.position;
        else pos = tr.position + tr.up * (1.25f * k) + tr.right * (0.17f * k) + tr.forward * (0.28f * k);

        var gm = GameManager.I;
        Vector3 want;
        if (atk != Atk.Cool && IsAwake) want = aimPos - pos;
        else if (IsAwake && hasLos && gm != null && gm.Active && gm.Player != null)
            want = gm.Player.transform.position + Vector3.up * 1.15f - pos;      // weapon up while they have a line on you
        else want = tr.forward + Vector3.down * 0.18f;                              // relaxed, gun lowered
        if (want.sqrMagnitude < 0.0001f) want = tr.forward;

        gunDirCur = Vector3.Slerp(gunDirCur, want.normalized, 1f - Mathf.Exp(-GameTime.RealDt * 12f));
        if (rigOk) rig.Pose(gunT, gunDirCur.normalized, k, tr.forward, gunLen);
        else gunT.SetPositionAndRotation(pos, Quaternion.LookRotation(gunDirCur, Vector3.up));
    }
}
