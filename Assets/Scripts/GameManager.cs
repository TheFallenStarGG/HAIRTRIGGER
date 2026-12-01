using System.Collections.Generic;
using UnityEngine;

// World time vs real time. The player, weapon and UI always run on real time; enemies, bullets, casings and
// their animations run on GameTime.Dt, which slows down when the player stands still and almost stops in Dead Eye.
public static class GameTime
{
    public static float Scale = 1f;
    public static float Now;
    public static bool Paused;   // set by GameManager.Pause(): everything running on RealDt/Dt freezes
    public static float RealDt { get { return Paused ? 0f : Mathf.Min(Time.unscaledDeltaTime, 0.05f); } }
    public static float Dt { get { return RealDt * Scale; } }
    public static float AudioPitch { get { return Mathf.Lerp(0.6f, 1f, Mathf.InverseLerp(0.04f, 1f, Scale)); } }
}

public class SpawnDef
{
    public EnemyType Type;
    public Vector3 Pos;
    public SpawnDef(EnemyType t, Vector3 p) { Type = t; Pos = p; }
}

public class Wave
{
    public string Banner = "REINFORCEMENTS";
    public readonly List<SpawnDef> Spawns = new List<SpawnDef>();
    public Wave Add(EnemyType t, float x, float y, float z) { Spawns.Add(new SpawnDef(t, new Vector3(x, y, z))); return this; }
}

// One fight arena. The player entering Trigger starts it, LockBarriers close behind them, enemies arrive in waves,
// and clearing the last wave opens ExitBarriers and moves the checkpoint forward.
public class LevelZone
{
    public int Id;
    public string Name = "";
    public string Objective = "ELIMINATE ALL HOSTILES";
    public Bounds Trigger;
    public Vector3 CheckpointPos;
    public float CheckpointYaw;
    public Vector3 ClearPos;
    public float ClearYaw;
    public bool IsFinal;
    public bool HasReward;
    public Vector3 RewardPos;
    public readonly List<Wave> Waves = new List<Wave>();
    public readonly List<SpawnDef> Summons = new List<SpawnDef>();
    public readonly List<GameObject> LockBarriers = new List<GameObject>();
    public readonly List<GameObject> ExitBarriers = new List<GameObject>();

    // runtime
    public bool Started, Cleared;
    public int WaveIndex;
    public float NextWaveTimer = 1.1f;
    public readonly List<Enemy> Alive = new List<Enemy>();
}

public enum PickupType { Health, Ammo }

public class Pickup : MonoBehaviour
{
    PickupType type;
    float amount, t;
    Vector3 basePos;

    public static Pickup Create(PickupType type, Vector3 pos)
    {
        var go = new GameObject(type + "Pickup");
        go.transform.position = pos;
        var p = go.AddComponent<Pickup>();
        p.type = type;
        p.basePos = pos;
        p.amount = type == PickupType.Health ? 30f : 45f;
        Color col = type == PickupType.Health ? new Color(0.3f, 3.0f, 0.7f) : new Color(3.0f, 2.2f, 0.4f);
        var m = GameMaterials.Unlit(col);
        WeaponController.Prim(PrimitiveType.Cube, "Body", go.transform, Vector3.zero, new Vector3(0f, 45f, 0f), new Vector3(0.38f, 0.38f, 0.38f), m);
        WeaponController.Prim(PrimitiveType.Cube, "Beam", go.transform, new Vector3(0f, 1.3f, 0f), Vector3.zero, new Vector3(0.05f, 2.6f, 0.05f), m);
        if (type == PickupType.Health)
        {
            var w = GameMaterials.Unlit(new Color(2f, 2f, 2f));
            WeaponController.Prim(PrimitiveType.Cube, "CrossA", go.transform, new Vector3(0f, 0f, 0f), new Vector3(0f, 45f, 0f), new Vector3(0.40f, 0.12f, 0.12f), w);
            WeaponController.Prim(PrimitiveType.Cube, "CrossB", go.transform, new Vector3(0f, 0f, 0f), new Vector3(0f, 45f, 0f), new Vector3(0.12f, 0.40f, 0.12f), w);
        }
        return p;
    }

    void Update()
    {
        float rdt = GameTime.RealDt;
        t += rdt;
        transform.Rotate(0f, 120f * rdt, 0f);
        transform.position = basePos + Vector3.up * (0.45f + Mathf.Sin(t * 2.4f) * 0.08f);

        var gm = GameManager.I;
        if (gm == null || gm.Player == null || !gm.Active) return;
        Vector3 d = gm.Player.transform.position + Vector3.up * 0.9f - transform.position;
        if (d.sqrMagnitude > 1.7f * 1.7f) return;
        if (type == PickupType.Health)
        {
            if (gm.Player.Health >= gm.Player.MaxHealth - 0.5f) return;
            gm.Player.Heal(amount);
            if (TouchControls.I != null) TouchControls.I.Popup("+HEALTH", new Color(0.4f, 1f, 0.6f));
        }
        else
        {
            gm.Weapon.AddReserve((int)amount);
            if (TouchControls.I != null) TouchControls.I.Popup("+AMMO", new Color(1f, 0.85f, 0.4f));
        }
        GameManager.PlaySfx(GameManager.PickupClip, transform.position, 0.8f, 1f);
        Destroy(gameObject);
    }
}

// Game flow: main menu -> playing (pausable) -> dead -> retry from checkpoint -> results. Owns time scale,
// scoring, zones, waves, pickups and the HUD feed. Menus themselves live in MenuSystem.
[DefaultExecutionOrder(-50)]
public class GameManager : MonoBehaviour
{
    public static GameManager I { get; private set; }
    public enum State { Title, Playing, Dead, Complete }

    public const float IdleScale = 0.34f;      // world speed while the player stands still
    public const string GameName = "HAIRTRIGGER";
    public const string LevelName = "LEVEL 1  -  DEAD STREET";

    public static AudioClip AlertClip, BossClip, PickupClip;

    public State Mode = State.Title;
    public PlayerController Player;
    public WeaponController Weapon;
    public bool Active { get { return Mode == State.Playing; } }
    public bool Paused { get { return GameTime.Paused; } }

    public int Kills, Headshots, Deaths, ShotsFired, ShotsHit, Score, Combo;
    public float LevelTime;

    List<LevelZone> zones;
    int zoneIdx = -1;
    Bounds extractBounds;
    GameObject beacon;
    bool extractOpen;
    Vector3 startPos, cpPos;
    float startYaw, cpYaw;
    float comboTimer, deadTimer, completeTimer, firePulse, deLook, startGrace;
    int deRunKills;
    string resRank = "", resBody = "";
    bool resShown;
    AudioSource[] sfx;
    int sfxIdx;
    System.Action respawnPickups;
    readonly float[] threatAng = new float[8];
    readonly float[] threatA = new float[8];

    public static GameManager Create(PlayerController p, WeaponController w, List<LevelZone> zones,
        Vector3 startPos, float startYaw, Bounds extract, GameObject beacon, System.Action respawnPickups)
    {
        var go = new GameObject("GameManager");
        var gm = go.AddComponent<GameManager>();
        gm.Player = p; gm.Weapon = w; gm.zones = zones;
        gm.startPos = startPos; gm.startYaw = startYaw;
        gm.cpPos = startPos; gm.cpYaw = startYaw;
        gm.extractBounds = extract; gm.beacon = beacon;
        gm.respawnPickups = respawnPickups;
        gm.Init();
        return gm;
    }

    void Awake() { I = this; }

    void Init()
    {
        AlertClip = ProcAudio.Alert();
        BossClip = ProcAudio.Boom();
        PickupClip = ProcAudio.Pickup();
        sfx = new AudioSource[14];
        for (int i = 0; i < sfx.Length; i++)
        {
            var g = new GameObject("Sfx" + i);
            g.transform.SetParent(transform, false);
            var s = g.AddComponent<AudioSource>();
            s.spatialBlend = 1f; s.playOnAwake = false; s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 4f; s.maxDistance = 70f; s.dopplerLevel = 0f;
            sfx[i] = s;
        }
        if (beacon != null) beacon.SetActive(false);
        foreach (var z in zones) PrepareZone(z);
        if (respawnPickups != null) respawnPickups();

        Player.Teleport(startPos, startYaw);
        Player.Frozen = true;
        TouchControls.InputBlocked = true;
        ShowTitle();
    }

    public static void PlaySfx(AudioClip c, Vector3 pos, float vol, float pitch)
    {
        if (I == null || c == null || I.sfx == null) return;
        var s = I.sfx[I.sfxIdx];
        I.sfxIdx = (I.sfxIdx + 1) % I.sfx.Length;
        s.transform.position = pos;
        s.clip = c;
        s.volume = vol;
        s.pitch = pitch * GameTime.AudioPitch;
        s.Play();
    }

    // ------------------------------------------------------------------ screens
    void ShowTitle()
    {
        Mode = State.Title;
        TouchControls.InputBlocked = true;
        Player.Frozen = true;
        TouchControls.I.HideOverlay();
        TouchControls.I.SetObjective("");
        MenuSystem.I.ShowMain();
    }

    void BeginGame()
    {
        Mode = State.Playing;
        GameTime.Paused = false; Time.timeScale = 1f; AudioListener.pause = false;
        TouchControls.InputBlocked = false;
        Player.Frozen = false;
        TouchControls.I.HideOverlay();
        MenuSystem.I.HideAll();
        Kills = Headshots = Deaths = ShotsFired = ShotsHit = Score = Combo = 0;
        LevelTime = 0f;
        TouchControls.I.Banner(LevelName, new Color(1f, 0.85f, 0.4f), 3f);
        TouchControls.I.SetObjective("ADVANCE");
        Weapon.PlayDraw();
    }

    void CompleteLevel()
    {
        Mode = State.Complete;
        completeTimer = 2.0f;
        resShown = false;
        TouchControls.InputBlocked = true;
        Player.Frozen = true;
        if (DeadEye.I != null) DeadEye.I.CancelAll();
        int acc = ShotsFired > 0 ? Mathf.RoundToInt(100f * ShotsHit / ShotsFired) : 0;
        int rankScore = Score - Deaths * 1500 - Mathf.Max(0, Mathf.RoundToInt(LevelTime - 480f)) * 5;
        resRank = rankScore >= 12000 ? "S" : (rankScore >= 8500 ? "A" : (rankScore >= 5000 ? "B" : "C"));
        int mins = Mathf.FloorToInt(LevelTime / 60f), secs = Mathf.FloorToInt(LevelTime % 60f);
        resBody = "TIME  " + mins + ":" + secs.ToString("00") + "      KILLS  " + Kills + "      HEADSHOTS  " + Headshots
                + "\nACCURACY  " + acc + "%      DEATHS  " + Deaths + "      SCORE  " + Score.ToString("N0");
    }

    // ------------------------------------------------------------------ pause / menu flow (called by MenuSystem + TouchControls)
    public void StartGame() { if (Mode == State.Title) BeginGame(); }

    public void Pause()
    {
        if (Mode != State.Playing || GameTime.Paused) return;
        GameTime.Paused = true;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        TouchControls.InputBlocked = true;
        MenuSystem.I.ShowPause();
    }

    public void Resume()
    {
        if (!GameTime.Paused) return;
        GameTime.Paused = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        TouchControls.InputBlocked = false;
        MenuSystem.I.HideAll();
    }

    public void RestartLevel() { ResetWorld(); BeginGame(); }
    public void QuitToMenu() { ResetWorld(); ShowTitle(); }

    // ------------------------------------------------------------------ zones
    void PrepareZone(LevelZone z)
    {
        z.Alive.Clear();
        z.WaveIndex = 0;
        z.Started = false;
        z.Cleared = false;
        if (z.Waves.Count == 0) return;
        foreach (var s in z.Waves[0].Spawns) z.Alive.Add(Enemy.Spawn(s.Type, s.Pos, z.Id));
    }

    void StartZone(int i, bool retry)
    {
        zoneIdx = i;
        var z = zones[i];
        z.Started = true;
        z.NextWaveTimer = 1.1f;
        cpPos = z.CheckpointPos; cpYaw = z.CheckpointYaw;
        foreach (var b in z.LockBarriers) if (b != null) b.SetActive(true);
        foreach (var e in z.Alive) if (e != null) e.Wake(Random.Range(0.35f, 1.1f));
        TouchControls.I.Banner(retry ? "RETRY" : z.Name, retry ? new Color(1f, 0.4f, 0.3f) : new Color(1f, 0.85f, 0.4f), 2.4f);
        TouchControls.I.SetObjective(z.Objective);
    }

    void SpawnNextWave(LevelZone z)
    {
        z.WaveIndex++;
        var w = z.Waves[z.WaveIndex];
        foreach (var s in w.Spawns)
        {
            var e = Enemy.Spawn(s.Type, s.Pos, z.Id);
            e.Wake(Random.Range(0.2f, 0.7f));
            z.Alive.Add(e);
        }
        TouchControls.I.Banner(w.Banner, new Color(1f, 0.45f, 0.3f), 1.8f);
        PlaySfx(AlertClip, Player.transform.position, 0.9f, 0.8f);
    }

    public void Summon(int zoneId)
    {
        if (zoneId < 0 || zoneId >= zones.Count) return;
        var z = zones[zoneId];
        foreach (var s in z.Summons)
        {
            var e = Enemy.Spawn(s.Type, s.Pos, z.Id);
            e.Wake(Random.Range(0.2f, 0.8f));
            z.Alive.Add(e);
        }
        TouchControls.I.Banner("REINFORCEMENTS", new Color(1f, 0.45f, 0.3f), 2f);
    }

    void ClearZone(LevelZone z)
    {
        z.Cleared = true;
        cpPos = z.ClearPos; cpYaw = z.ClearYaw;
        foreach (var b in z.LockBarriers) if (b != null) b.SetActive(false);
        foreach (var b in z.ExitBarriers) if (b != null) b.SetActive(false);
        if (DeadEye.I != null) DeadEye.I.AddMeter(0.35f);
        Player.Heal(20f);
        if (z.HasReward) Pickup.Create(PickupType.Health, z.RewardPos);
        Score += 1000;
        if (z.IsFinal)
        {
            extractOpen = true;
            if (beacon != null) beacon.SetActive(true);
            TouchControls.I.Banner("TARGET DOWN", new Color(0.5f, 1f, 0.6f), 3f);
            TouchControls.I.SetObjective("REACH THE HELIPAD");
        }
        else
        {
            TouchControls.I.Banner("AREA CLEAR", new Color(0.5f, 1f, 0.6f), 2.4f);
            TouchControls.I.SetObjective("ADVANCE");
        }
    }

    void ResetZone(LevelZone z)
    {
        Enemy.DestroyZone(z.Id);
        z.Alive.Clear();
        foreach (var b in z.LockBarriers) if (b != null) b.SetActive(false);
        PrepareZone(z);
    }

    // ------------------------------------------------------------------ per frame
    void Update()
    {
        // Android back button / Escape: back out of a menu, or pause during play
        if (Input.GetKeyDown(KeyCode.Escape) && !MenuSystem.I.Back() && Mode == State.Playing) Pause();

        float rdt = GameTime.RealDt;
        UpdateTimeScale(rdt);
        GameTime.Now += GameTime.Dt;

        switch (Mode)
        {
            case State.Title:
                break;                                  // the main menu drives this now (MenuSystem -> StartGame)
            case State.Playing:
                UpdatePlaying(rdt);
                break;
            case State.Dead:
                deadTimer -= rdt;
                if (deadTimer <= 0f) Respawn();
                break;
            case State.Complete:
                completeTimer -= rdt;
                if (completeTimer <= 0f && !resShown) { resShown = true; MenuSystem.I.ShowResults(resRank, resBody); }
                break;
        }
        FeedHud(rdt);
    }

    void UpdateTimeScale(float rdt)
    {
        float target;
        var de = DeadEye.I;
        if (Mode == State.Title) target = 1f;
        else if (Mode == State.Dead) target = 0.2f;
        else if (Mode == State.Complete) target = 0.35f;
        else if (de != null && de.Executing) target = 0.16f;
        else if (de != null && de.Active) target = 0.035f;
        else
        {
            float act = TouchControls.Move.magnitude;
            if (Player != null && (Player.IsDashing || !Player.IsGrounded)) act = Mathf.Max(act, 0.9f);
            if (TouchControls.FireHeld) act = Mathf.Max(act, 0.7f);
            act = Mathf.Max(act, firePulse);
            target = Mathf.Lerp(IdleScale, 1f, Mathf.Clamp01(act * 1.5f));
        }
        firePulse = Mathf.Max(0f, firePulse - rdt * 2.5f);
        float rate = target < GameTime.Scale ? 9f : 6f;
        GameTime.Scale = Mathf.Lerp(GameTime.Scale, target, 1f - Mathf.Exp(-rdt * rate));
    }

    void UpdatePlaying(float rdt)
    {
        LevelTime += rdt;
        if (comboTimer > 0f) { comboTimer -= rdt; if (comboTimer <= 0f) Combo = 0; }

        // start the next arena when the player walks into it (the previous one must be cleared)
        if (zoneIdx + 1 < zones.Count)
        {
            var nz = zones[zoneIdx + 1];
            bool prevOk = zoneIdx < 0 || zones[zoneIdx].Cleared;
            if (prevOk && !nz.Started && nz.Trigger.Contains(Player.transform.position + Vector3.up)) StartZone(zoneIdx + 1, false);
        }
        if (zoneIdx >= 0)
        {
            var z = zones[zoneIdx];
            if (z.Started && !z.Cleared) TickZone(z, rdt);
        }
        if (extractOpen && extractBounds.Contains(Player.transform.position + Vector3.up)) CompleteLevel();
    }

    void TickZone(LevelZone z, float rdt)
    {
        z.Alive.RemoveAll(e => e == null || e.IsDead);
        bool more = z.WaveIndex + 1 < z.Waves.Count;
        if (z.Alive.Count <= 1 && more)
        {
            z.NextWaveTimer -= rdt;
            if (z.NextWaveTimer <= 0f) { SpawnNextWave(z); z.NextWaveTimer = 1.1f; }
        }
        else z.NextWaveTimer = 1.1f;
        if (z.Alive.Count == 0 && !more) ClearZone(z);
    }

    // ------------------------------------------------------------------ player events
    public void OnPlayerDied()
    {
        if (Mode != State.Playing) return;
        Mode = State.Dead;
        Deaths++;
        deadTimer = 2.3f;
        Combo = 0;
        Player.Frozen = true;
        if (DeadEye.I != null) DeadEye.I.CancelAll();
        TouchControls.I.ShowOverlay("YOU DIED", "", "", "", new Color(0.35f, 0f, 0f, 0.55f));
    }

    void Respawn()
    {
        bool inFight = zoneIdx >= 0 && zones[zoneIdx].Started && !zones[zoneIdx].Cleared;
        LevelZone z = zoneIdx >= 0 ? zones[zoneIdx] : null;
        EnemyBullet.ClearAll();
        if (inFight)
        {
            ResetZone(z);
            zoneIdx--;                // so the zone starts again as the player lands back in it
        }
        Player.Teleport(cpPos, cpYaw);
        Weapon.OnRespawn();
        if (DeadEye.I != null) DeadEye.I.SetMeterAtLeast(0.35f);
        Mode = State.Playing;
        Player.Frozen = false;
        TouchControls.InputBlocked = false;
        TouchControls.I.HideOverlay();
        if (inFight) StartZone(zoneIdx + 1, true);
    }

    public void PlayerFell()
    {
        Player.Teleport(cpPos, cpYaw);
    }

    // puts the whole level back to its starting state (used by restart + quit to menu)
    void ResetWorld()
    {
        EnemyBullet.ClearAll();
        foreach (var p in FindObjectsOfType<Pickup>()) Destroy(p.gameObject);
        foreach (var z in zones)
        {
            Enemy.DestroyZone(z.Id);
            foreach (var b in z.LockBarriers) if (b != null) b.SetActive(false);
            foreach (var b in z.ExitBarriers) if (b != null) b.SetActive(true);
            PrepareZone(z);
        }
        zoneIdx = -1;
        extractOpen = false;
        resShown = false;
        GameTime.Paused = false; Time.timeScale = 1f; AudioListener.pause = false;
        if (beacon != null) beacon.SetActive(false);
        cpPos = startPos; cpYaw = startYaw;
        if (respawnPickups != null) respawnPickups();
        Player.Teleport(startPos, startYaw);
        Weapon.ResetAll();
        if (DeadEye.I != null) DeadEye.I.ResetMeter();
    }

    // ------------------------------------------------------------------ gameplay events
    public void OnShotFired()
    {
        ShotsFired++;
        firePulse = Mathf.Max(firePulse, 0.6f);
    }

    public void OnEnemyHit(Enemy e, bool head, bool deadEye)
    {
        ShotsHit++;
        if (DeadEye.I != null && !deadEye && !DeadEye.I.Active && !DeadEye.I.Executing)
            DeadEye.I.AddMeter(head ? 0.025f : 0.012f);
    }

    public void OnGraze(bool dodge)
    {
        if (DeadEye.I != null && !DeadEye.I.Executing) DeadEye.I.AddMeter(dodge ? 0.07f : 0.04f);
        Score += dodge ? 50 : 25;
        TouchControls.I.Popup(dodge ? "DODGE" : "CLOSE CALL", new Color(0.5f, 0.9f, 1f));
    }

    public void OnEnemyKilled(Enemy e, bool head, bool deadEye)
    {
        Kills++;
        if (head) Headshots++;
        Combo = Mathf.Min(Combo + 1, 12);
        comboTimer = 4.5f;
        int mult = 1 + Combo / 2;
        int bonus = 0;
        switch (e.Type)
        {
            case EnemyType.Sniper: bonus = 150; break;
            case EnemyType.Shotgunner: bonus = 100; break;
            case EnemyType.Heavy: bonus = 300; break;
            case EnemyType.Boss: bonus = 5000; break;
        }
        int pts = (100 + bonus + (head ? 150 : 0) + (deadEye ? 50 : 0)) * mult;
        Score += pts;
        Player.Heal(head ? 10f : 6f);

        if (DeadEye.I != null && !deadEye && !DeadEye.I.Active && !DeadEye.I.Executing)
            DeadEye.I.AddMeter(head ? 0.14f : 0.09f);
        if (deadEye) deRunKills++;

        string label = deadEye && head ? "DEAD EYE HEADSHOT" : (head ? "HEADSHOT" : (deadEye ? "DEAD EYE" : "KILL"));
        Color col = deadEye ? new Color(1f, 0.8f, 0.3f) : (head ? new Color(1f, 0.85f, 0.2f) : Color.white);
        TouchControls.I.Popup(label + "  +" + pts, col);

        // drops
        Vector3 p = e.transform.position + Vector3.up * 0.2f;
        if (Random.Range(0, 100) < e.HealthDropPct) Pickup.Create(PickupType.Health, p + new Vector3(0.4f, 0f, 0f));
        if (Random.Range(0, 100) < e.AmmoDropPct) Pickup.Create(PickupType.Ammo, p - new Vector3(0.4f, 0f, 0f));
    }

    // Dead Eye hands over its kill count when an execution ends
    public void OnDeadEyeFinished()
    {
        if (deRunKills >= 3)
        {
            int bonus = deRunKills * 150;
            Score += bonus;
            TouchControls.I.Banner("DEAD EYE  x" + deRunKills, new Color(1f, 0.8f, 0.3f), 1.8f);
        }
        deRunKills = 0;
    }

    // ------------------------------------------------------------------ HUD
    void FeedHud(float rdt)
    {
        var hud = TouchControls.I;
        if (hud == null || Player == null) return;
        var de = DeadEye.I;
        hud.SetHealth(Player.Health / Player.MaxHealth);
        hud.SetDashReady(Player.DashReady01);
        if (de != null) hud.SetDeadEye(de.Meter, de.Active, de.MarkCount);
        hud.SetScore(Score, Combo, 1 + Combo / 2, Mathf.Clamp01(comboTimer / 4.5f));

        float want = (de != null && (de.Active || de.Executing)) ? 1f : 0f;
        deLook = Mathf.MoveTowards(deLook, want, rdt * 4f);
        hud.SetDeadEyeLook(deLook);
        float slow = 1f - Mathf.InverseLerp(IdleScale, 1f, GameTime.Scale);
        Bootstrap.ApplyLook(deLook, Mathf.Clamp01(slow) * (1f - deLook));

        // incoming fire arrows
        int n = 0;
        if (Mode == State.Playing && Player.Cam != null)
        {
            Transform ct = Player.Cam.transform;
            Vector3 fwd = ct.forward; fwd.y = 0f;
            foreach (var e in Enemy.All)
            {
                if (n >= threatAng.Length) break;
                if (e == null || e.IsDead || e.Telegraph01 <= 0.01f) continue;
                Vector3 to = e.transform.position - ct.position; to.y = 0f;
                threatAng[n] = Vector3.SignedAngle(fwd, to, Vector3.up);
                threatA[n] = Mathf.Clamp01(0.35f + e.Telegraph01 * 0.65f);
                n++;
            }
        }
        hud.SetThreats(threatAng, threatA, n);
    }
}
