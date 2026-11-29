using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Builds the whole touch HUD in code and turns multi-touch input into game input.
//   left side of the screen  -> floating move stick
//   right side               -> free look (drag)
//   buttons                  -> FIRE (hold), JUMP, RELOAD, SPRINT (toggle), AIM (toggle, aim down sights)
[DefaultExecutionOrder(-100)]
public class TouchControls : MonoBehaviour
{
    public static TouchControls I { get; private set; }
    public static Vector2 Move { get; private set; }
    public static Vector2 LookPixels { get; private set; }
    public static bool FireHeld { get; private set; }
    public static bool SprintHeld { get; private set; }
    public static bool AdsOn { get; private set; }

    static bool jumpQueued, reloadQueued;
    public static bool ConsumeJump() { bool r = jumpQueued; jumpQueued = false; return r; }
    public static bool ConsumeReload() { bool r = reloadQueued; reloadQueued = false; return r; }
    public static void CancelAds() { AdsOn = false; }

    enum Role { None, Joystick, Look, Fire, Jump, Reload, Sprint, Ads }

    readonly Dictionary<int, Role> roles = new Dictionary<int, Role>();
    readonly Vector3[] corners = new Vector3[4];
    readonly Vector2 joyIdle = new Vector2(330f, 290f);   // canvas units
    readonly RectTransform[] crossBars = new RectTransform[4];
    readonly Image[] crossImgs = new Image[4];
    readonly Image[] hitBars = new Image[4];
    Image dotImg;

    Canvas canvas;
    RectTransform joyBase, joyKnob, fireRT, jumpRT, reloadRT, sprintRT, adsRT;
    Image joyBaseImg, joyKnobImg, fireImg, jumpImg, reloadImg, sprintImg, adsImg;
    Text ammoText, fpsText;
    Font font;
    Sprite circle, ring;

    int joyId = -1;
    Vector2 joyCenter;
    bool sprintToggle;
    float spreadTarget, spreadCur, hitTimer, fpsTimer;
    int frames;
    bool hitKill;

    // ---------------------------------------------------------------- setup
    void Awake()
    {
        I = this;
        AdsOn = false;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        circle = MakeCircle(128, 0f);
        ring = MakeCircle(256, 0.93f);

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

        Vector2 BL = new Vector2(0f, 0f), BR = new Vector2(1f, 0f), TL = new Vector2(0f, 1f), TR = new Vector2(1f, 1f), MID = new Vector2(0.5f, 0.5f);

        joyBase = MakeRT("JoyBase", c, BL, joyIdle, new Vector2(300f, 300f));
        joyBaseImg = Img(joyBase, ring, new Color(1f, 1f, 1f, 0.22f));
        joyKnob = MakeRT("JoyKnob", c, BL, joyIdle, new Vector2(130f, 130f));
        joyKnobImg = Img(joyKnob, circle, new Color(1f, 1f, 1f, 0.22f));

        fireRT = Button("Fire", c, BR, new Vector2(-230f, 270f), 220f, "FIRE", out fireImg);
        jumpRT = Button("Jump", c, BR, new Vector2(-480f, 140f), 150f, "JUMP", out jumpImg);
        reloadRT = Button("Reload", c, BR, new Vector2(-480f, 350f), 130f, "RELOAD", out reloadImg);
        sprintRT = Button("Sprint", c, BR, new Vector2(-210f, 520f), 130f, "SPRINT", out sprintImg);
        adsRT = Button("Ads", c, BR, new Vector2(-470f, 560f), 140f, "AIM", out adsImg);

        // crosshair
        for (int i = 0; i < 4; i++)
        {
            var rt = MakeRT("Cross" + i, c, MID, Vector2.zero, i < 2 ? new Vector2(20f, 4f) : new Vector2(4f, 20f));
            crossImgs[i] = Img(rt, circle, new Color(1f, 1f, 1f, 0.9f));
            crossBars[i] = rt;
        }
        var dot = MakeRT("CrossDot", c, MID, Vector2.zero, new Vector2(5f, 5f));
        dotImg = Img(dot, circle, new Color(1f, 1f, 1f, 0.9f));

        // hit marker (4 diagonal ticks)
        for (int i = 0; i < 4; i++)
        {
            float ang = 45f + 90f * i;
            Vector2 dir = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
            var rt = MakeRT("Hit" + i, c, MID, dir * 24f, new Vector2(16f, 4f));
            rt.localRotation = Quaternion.Euler(0f, 0f, ang);
            hitBars[i] = Img(rt, circle, new Color(1f, 1f, 1f, 0f));
        }

        ammoText = Label("Ammo", c, TR, new Vector2(-60f, -70f), new Vector2(520f, 130f), 54, TextAnchor.UpperRight);
        fpsText = Label("Fps", c, TL, new Vector2(40f, -30f), new Vector2(300f, 50f), 26, TextAnchor.UpperLeft);
        fpsText.color = new Color(1f, 1f, 1f, 0.55f);
    }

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

    Image Img(RectTransform rt, Sprite s, Color col)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = s; img.color = col; img.raycastTarget = false;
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
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var sh = rt.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.6f);
        sh.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    RectTransform Button(string name, Transform parent, Vector2 anchor, Vector2 pos, float size, string label, out Image img)
    {
        var rt = MakeRT(name, parent, anchor, pos, new Vector2(size, size));
        img = Img(rt, circle, new Color(1f, 1f, 1f, 0.25f));
        var tr = MakeRT(name + "Label", rt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size * 0.4f));
        var t = tr.gameObject.AddComponent<Text>();
        t.font = font; t.fontSize = Mathf.RoundToInt(size * 0.2f); t.alignment = TextAnchor.MiddleCenter;
        t.color = new Color(1f, 1f, 1f, 0.9f); t.text = label; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return rt;
    }

    static Sprite MakeCircle(int size, float innerFrac)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float r = size / 2f;
        float inner = r * innerFrac;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                float a = Mathf.Clamp01(r - d);
                if (innerFrac > 0f) a *= Mathf.Clamp01(d - inner);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    // ---------------------------------------------------------------- public HUD api
    public void SetAmmo(int mag, int reserve, bool reloading)
    {
        if (reloading) { ammoText.text = "<size=60>RELOADING</size>"; return; }
        string col = mag <= 8 ? "#ff5a4a" : "#ffffff";
        ammoText.text = "<size=110><color=" + col + ">" + mag + "</color></size> <color=#cccccc>/ " + reserve + "</color>";
    }

    public void SetSpread(float px) { spreadTarget = px; }

    public void ShowHit(bool kill) { hitTimer = 0.18f; hitKill = kill; }

    // ---------------------------------------------------------------- input
    bool Hit(RectTransform rt, Vector2 p)
    {
        rt.GetWorldCorners(corners);
        float pad = 18f;
        return p.x >= corners[0].x - pad && p.x <= corners[2].x + pad && p.y >= corners[0].y - pad && p.y <= corners[2].y + pad;
    }

    Role Classify(Vector2 p)
    {
        if (Hit(fireRT, p)) return Role.Fire;
        if (Hit(jumpRT, p)) return Role.Jump;
        if (Hit(reloadRT, p)) return Role.Reload;
        if (Hit(sprintRT, p)) return Role.Sprint;
        if (Hit(adsRT, p)) return Role.Ads;
        if (p.x < Screen.width * 0.42f && joyId == -1) return Role.Joystick;
        return Role.Look;
    }

    void Update()
    {
        float sf = canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
        Move = Vector2.zero; LookPixels = Vector2.zero; FireHeld = false;
        bool joyActive = false, jumpDown = false, reloadDown = false;
        float joyRadius = Screen.height * 0.12f;
        Vector2 knobScreen = Vector2.zero;

        if (Input.touchCount == 0) { roles.Clear(); joyId = -1; }

        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch t = Input.GetTouch(i);
            if (t.phase == TouchPhase.Began)
            {
                Role nr = Classify(t.position);
                roles[t.fingerId] = nr;
                if (nr == Role.Joystick) { joyId = t.fingerId; joyCenter = t.position; }
                else if (nr == Role.Jump) jumpQueued = true;
                else if (nr == Role.Reload) reloadQueued = true;
                else if (nr == Role.Sprint) { sprintToggle = !sprintToggle; if (sprintToggle) AdsOn = false; }
                else if (nr == Role.Ads) AdsOn = !AdsOn;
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
            }
        }

        if (!joyActive) { joyId = -1; sprintToggle = false; }
        SprintHeld = sprintToggle && Move.sqrMagnitude > 0.04f;
        if (SprintHeld) AdsOn = false;

        // ---- visuals
        if (joyActive)
        {
            joyBase.anchoredPosition = joyCenter / sf;
            joyKnob.anchoredPosition = knobScreen / sf;
            joyBaseImg.color = new Color(1f, 1f, 1f, 0.35f);
            joyKnobImg.color = new Color(1f, 1f, 1f, 0.55f);
        }
        else
        {
            joyBase.anchoredPosition = joyIdle;
            joyKnob.anchoredPosition = joyIdle;
            joyBaseImg.color = new Color(1f, 1f, 1f, 0.18f);
            joyKnobImg.color = new Color(1f, 1f, 1f, 0.18f);
        }
        fireImg.color = new Color(1f, 0.35f, 0.3f, FireHeld ? 0.6f : 0.3f);
        jumpImg.color = new Color(1f, 1f, 1f, jumpDown ? 0.55f : 0.25f);
        reloadImg.color = new Color(1f, 1f, 1f, reloadDown ? 0.55f : 0.25f);
        sprintImg.color = sprintToggle ? new Color(0.4f, 0.8f, 1f, 0.6f) : new Color(1f, 1f, 1f, 0.25f);
        adsImg.color = AdsOn ? new Color(0.4f, 0.8f, 1f, 0.6f) : new Color(1f, 1f, 1f, 0.25f);

        spreadCur = Mathf.Lerp(spreadCur, spreadTarget, Time.deltaTime * 14f);
        Vector2[] dirs = { new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f) };
        for (int i = 0; i < 4; i++) crossBars[i].anchoredPosition = dirs[i] * (14f + spreadCur);

        // the sights are the aiming reference while aiming down them
        float ca = 0.9f * (1f - Mathf.Clamp01(WeaponController.AdsBlend * 1.6f));
        for (int i = 0; i < 4; i++) crossImgs[i].color = new Color(1f, 1f, 1f, ca);
        dotImg.color = new Color(1f, 1f, 1f, ca);

        if (hitTimer > 0f) hitTimer -= Time.deltaTime;
        float ha = Mathf.Clamp01(hitTimer / 0.18f);
        Color hc = hitKill ? new Color(1f, 0.25f, 0.2f, ha) : new Color(1f, 1f, 1f, ha);
        for (int i = 0; i < 4; i++) hitBars[i].color = hc;

        frames++; fpsTimer += Time.unscaledDeltaTime;
        if (fpsTimer >= 0.5f) { fpsText.text = Mathf.RoundToInt(frames / fpsTimer) + " FPS"; frames = 0; fpsTimer = 0f; }
    }
}
