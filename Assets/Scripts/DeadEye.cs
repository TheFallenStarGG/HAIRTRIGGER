using System.Collections.Generic;
using UnityEngine;

// Dead Eye: time almost stops, the player marks targets (head or body) by tapping FIRE while aiming near them,
// then taps DEAD EYE again to execute every mark in order. The camera snaps to each mark and the shot is
// guaranteed to land unless solid geometry is in the way. A Dead Eye headshot is an instant kill; outside Dead Eye
// a headshot only does bonus damage (see Enemy.TakeHit).
// The meter fills from kills, headshots, hits and close calls, and drains while targeting.
public class DeadEye : MonoBehaviour
{
    public static DeadEye I { get; private set; }

    public const float MinToUse = 0.15f;
    const float DrainPerSec = 0.085f;
    const int MaxMarks = 8;
    const int WorldMask = ~((1 << 2) | (1 << 8) | (1 << 9));

    public bool Active { get; private set; }       // targeting
    public bool Executing { get; private set; }    // firing the marks
    public float Meter { get; private set; }
    public int MarkCount { get { return marks.Count; } }

    struct Mark { public HitZone Zone; public bool Head; }

    readonly List<Mark> marks = new List<Mark>();
    readonly Vector2[] screen = new Vector2[10];
    readonly bool[] heads = new bool[10];
    PlayerController player;
    WeaponController weapon;
    AudioSource src;
    AudioClip inClip, outClip, markClip, denyClip;
    int execIdx;
    float execTimer, aimTime, tail;

    public void Init(PlayerController p, WeaponController w)
    {
        player = p; weapon = w;
        Meter = 0.3f;
        src = gameObject.AddComponent<AudioSource>();
        src.spatialBlend = 0f; src.playOnAwake = false; src.volume = 0.9f;
        inClip = ProcAudio.DeadEyeIn();
        outClip = ProcAudio.DeadEyeOut();
        markClip = ProcAudio.Mark();
        denyClip = ProcAudio.Click(300f);
    }

    void Awake() { I = this; }

    public void AddMeter(float a) { Meter = Mathf.Clamp01(Meter + a); }
    public void SetMeterAtLeast(float a) { Meter = Mathf.Max(Meter, a); }
    public void ResetMeter() { Meter = 0.3f; }

    public void CancelAll()
    {
        Active = false;
        Executing = false;
        marks.Clear();
        if (TouchControls.I != null) TouchControls.I.SetMarks(screen, heads, 0);
    }

    void Play(AudioClip c, float vol, float pitch)
    {
        src.pitch = pitch;
        src.PlayOneShot(c, vol);
    }

    void Update()
    {
        float rdt = GameTime.RealDt;
        var gm = GameManager.I;
        bool live = gm != null && gm.Active && player != null && !player.Frozen;
        if (!live)
        {
            if (Active || Executing) CancelAll();
            TouchControls.ConsumeDeadEye();
            TouchControls.ConsumeFirePress();
            return;
        }

        if (TouchControls.ConsumeDeadEye() && !Executing)
        {
            if (Active)
            {
                if (marks.Count > 0) BeginExecute();
                else Cancel();
            }
            else TryEnter();
        }

        if (Active)
        {
            Meter = Mathf.Max(0f, Meter - DrainPerSec * rdt);
            if (TouchControls.ConsumeFirePress()) TryMark();
            marks.RemoveAll(m => m.Zone == null || m.Zone.Owner == null || m.Zone.Owner.IsDead);
            if (Meter <= 0f)
            {
                if (marks.Count > 0) BeginExecute();
                else Cancel();
            }
            UpdateMarkUi(0);
        }
        else if (Executing)
        {
            TouchControls.ConsumeFirePress();
            RunExecution(rdt);
        }
        else
        {
            TouchControls.ConsumeFirePress();
        }
    }

    void TryEnter()
    {
        if (Meter < MinToUse || weapon.Ammo <= 0 || weapon.Reloading)
        {
            Play(denyClip, 0.6f, 1f);
            if (TouchControls.I != null)
                TouchControls.I.Popup(weapon.Ammo <= 0 ? "NO AMMO" : (weapon.Reloading ? "RELOADING" : "DEAD EYE NOT READY"), new Color(1f, 0.5f, 0.4f));
            return;
        }
        Active = true;
        marks.Clear();
        Play(inClip, 1f, 1f);
        TouchControls.CancelAds();
    }

    void Cancel()
    {
        Active = false;
        marks.Clear();
        Play(outClip, 0.7f, 1.2f);
        TouchControls.I.SetMarks(screen, heads, 0);
    }

    // eligibility + score of one zone: pixel distance from the crosshair (heads get a bonus), false if it cannot be marked
    bool ScoreZone(HitZone z, bool head, Camera cam, Vector2 center, float assist, out float score)
    {
        score = 0f;
        if (z == null) return false;
        Vector3 p = z.Center;
        Vector3 sp = cam.WorldToScreenPoint(p);
        if (sp.z <= 0.5f) return false;
        float d = Vector2.Distance(new Vector2(sp.x, sp.y), center);
        float lim = head ? assist * 0.8f : assist;
        if (d > lim) return false;
        if (Physics.Linecast(cam.transform.position, p, WorldMask, QueryTriggerInteraction.Ignore)) return false;
        score = head ? d - 30f : d;
        return true;
    }

    void TryMark()
    {
        int cap = Mathf.Min(MaxMarks, weapon.Ammo);
        if (marks.Count >= cap)
        {
            Play(denyClip, 0.5f, 1.2f);
            TouchControls.I.Popup(cap < MaxMarks ? "OUT OF AMMO" : "MAX MARKS", new Color(1f, 0.8f, 0.4f));
            return;
        }
        Camera cam = player.Cam;
        Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        float assist = Screen.height * 0.17f;
        HitZone best = null;
        bool bestHead = false;
        float bestD = float.MaxValue;
        foreach (var e in Enemy.All)
        {
            if (e == null || e.IsDead) continue;
            bool headMarked = false;
            foreach (var m in marks) if (m.Zone == e.HeadZone) headMarked = true;
            float sc;
            if (!headMarked && ScoreZone(e.HeadZone, true, cam, center, assist, out sc) && sc < bestD)
            {
                bestD = sc; best = e.HeadZone; bestHead = true;
            }
            if (ScoreZone(e.BodyZone, false, cam, center, assist, out sc) && sc < bestD)
            {
                bestD = sc; best = e.BodyZone; bestHead = false;
            }
        }
        if (best == null) { Play(denyClip, 0.35f, 1.5f); return; }
        marks.Add(new Mark { Zone = best, Head = bestHead });
        Play(markClip, 0.9f, 1f + marks.Count * 0.06f);
    }

    void BeginExecute()
    {
        Active = false;
        Executing = true;
        execIdx = 0;
        execTimer = 0.12f;
        aimTime = 0f;
        tail = -1f;
        Play(outClip, 1f, 0.8f);
    }

    void RunExecution(float rdt)
    {
        if (execIdx < marks.Count)
        {
            var m = marks[execIdx];
            if (m.Zone == null || m.Zone.Owner == null || m.Zone.Owner.IsDead) { execIdx++; return; }
            Vector3 pt = m.Zone.Center;
            player.AimAt(pt, 24f);
            execTimer -= rdt;
            aimTime += rdt;
            if (execTimer <= 0f && (player.AngleTo(pt) < 5f || aimTime > 0.25f))
            {
                if (weapon.FireAt(pt, m.Zone)) execIdx++;
                else execIdx = marks.Count;      // out of ammo
                execTimer = 0.17f;
                aimTime = 0f;
            }
        }
        else
        {
            if (tail < 0f) tail = 0.5f;
            tail -= rdt;
            if (tail <= 0f) EndExecute();
        }
        UpdateMarkUi(execIdx);
    }

    void EndExecute()
    {
        Executing = false;
        marks.Clear();
        TouchControls.I.SetMarks(screen, heads, 0);
        if (GameManager.I != null) GameManager.I.OnDeadEyeFinished();
    }

    void UpdateMarkUi(int from)
    {
        Camera cam = player.Cam;
        int n = 0;
        for (int i = from; i < marks.Count && n < screen.Length; i++)
        {
            var m = marks[i];
            if (m.Zone == null) continue;
            Vector3 sp = cam.WorldToScreenPoint(m.Zone.Center);
            screen[n] = sp.z > 0f ? new Vector2(sp.x, sp.y) : new Vector2(-500f, -500f);
            heads[n] = m.Head;
            n++;
        }
        TouchControls.I.SetMarks(screen, heads, n);
    }
}
