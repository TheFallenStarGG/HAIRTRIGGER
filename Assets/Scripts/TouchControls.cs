using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Builds the whole touch HUD in code and turns multi-touch input into game input.
//   left side of the screen  -> floating move stick
//   right side               -> free look (drag)
//   buttons                  -> FIRE (hold), JUMP, RELOAD, SPRINT (toggle), AIM (toggle), DASH, DEAD EYE, PAUSE
// Button positions/sizes come from GameSettings (editable in Settings -> Edit touch layout).
// Also owns every piece of HUD feedback: health, Dead Eye meter, score/combo, banners, marks, threat arrows,
// damage flashes and the death overlay. Menus live in MenuSystem.
[DefaultExecutionOrder(-100)]
public class TouchControls : MonoBehaviour
{
    public static TouchControls I { get; private set; }
    public static Vector2 Move { get; private set; }
    public static Vector2 LookPixels { get; private set; }
    public static bool FireHeld { get; private set; }
    public static bool SprintHeld { get; private set; }
    public static bool AdsOn { get; private set; }
    public static bool InputBlocked;          // menus / death / results: gameplay input ignored
    public static bool TapThisFrame { get; private set; }

    static bool jumpQueued, reloadQueued, dashQueued, deadEyeQueued, firePressQueued;
    public static bool ConsumeJump() { bool r = jumpQueued; jumpQueued = false; return r; }
    public static bool ConsumeReload() { bool r = reloadQueued; reloadQueued = false; return r; }
    public static bool ConsumeDash() { bool r = dashQueued; dashQueued = false; return r; }
    public static bool ConsumeDeadEye() { bool r = deadEyeQueued; deadEyeQueued = false; return r; }
    public static bool ConsumeFirePress() { bool r = firePressQueued; firePressQueued = false; return r; }
    public static void CancelAds() { AdsOn = false; }

    enum Role { None, Joystick, Look, Fire, Jump, Reload, Sprint, Ads, Dash, DeadEye, Pause }

    class Pad
    {
        public GameSettings.Slot S;
        public RectTransform RT;
        public Image Fill, Rim, Icon, Meter;
        public Color Accent;
    }

    const int MaxMarkUi = 10;
    const int MaxThreatUi = 8;

    readonly Dictionary<int, Role> roles = new Dictionary<int, Role>();
    readonly Dictionary<string, Pad> pads = new Dictionary<string, Pad>();
    readonly Vector3[] corners = new Vector3[4];
    Vector2 joyIdle;                                       // canvas units
    readonly RectTransform[] crossBars = new RectTransform[4];
    readonly Image[] crossImgs = new Image[4];
    readonly Image[] hitBars = new Image[4];
    readonly RectTransform[] markRT = new RectTransform[MaxMarkUi];
    readonly Image[] markImg = new Image[MaxMarkUi];
    readonly Text[] markTxt = new Text[MaxMarkUi];
    readonly RectTransform[] threatRT = new RectTransform[MaxThreatUi];
    readonly Image[] threatImg = new Image[MaxThreatUi];
    Image dotImg;

    Canvas canvas;
    RectTransform hudRT, controlsRT, joyBase, joyKnob;
    CanvasGroup controlsGroup;
    Image joyBaseImg, joyFillImg, joyKnobImg;
    Text deadEyeLabel;
    Text ammoText, fpsText, scoreText, popupText, bannerText, objectiveText, hpLabel;
    Text ovTitle, ovSub, ovBody, ovTap;
    Image ovBg, hurtVig, deVig, hpFill, deFill;
    RectTransform hpFillRT, deFillRT, topBar, bottomBar;
    Font font;
    Sprite circle, ring, white, vignette;

    int joyId = -1;
    Vector2 joyCenter;
    bool sprintToggle;
    float spreadTarget, spreadCur, hitTimer, fpsTimer;
    int frames;
    bool hitKill, hitHead;

    float hurtAlpha, hpFrac = 1f, deMeter, deLook, dashReady = 1f;
    bool deActive, overlayOn;
    int deMarks;
    float bannerT, bannerDur, popupT;
    Color bannerCol = Color.white, popupCol = Color.white;

    // ---------------------------------------------------------------- setup
    void Awake()
    {
        I = this;
        AdsOn = false;
        InputBlocked = true;
        font = UiKit.Font;
        circle = UiKit.Disc; ring = UiKit.Ring; white = UiKit.White; vignette = UiKit.Vignette;

        var cgo = new GameObject("Canvas");
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        Transform c = cgo.transform;

        Vector2 BL = new Vector2(0f, 0f), TL = new Vector2(0f, 1f), TR = new Vector2(1f, 1f), MID = new Vector2(0.5f, 0.5f);

        // ---- full-screen layers (behind everything else)
        deVig = Img(Full("DeadEyeVignette", c), vignette, new Color(1f, 0.72f, 0.3f, 0f));
        hurtVig = Img(Full("HurtVignette", c), vignette, new Color(1f, 0.05f, 0.03f, 0f));

        // ---- cinematic bars for Dead Eye
        topBar = StretchBar("TopBar", c, true, 110f);
        bottomBar = StretchBar("BottomBar", c, false, 110f);

        // ---- everything the player sees while playing lives under "Hud" so menus can hide it in one go
        hudRT = Full("Hud", c);
        Transform h = hudRT;

        // ---- threat arrows (enemy is lining up a shot at you)
        for (int i = 0; i < MaxThreatUi; i++)
        {
            threatRT[i] = MakeRT("Threat" + i, h, MID, Vector2.zero, new Vector2(16f, 70f));
            threatImg[i] = Img(threatRT[i], circle, new Color(1f, 0.15f, 0.1f, 0f));
            threatRT[i].gameObject.SetActive(false);
        }

        // ---- Dead Eye marks
        for (int i = 0; i < MaxMarkUi; i++)
        {
            markRT[i] = MakeRT("Mark" + i, h, BL, Vector2.zero, new Vector2(78f, 78f));
            markImg[i] = Img(markRT[i], ring, new Color(1f, 0.25f, 0.15f, 0.95f));
            var tr = MakeRT("Num", markRT[i], MID, Vector2.zero, new Vector2(78f, 78f));
            var t = tr.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = 34; t.alignment = TextAnchor.MiddleCenter; t.color = Color.white; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            markTxt[i] = t;
            markRT[i].gameObject.SetActive(false);
        }

        // ---- health + dead eye bars (top left)
        var hpBg = MakeRT("HpBg", h, TL, new Vector2(40f, -92f), new Vector2(460f, 34f));
        hpBg.pivot = new Vector2(0f, 1f);
        Img(hpBg, UiKit.RRect(8), new Color(0f, 0f, 0f, 0.55f), true);
        hpFillRT = MakeRT("HpFill", hpBg, MID, Vector2.zero, Vector2.zero);
        StretchFill(hpFillRT);
        hpFill = Img(hpFillRT, UiKit.RRect(8), new Color(0.3f, 1f, 0.5f, 0.95f), true);
        var hpLine = MakeRT("HpLine", hpBg, MID, Vector2.zero, Vector2.zero);
        StretchFill(hpLine);
        Img(hpLine, UiKit.RRectOutline(8, 2f), new Color(1f, 1f, 1f, 0.3f), true);
        hpLabel = Label("HpLabel", hpBg, MID, Vector2.zero, new Vector2(460f, 34f), 24, TextAnchor.MiddleCenter);
        hpLabel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);

        var deBg = MakeRT("DeBg", h, TL, new Vector2(40f, -132f), new Vector2(460f, 14f));
        deBg.pivot = new Vector2(0f, 1f);
        Img(deBg, UiKit.RRect(6), new Color(0f, 0f, 0f, 0.55f), true);
        deFillRT = MakeRT("DeFill", deBg, MID, Vector2.zero, Vector2.zero);
        StretchFill(deFillRT);
        deFill = Img(deFillRT, UiKit.RRect(6), new Color(1f, 0.72f, 0.2f, 0.95f), true);

        // ---- touch controls (own group so the opacity setting only affects these)
        controlsRT = Full("Controls", h);
        controlsGroup = controlsRT.gameObject.AddComponent<CanvasGroup>();
        controlsGroup.blocksRaycasts = false;
        controlsGroup.interactable = false;

        var js = GameSettings.Get("joy");
        joyIdle = js.Pos;
        joyBase = MakeRT("JoyBase", controlsRT, BL, js.Pos, new Vector2(js.Size, js.Size));
        joyFillImg = Img(Full("Fill", joyBase), circle, new Color(0f, 0f, 0f, 0.25f));
        joyBaseImg = Img(Full("Rim", joyBase), ring, new Color(1f, 1f, 1f, 0.22f));
        joyKnob = MakeRT("JoyKnob", controlsRT, BL, js.Pos, new Vector2(js.Size * 0.43f, js.Size * 0.43f));
        joyKnobImg = Img(joyKnob, circle, new Color(1f, 1f, 1f, 0.22f));

        MakePad("fire", new Color(1f, 0.3f, 0.25f));
        MakePad("jump", new Color(0.8f, 0.9f, 1f));
        MakePad("reload", new Color(0.8f, 0.9f, 1f));
        MakePad("sprint", new Color(0.4f, 0.8f, 1f));
        MakePad("ads", new Color(0.4f, 0.8f, 1f));
        MakePad("dash", new Color(0.45f, 0.9f, 1f));
        MakePad("deadeye", new Color(1f, 0.72f, 0.2f));
        MakePad("pause", Color.white);

        // ---- crosshair
        for (int i = 0; i < 4; i++)
        {
            var rt = MakeRT("Cross" + i, h, MID, Vector2.zero, i < 2 ? new Vector2(20f, 4f) : new Vector2(4f, 20f));
            crossImgs[i] = Img(rt, circle, new Color(1f, 1f, 1f, 0.9f));
            crossBars[i] = rt;
        }
        var dot = MakeRT("CrossDot", h, MID, Vector2.zero, new Vector2(5f, 5f));
        dotImg = Img(dot, circle, new Color(1f, 1f, 1f, 0.9f));

        // ---- hit marker (4 diagonal ticks)
        for (int i = 0; i < 4; i++)
        {
            float ang = 45f + 90f * i;
            Vector2 dir = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
            var rt = MakeRT("Hit" + i, h, MID, dir * 24f, new Vector2(16f, 4f));
            rt.localRotation = Quaternion.Euler(0f, 0f, ang);
            hitBars[i] = Img(rt, circle, new Color(1f, 1f, 1f, 0f));
        }

        // ---- text (ammo/score sit below the pause button)
        ammoText = Label("Ammo", h, TR, new Vector2(-60f, -140f), new Vector2(520f, 130f), 54, TextAnchor.UpperRight);
        scoreText = Label("Score", h, TR, new Vector2(-60f, -270f), new Vector2(620f, 120f), 34, TextAnchor.UpperRight);
        fpsText = Label("Fps", h, TL, new Vector2(40f, -30f), new Vector2(300f, 50f), 26, TextAnchor.UpperLeft);
        fpsText.color = new Color(1f, 1f, 1f, 0.55f);

        objectiveText = Label("Objective", h, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(1100f, 60f), 34, TextAnchor.UpperCenter);
        objectiveText.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
        objectiveText.color = new Color(1f, 1f, 1f, 0.9f);

        bannerText = Label("Banner", h, MID, new Vector2(0f, 250f), new Vector2(1500f, 140f), 82, TextAnchor.MiddleCenter);
        bannerText.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);
        bannerText.fontStyle = FontStyle.Bold;
        popupText = Label("Popup", h, MID, new Vector2(0f, -190f), new Vector2(1200f, 80f), 42, TextAnchor.MiddleCenter);
        popupText.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);
        popupText.fontStyle = FontStyle.Bold;

        // ---- death overlay (top-most)
        ovBg = Img(Full("Overlay", c), white, new Color(0f, 0f, 0f, 0.75f));
        ovTitle = Label("OvTitle", c, MID, new Vector2(0f, 170f), new Vector2(1700f, 220f), 150, TextAnchor.MiddleCenter);
        ovSub = Label("OvSub", c, MID, new Vector2(0f, 40f), new Vector2(1500f, 80f), 46, TextAnchor.MiddleCenter);
        ovBody = Label("OvBody", c, MID, new Vector2(0f, -120f), new Vector2(1500f, 260f), 36, TextAnchor.UpperCenter);
        ovTap = Label("OvTap", c, MID, new Vector2(0f, -380f), new Vector2(1500f, 80f), 44, TextAnchor.MiddleCenter);
        foreach (var t in new[] { ovTitle, ovSub, ovBody, ovTap })
        {
            var rt = t.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0.5f, t == ovBody ? 1f : 0.5f);
            t.fontStyle = FontStyle.Bold;
        }
        ovBody.fontStyle = FontStyle.Normal;
        overlayOn = false;
        SetOverlayVisible(false);

        ApplyLayout();
        gameObject.AddComponent<MenuSystem>();
    }

    Pad MakePad(string id, Color accent)
    {
        var s = GameSettings.Get(id);
        var rt = MakeRT(id, controlsRT, GameSettings.AnchorVec(s.Anchor), s.Pos, new Vector2(s.Size, s.Size));
        rt.localScale = Vector3.one * s.Scale;
        var p = new Pad { S = s, RT = rt, Accent = accent };
        UiKit.BuildPad(rt, id, false, out p.Fill, out p.Rim, out p.Icon);
        if (id == "dash" || id == "deadeye")
        {
            p.Meter = Img(Full("Meter", rt), UiKit.RingThick, accent);
            p.Meter.type = Image.Type.Filled;
            p.Meter.fillMethod = Image.FillMethod.Radial360;
            p.Meter.fillOrigin = 2;
            p.Meter.fillClockwise = true;
            p.Meter.fillAmount = 1f;
        }
        if (id == "deadeye")
            deadEyeLabel = UiKit.Txt(rt, "Caption", "", 30, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0f, s.Size * 0.5f + 28f), new Vector2(320f, 40f));
        pads[id] = p;
        return p;
    }

    // re-reads the saved layout + settings (called after the player edits them)
    public void ApplyLayout()
    {
        foreach (var kv in pads)
        {
            var s = GameSettings.Get(kv.Key);
            kv.Value.RT.anchoredPosition = s.Pos;
            kv.Value.RT.localScale = Vector3.one * s.Scale;
        }
        var js = GameSettings.Get("joy");
        joyIdle = js.Pos;
        joyBase.sizeDelta = new Vector2(js.Size, js.Size);
        joyBase.localScale = Vector3.one * js.Scale;
        joyKnob.sizeDelta = new Vector2(js.Size * 0.43f, js.Size * 0.43f);
        joyKnob.localScale = Vector3.one * js.Scale;
        controlsGroup.alpha = GameSettings.Opacity;
        fpsText.gameObject.SetActive(GameSettings.ShowFps);
    }

    public void SetHudVisible(bool on) { hudRT.gameObject.SetActive(on); }

    RectTransform MakeRT(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchor; rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    RectTransform Full(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        return rt;
    }

    void StretchFill(RectTransform rt)
    {
        rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 1f);
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }

    RectTransform StretchBar(string name, Transform parent, bool top, float height)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0f, top ? 1f : 0f);
        rt.anchorMax = new Vector2(1f, top ? 1f : 0f);
        rt.pivot = new Vector2(0.5f, top ? 1f : 0f);
        rt.sizeDelta = new Vector2(0f, height);
        rt.anchoredPosition = new Vector2(0f, top ? height : -height);
        Img(rt, white, Color.black);
        return rt;
    }

    Image Img(RectTransform rt, Sprite s, Color col, bool sliced = false)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = s; img.color = col; img.raycastTarget = false;
        if (sliced) img.type = Image.Type.Sliced;
        return img;
    }

    Text Label(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor align)
    {
        var rt = MakeRT(name, parent, anchor, pos, size);
        if (anchor.x > 0.5f) rt.pivot = new Vector2(1f, anchor.y > 0.5f ? 1f : 0f);
        else rt.pivot = new Vector2(0f, anchor.y > 0.5f ? 1f : 0f);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font; t.fontSize = fontSize; t.alignment = align; t.color = Color.white;
        t.raycastTarget = false;
        t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var sh = rt.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.6f);
        sh.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    // ---------------------------------------------------------------- public HUD api
    public void SetAmmo(int mag, int reserve, bool reloading)
    {
        if (reloading) { ammoText.text = "<size=60>RELOADING</size>"; return; }
        string col = mag <= 8 ? "#ff5a4a" : "#ffffff";
        ammoText.text = "<size=110><color=" + col + ">" + mag + "</color></size> <color=#cccccc>/ " + reserve + "</color>";
    }

    public void SetSpread(float px) { spreadTarget = px; }

    public void ShowHit(bool kill, bool head) { hitTimer = 0.2f; hitKill = kill; hitHead = head; }

    public void SetHealth(float frac) { hpFrac = Mathf.Clamp01(frac); }

    public void SetDeadEye(float meter, bool active, int marks) { deMeter = Mathf.Clamp01(meter); deActive = active; deMarks = marks; }

    // 0..1: how far into Dead Eye the screen is (drives the tint and the cinematic bars)
    public void SetDeadEyeLook(float a) { deLook = Mathf.Clamp01(a); }

    public void SetDashReady(float f) { dashReady = Mathf.Clamp01(f); }

    public void SetScore(int score, int combo, int mult, float comboFrac)
    {
        string s = "<color=#ffffff>SCORE  " + score.ToString("N0") + "</color>";
        if (combo > 0) s += "\n<color=#ffc83a>COMBO x" + mult + "</color>";
        scoreText.text = s;
    }

    public void SetObjective(string text) { objectiveText.text = text; }

    public void Banner(string text, Color col, float duration)
    {
        bannerText.text = text; bannerCol = col; bannerDur = duration; bannerT = duration;
    }

    public void Popup(string text, Color col)
    {
        popupText.text = text; popupCol = col; popupT = 0.9f;
    }

    public void Hurt(float intensity) { hurtAlpha = Mathf.Max(hurtAlpha, 0.35f + 0.55f * Mathf.Clamp01(intensity)); }

    public void SetThreats(float[] anglesDeg, float[] alphas, int n)
    {
        for (int i = 0; i < MaxThreatUi; i++)
        {
            if (i >= n) { if (threatRT[i].gameObject.activeSelf) threatRT[i].gameObject.SetActive(false); continue; }
            if (!threatRT[i].gameObject.activeSelf) threatRT[i].gameObject.SetActive(true);
            float a = anglesDeg[i] * Mathf.Deg2Rad;
            threatRT[i].anchoredPosition = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 340f;
            threatRT[i].localRotation = Quaternion.Euler(0f, 0f, -anglesDeg[i]);
            threatImg[i].color = new Color(1f, 0.15f, 0.1f, Mathf.Clamp01(alphas[i]));
        }
    }

    // screen positions in pixels (origin bottom-left)
    public void SetMarks(Vector2[] screenPx, bool[] head, int n)
    {
        float sf = canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
        float pulse = 1f + 0.08f * Mathf.Sin(Time.unscaledTime * 9f);
        for (int i = 0; i < MaxMarkUi; i++)
        {
            if (i >= n) { if (markRT[i].gameObject.activeSelf) markRT[i].gameObject.SetActive(false); continue; }
            if (!markRT[i].gameObject.activeSelf) markRT[i].gameObject.SetActive(true);
            markRT[i].anchoredPosition = screenPx[i] / sf;
            markRT[i].localScale = Vector3.one * pulse;
            markImg[i].color = head[i] ? new Color(1f, 0.85f, 0.2f, 0.98f) : new Color(1f, 0.25f, 0.15f, 0.95f);
            markTxt[i].text = (i + 1).ToString();
        }
    }

    public void ShowOverlay(string title, string sub, string body, string tap, Color tint)
    {
        ovBg.color = tint;
        ovTitle.text = title; ovSub.text = sub; ovBody.text = body; ovTap.text = tap;
        SetOverlayVisible(true);
        overlayOn = true;
    }

    public void HideOverlay()
    {
        overlayOn = false;
        SetOverlayVisible(false);
    }

    void SetOverlayVisible(bool on)
    {
        ovBg.gameObject.SetActive(on);
        ovTitle.gameObject.SetActive(on);
        ovSub.gameObject.SetActive(on);
        ovBody.gameObject.SetActive(on);
        ovTap.gameObject.SetActive(on);
    }

    // ---------------------------------------------------------------- input
    bool Hit(RectTransform rt, Vector2 p)
    {
        rt.GetWorldCorners(corners);
        float pad = 18f;
        return p.x >= corners[0].x - pad && p.x <= corners[2].x + pad && p.y >= corners[0].y - pad && p.y <= corners[2].y + pad;
    }

    Role Classify(Vector2 p)
    {
        if (Hit(pads["pause"].RT, p)) return Role.Pause;
        if (Hit(pads["fire"].RT, p)) return Role.Fire;
        if (Hit(pads["deadeye"].RT, p)) return Role.DeadEye;
        if (Hit(pads["jump"].RT, p)) return Role.Jump;
        if (Hit(pads["reload"].RT, p)) return Role.Reload;
        if (Hit(pads["dash"].RT, p)) return Role.Dash;
        if (Hit(pads["sprint"].RT, p)) return Role.Sprint;
        if (Hit(pads["ads"].RT, p)) return Role.Ads;
        if (p.x < Screen.width * 0.42f && joyId == -1) return Role.Joystick;
        return Role.Look;
    }

    void SetPad(string id, bool down, bool on)
    {
        Pad p;
        if (!pads.TryGetValue(id, out p)) return;
        Color a = p.Accent;
        if (on) p.Fill.color = new Color(a.r * 0.5f, a.g * 0.5f, a.b * 0.5f, 0.62f);
        else if (down) p.Fill.color = new Color(a.r * 0.45f, a.g * 0.45f, a.b * 0.45f, 0.6f);
        else p.Fill.color = new Color(0f, 0f, 0f, 0.42f);
        p.Rim.color = (on || down) ? new Color(a.r, a.g, a.b, 1f) : new Color(1f, 1f, 1f, 0.72f);
        p.Icon.color = (on || down) ? Color.white : new Color(1f, 1f, 1f, 0.9f);
        p.RT.localScale = Vector3.one * p.S.Scale * (down ? 0.92f : 1f);
    }

    void Update()
    {
        float sf = canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
        float rdt = GameTime.RealDt;
        Move = Vector2.zero; LookPixels = Vector2.zero; FireHeld = false;
        TapThisFrame = false;
        bool joyActive = false, jumpDown = false, reloadDown = false, dashDown = false, deDown = false;
        float joyScale = GameSettings.Get("joy").Scale;
        float joyRadius = Screen.height * 0.12f * joyScale;
        Vector2 knobScreen = Vector2.zero;

        if (Input.touchCount == 0) { roles.Clear(); joyId = -1; }

        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch t = Input.GetTouch(i);
            if (InputBlocked)
            {
                if (t.phase == TouchPhase.Began) TapThisFrame = true;
                continue;
            }
            if (t.phase == TouchPhase.Began)
            {
                Role nr = Classify(t.position);
                roles[t.fingerId] = nr;
                if (nr == Role.Joystick) { joyId = t.fingerId; joyCenter = t.position; }
                else if (nr == Role.Jump) jumpQueued = true;
                else if (nr == Role.Reload) reloadQueued = true;
                else if (nr == Role.Dash) dashQueued = true;
                else if (nr == Role.DeadEye) deadEyeQueued = true;
                else if (nr == Role.Fire) firePressQueued = true;
                else if (nr == Role.Sprint) { sprintToggle = !sprintToggle; if (sprintToggle) AdsOn = false; }
                else if (nr == Role.Ads) AdsOn = !AdsOn;
                else if (nr == Role.Pause) { if (GameManager.I != null) GameManager.I.Pause(); }
            }
            else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
            {
                Role er;
                if (roles.TryGetValue(t.fingerId, out er) && er == Role.Joystick) joyId = -1;
                roles.Remove(t.fingerId);
                continue;
            }

            Role role;
            if (!roles.TryGetValue(t.fingerId, out role)) continue;
            switch (role)
            {
                case Role.Joystick:
                    {
                        joyActive = true;
                        Vector2 off = Vector2.ClampMagnitude(t.position - joyCenter, joyRadius);
                        knobScreen = joyCenter + off;
                        Vector2 v = off / joyRadius;
                        float mag = v.magnitude;
                        Move = mag < 0.1f ? Vector2.zero : v.normalized * ((mag - 0.1f) / 0.9f);
                        break;
                    }
                case Role.Look: LookPixels += t.deltaPosition; break;
                case Role.Fire: FireHeld = true; break;
                case Role.Jump: jumpDown = true; break;
                case Role.Reload: reloadDown = true; break;
                case Role.Dash: dashDown = true; break;
                case Role.DeadEye: deDown = true; break;
            }
        }

        if (InputBlocked)
        {
            roles.Clear(); joyId = -1; sprintToggle = false;
            jumpQueued = reloadQueued = dashQueued = deadEyeQueued = firePressQueued = false;
        }

        if (!joyActive) { joyId = -1; sprintToggle = false; }
        SprintHeld = sprintToggle && Move.sqrMagnitude > 0.04f;
        if (SprintHeld) AdsOn = false;

        // ---- joystick
        if (joyActive)
        {
            joyBase.anchoredPosition = joyCenter / sf;
            joyKnob.anchoredPosition = knobScreen / sf;
            joyBaseImg.color = new Color(1f, 1f, 1f, 0.5f);
            joyFillImg.color = new Color(0f, 0f, 0f, 0.35f);
            joyKnobImg.color = new Color(1f, 1f, 1f, 0.6f);
        }
        else
        {
            joyBase.anchoredPosition = joyIdle;
            joyKnob.anchoredPosition = joyIdle;
            joyBaseImg.color = new Color(1f, 1f, 1f, 0.28f);
            joyFillImg.color = new Color(0f, 0f, 0f, 0.22f);
            joyKnobImg.color = new Color(1f, 1f, 1f, 0.3f);
        }

        // ---- buttons
        SetPad("fire", FireHeld, false);
        SetPad("jump", jumpDown, false);
        SetPad("reload", reloadDown, false);
        SetPad("sprint", false, sprintToggle);
        SetPad("ads", false, AdsOn);
        SetPad("dash", dashDown, false);
        SetPad("deadeye", deDown, deActive);
        SetPad("pause", false, false);

        if (!FireHeld) pads["fire"].Rim.color = new Color(1f, 0.35f, 0.3f, 0.95f);

        var dash = pads["dash"];
        dash.Meter.fillAmount = dashReady;
        dash.Meter.color = new Color(0.45f, 0.9f, 1f, dashReady >= 1f ? 0.95f : 0.55f);
        dash.Icon.color = new Color(1f, 1f, 1f, dashReady >= 1f ? 0.95f : 0.45f);

        var de = pads["deadeye"];
        bool deReady = deMeter >= 0.15f;
        de.Meter.fillAmount = deMeter;
        float dePulse = deActive ? 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 10f) : (deReady ? 0.95f : 0.6f);
        de.Meter.color = new Color(1f, 0.72f, 0.2f, dePulse);
        de.Icon.color = new Color(1f, 1f, 1f, (deReady || deActive) ? 0.95f : 0.45f);
        if (!deDown && !deActive) de.Rim.color = deReady ? new Color(1f, 0.72f, 0.2f, 0.95f) : new Color(1f, 1f, 1f, 0.5f);
        deadEyeLabel.text = deActive ? (deMarks > 0 ? "EXECUTE" : "CANCEL") : "";

        // ---- crosshair
        spreadCur = Mathf.Lerp(spreadCur, spreadTarget, rdt * 14f);
        Vector2[] dirs = { new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f) };
        for (int i = 0; i < 4; i++) crossBars[i].anchoredPosition = dirs[i] * (14f + spreadCur);
        float ca = 0.9f * (1f - Mathf.Clamp01(WeaponController.AdsBlend * 1.6f));
        if (deLook > 0.5f) ca = 0.95f;
        Color cc = deLook > 0.5f ? new Color(1f, 0.8f, 0.3f, ca) : new Color(1f, 1f, 1f, ca);
        for (int i = 0; i < 4; i++) crossImgs[i].color = cc;
        dotImg.color = cc;

        if (hitTimer > 0f) hitTimer -= rdt;
        float ha = Mathf.Clamp01(hitTimer / 0.2f);
        Color hc = hitHead ? new Color(1f, 0.85f, 0.2f, ha) : (hitKill ? new Color(1f, 0.25f, 0.2f, ha) : new Color(1f, 1f, 1f, ha));
        for (int i = 0; i < 4; i++) hitBars[i].color = hc;

        // ---- health / dead eye bars
        hpFillRT.anchorMax = new Vector2(Mathf.Max(0.02f, hpFrac), 1f);
        hpFill.color = Color.Lerp(new Color(1f, 0.2f, 0.15f, 0.95f), new Color(0.3f, 1f, 0.5f, 0.95f), Mathf.Clamp01(hpFrac * 1.4f));
        hpLabel.text = Mathf.CeilToInt(hpFrac * 100f).ToString();
        deFillRT.anchorMax = new Vector2(Mathf.Max(0.02f, deMeter), 1f);
        float glow = deActive ? 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 10f) : 0.95f;
        deFill.color = new Color(1f, deActive ? 0.85f : 0.72f, deActive ? 0.4f : 0.2f, glow);

        // ---- screen flashes + cinematic bars
        hurtAlpha = Mathf.MoveTowards(hurtAlpha, 0f, rdt * 1.4f);
        float low = Mathf.Clamp01((0.3f - hpFrac) / 0.3f) * (0.22f + 0.12f * Mathf.Sin(Time.unscaledTime * 6f));
        hurtVig.color = new Color(1f, 0.05f, 0.03f, Mathf.Max(hurtAlpha, low));
        deVig.color = new Color(1f, 0.72f, 0.3f, deLook * 0.6f);
        topBar.anchoredPosition = new Vector2(0f, 110f * (1f - deLook));
        bottomBar.anchoredPosition = new Vector2(0f, -110f * (1f - deLook));

        // ---- banner + popup
        if (bannerT > 0f)
        {
            bannerT -= rdt;
            float life = Mathf.Clamp01(bannerT / Mathf.Max(0.01f, bannerDur));
            float fade = Mathf.Clamp01(bannerT / 0.5f);
            float pop = 1f + Mathf.Clamp01((life - 0.9f) * 10f) * 0.3f;
            bannerText.color = new Color(bannerCol.r, bannerCol.g, bannerCol.b, fade);
            bannerText.transform.localScale = Vector3.one * pop;
        }
        else bannerText.color = new Color(1f, 1f, 1f, 0f);
        if (popupT > 0f)
        {
            popupT -= rdt;
            float a = Mathf.Clamp01(popupT / 0.4f);
            popupText.color = new Color(popupCol.r, popupCol.g, popupCol.b, a);
            popupText.rectTransform.anchoredPosition = new Vector2(0f, -190f + (0.9f - popupT) * 30f);
        }
        else popupText.color = new Color(1f, 1f, 1f, 0f);

        if (overlayOn) ovTap.color = new Color(1f, 1f, 1f, 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4f));

        if (GameSettings.ShowFps)
        {
            frames++; fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= 0.5f) { fpsText.text = Mathf.RoundToInt(frames / fpsTimer) + " FPS"; frames = 0; fpsTimer = 0f; }
        }
    }
}
