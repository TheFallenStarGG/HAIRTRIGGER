using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Main menu, pause menu, settings, touch-layout editor and results screen. Created by TouchControls.
public class MenuSystem : MonoBehaviour
{
    public static MenuSystem I { get; private set; }
    enum Page { None, Main, Pause, Settings, Layout, Results }

    static readonly Vector2 Mid = new Vector2(0.5f, 0.5f), Left = new Vector2(0f, 0.5f);

    Canvas canvas;
    RectTransform main, pause, settings, layout, results, layoutRoot;
    Page cur = Page.None, settingsFrom = Page.Main;
    Text pauseStats, resRank, resBody, fpsLabel, sizeLabel, sensVal, opacVal, volVal;
    Slider sensSl, opacSl, volSl;
    readonly Dictionary<string, LayoutProxy> proxies = new Dictionary<string, LayoutProxy>();
    string selected = "fire";

    public float ScaleFactor { get { return canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f; } }

    void Awake()
    {
        I = this;
        var cgo = new GameObject("MenuCanvas");
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        cgo.AddComponent<GraphicRaycaster>();

        if (FindObjectOfType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();   // works with the legacy Input class the game already uses
        }

        BuildMain(); BuildPause(); BuildSettings(); BuildLayout(); BuildResults();
        Show(Page.None);
    }

    RectTransform NewPage(string name) { return UiKit.Stretch(name, canvas.transform); }

    // ------------------------------------------------------------ public api
    public void ShowMain() { Show(Page.Main); }
    public void ShowPause() { Show(Page.Pause); }
    public void HideAll() { Show(Page.None); }
    public void ShowResults(string rank, string body)
    {
        resRank.text = rank; resBody.text = body;
        Show(Page.Results);
    }

    // Android back button / Escape. Returns true when a menu handled it.
    public bool Back()
    {
        switch (cur)
        {
            case Page.Settings: GameSettings.Save(); Show(settingsFrom); return true;
            case Page.Layout: GameSettings.Save(); TouchControls.I.ApplyLayout(); Show(Page.Settings); return true;
            case Page.Pause: GameManager.I.Resume(); return true;
        }
        return false;
    }

    void Show(Page p)
    {
        cur = p;
        main.gameObject.SetActive(p == Page.Main);
        pause.gameObject.SetActive(p == Page.Pause);
        settings.gameObject.SetActive(p == Page.Settings);
        layout.gameObject.SetActive(p == Page.Layout);
        results.gameObject.SetActive(p == Page.Results);
        if (p == Page.Settings) SyncSettings();
        if (p == Page.Pause) UpdatePauseStats();
        if (p == Page.Layout) RefreshProxies();
        if (TouchControls.I != null) TouchControls.I.SetHudVisible(p == Page.None || p == Page.Pause);
    }

    void OpenSettings(Page from) { settingsFrom = from; Show(Page.Settings); }

    // ------------------------------------------------------------ main menu
    void BuildMain()
    {
        main = NewPage("Main");
        UiKit.Img(UiKit.Stretch("Shade", main), UiKit.Vignette, new Color(0f, 0f, 0f, 0.7f));
        var panel = UiKit.Stretch("Panel", main);
        panel.anchorMax = new Vector2(0.44f, 1f);
        UiKit.Img(panel, UiKit.White, new Color(0.02f, 0.025f, 0.04f, 0.88f));
        var edge = UiKit.Stretch("Edge", panel);
        edge.anchorMin = new Vector2(1f, 0f);
        edge.offsetMin = new Vector2(-6f, 0f);
        UiKit.Img(edge, UiKit.White, UiKit.Accent);

        UiKit.Txt(panel, "Title", "HAIR<color=#FFB021>TRIGGER</color>", 104, TextAnchor.MiddleLeft, Left, new Vector2(510f, 230f), new Vector2(840f, 150f));
        var sub = UiKit.Txt(panel, "Sub", "LEVEL 1  -  DEAD STREET", 32, TextAnchor.MiddleLeft, Left, new Vector2(440f, 140f), new Vector2(700f, 50f));
        sub.color = new Color(1f, 1f, 1f, 0.55f);
        var bar = UiKit.RT("Bar", panel, Left, new Vector2(160f, 95f), new Vector2(140f, 6f));
        UiKit.Img(bar, UiKit.White, UiKit.Accent);

        UiKit.Btn(panel, "PLAY", Left, new Vector2(370f, 10f), new Vector2(560f, 100f), true, () => GameManager.I.StartGame());
        UiKit.Btn(panel, "SETTINGS", Left, new Vector2(370f, -110f), new Vector2(560f, 100f), false, () => OpenSettings(Page.Main));
        UiKit.Btn(panel, "QUIT", Left, new Vector2(370f, -230f), new Vector2(560f, 100f), false, () => Application.Quit());

        var hint = UiKit.Txt(panel, "Hint", "STAND STILL TO SLOW TIME  -  MOVE TO SPEED IT UP\nFILL THE DEAD EYE METER, MARK TARGETS, EXECUTE", 24,
            TextAnchor.UpperLeft, Left, new Vector2(470f, -400f), new Vector2(760f, 90f), false, true);
        hint.color = new Color(1f, 1f, 1f, 0.45f);
    }

    // ------------------------------------------------------------ pause
    void BuildPause()
    {
        pause = NewPage("Pause");
        UiKit.Img(UiKit.Stretch("Dim", pause), UiKit.White, new Color(0f, 0f, 0f, 0.6f), false, true);
        var panel = UiKit.Panel(pause, "Panel", new Vector2(700f, 700f));
        UiKit.Txt(panel, "Title", "PAUSED", 84, TextAnchor.MiddleCenter, Mid, new Vector2(0f, 265f), new Vector2(600f, 100f));
        pauseStats = UiKit.Txt(panel, "Stats", "", 30, TextAnchor.MiddleCenter, Mid, new Vector2(0f, 190f), new Vector2(640f, 44f), false);
        pauseStats.color = new Color(1f, 1f, 1f, 0.65f);
        var sz = new Vector2(520f, 96f);
        UiKit.Btn(panel, "RESUME", Mid, new Vector2(0f, 80f), sz, true, () => GameManager.I.Resume());
        UiKit.Btn(panel, "RESTART LEVEL", Mid, new Vector2(0f, -32f), sz, false, () => GameManager.I.RestartLevel(), 36);
        UiKit.Btn(panel, "SETTINGS", Mid, new Vector2(0f, -144f), sz, false, () => OpenSettings(Page.Pause));
        UiKit.Btn(panel, "QUIT TO MENU", Mid, new Vector2(0f, -256f), sz, false, () => GameManager.I.QuitToMenu(), 36);
    }

    void UpdatePauseStats()
    {
        var gm = GameManager.I;
        if (gm == null) return;
        int m = Mathf.FloorToInt(gm.LevelTime / 60f), s = Mathf.FloorToInt(gm.LevelTime % 60f);
        pauseStats.text = "KILLS " + gm.Kills + "     SCORE " + gm.Score.ToString("N0") + "     TIME " + m + ":" + s.ToString("00");
    }

    // ------------------------------------------------------------ results
    void BuildResults()
    {
        results = NewPage("Results");
        UiKit.Img(UiKit.Stretch("Dim", results), UiKit.White, new Color(0f, 0f, 0f, 0.7f), false, true);
        var panel = UiKit.Panel(results, "Panel", new Vector2(900f, 760f));
        UiKit.Txt(panel, "Title", "LEVEL COMPLETE", 70, TextAnchor.MiddleCenter, Mid, new Vector2(0f, 290f), new Vector2(840f, 90f));
        var cap = UiKit.Txt(panel, "RankCap", "RANK", 30, TextAnchor.MiddleCenter, Mid, new Vector2(0f, 215f), new Vector2(300f, 40f));
        cap.color = new Color(1f, 1f, 1f, 0.55f);
        resRank = UiKit.Txt(panel, "Rank", "S", 220, TextAnchor.MiddleCenter, Mid, new Vector2(0f, 95f), new Vector2(400f, 260f));
        resRank.color = UiKit.Accent;
        resBody = UiKit.Txt(panel, "Body", "", 34, TextAnchor.MiddleCenter, Mid, new Vector2(0f, -120f), new Vector2(820f, 160f), false, true);
        UiKit.Btn(panel, "PLAY AGAIN", Mid, new Vector2(-210f, -285f), new Vector2(380f, 96f), true, () => GameManager.I.RestartLevel(), 36);
        UiKit.Btn(panel, "MAIN MENU", Mid, new Vector2(210f, -285f), new Vector2(380f, 96f), false, () => GameManager.I.QuitToMenu(), 36);
    }

    // ------------------------------------------------------------ settings
    Slider AddSlider(RectTransform parent, string label, float x, float y, float min, float max, Action<float> onChange, out Text valueText)
    {
        UiKit.Txt(parent, label + "L", label, 30, TextAnchor.MiddleLeft, Mid, new Vector2(x, y + 50f), new Vector2(560f, 44f));
        valueText = UiKit.Txt(parent, label + "V", "", 30, TextAnchor.MiddleRight, Mid, new Vector2(x, y + 50f), new Vector2(560f, 44f));
        valueText.color = UiKit.Accent;
        return UiKit.Sld(parent, new Vector2(x, y), 560f, min, max, min, onChange);
    }

    void BuildSettings()
    {
        settings = NewPage("Settings");
        UiKit.Img(UiKit.Stretch("Dim", settings), UiKit.White, new Color(0f, 0f, 0f, 0.72f), false, true);
        var panel = UiKit.Panel(settings, "Panel", new Vector2(1400f, 860f));
        UiKit.Txt(panel, "Title", "SETTINGS", 70, TextAnchor.MiddleCenter, Mid, new Vector2(0f, 350f), new Vector2(800f, 90f));

        var h1 = UiKit.Txt(panel, "H1", "CONTROLS & AUDIO", 26, TextAnchor.MiddleLeft, Mid, new Vector2(-360f, 270f), new Vector2(560f, 36f));
        h1.color = UiKit.Accent;
        var h2 = UiKit.Txt(panel, "H2", "INTERFACE", 26, TextAnchor.MiddleLeft, Mid, new Vector2(360f, 270f), new Vector2(560f, 36f));
        h2.color = UiKit.Accent;

        sensSl = AddSlider(panel, "LOOK SENSITIVITY", -360f, 150f, 0.3f, 2.5f, v => { GameSettings.Sensitivity = v; sensVal.text = v.ToString("0.00") + "x"; }, out sensVal);
        opacSl = AddSlider(panel, "BUTTON OPACITY", -360f, 0f, 0.3f, 1f, v =>
        {
            GameSettings.Opacity = v; opacVal.text = Mathf.RoundToInt(v * 100f) + "%";
            if (TouchControls.I != null) TouchControls.I.ApplyLayout();
        }, out opacVal);
        volSl = AddSlider(panel, "MASTER VOLUME", -360f, -150f, 0f, 1f, v =>
        {
            GameSettings.Volume = v; GameSettings.Apply(); volVal.text = Mathf.RoundToInt(v * 100f) + "%";
        }, out volVal);

        var fpsBtn = UiKit.Btn(panel, "FPS", Mid, new Vector2(360f, 170f), new Vector2(560f, 90f), false, () =>
        {
            GameSettings.ShowFps = !GameSettings.ShowFps;
            SyncFpsLabel();
            TouchControls.I.ApplyLayout();
        }, 32);
        fpsLabel = fpsBtn.GetComponentInChildren<Text>();
        UiKit.Btn(panel, "EDIT TOUCH LAYOUT", Mid, new Vector2(360f, 50f), new Vector2(560f, 90f), false, () => Show(Page.Layout), 32);
        UiKit.Btn(panel, "RESET LAYOUT", Mid, new Vector2(360f, -70f), new Vector2(560f, 90f), false, () =>
        {
            GameSettings.ResetLayout(); GameSettings.Save(); TouchControls.I.ApplyLayout();
        }, 32);

        UiKit.Btn(panel, "BACK", Mid, new Vector2(0f, -340f), new Vector2(420f, 90f), true, () => Back());
    }

    void SyncFpsLabel() { fpsLabel.text = "SHOW FPS COUNTER:  " + (GameSettings.ShowFps ? "ON" : "OFF"); }

    void SyncSettings()
    {
        sensSl.SetValueWithoutNotify(GameSettings.Sensitivity); sensVal.text = GameSettings.Sensitivity.ToString("0.00") + "x";
        opacSl.SetValueWithoutNotify(GameSettings.Opacity); opacVal.text = Mathf.RoundToInt(GameSettings.Opacity * 100f) + "%";
        volSl.SetValueWithoutNotify(GameSettings.Volume); volVal.text = Mathf.RoundToInt(GameSettings.Volume * 100f) + "%";
        SyncFpsLabel();
    }

    // ------------------------------------------------------------ touch layout editor
    void BuildLayout()
    {
        layout = NewPage("Layout");
        UiKit.Img(UiKit.Stretch("Dim", layout), UiKit.White, new Color(0f, 0f, 0f, 0.6f));
        layoutRoot = UiKit.Stretch("Proxies", layout);
        foreach (var s in GameSettings.Slots) BuildProxy(s);

        var top = UiKit.RT("Bar", layout, new Vector2(0.5f, 1f), new Vector2(0f, -100f), new Vector2(1000f, 100f));
        UiKit.Btn(top, "-", Mid, new Vector2(-420f, 0f), new Vector2(90f, 84f), false, () => Resize(-0.1f), 56);
        sizeLabel = UiKit.Txt(top, "Size", "", 32, TextAnchor.MiddleCenter, Mid, new Vector2(-260f, 0f), new Vector2(230f, 50f));
        UiKit.Btn(top, "+", Mid, new Vector2(-100f, 0f), new Vector2(90f, 84f), false, () => Resize(0.1f), 56);
        UiKit.Btn(top, "RESET", Mid, new Vector2(90f, 0f), new Vector2(200f, 84f), false, () =>
        {
            GameSettings.ResetLayout(); RefreshProxies();
        }, 32);
        UiKit.Btn(top, "DONE", Mid, new Vector2(330f, 0f), new Vector2(260f, 84f), true, () => Back(), 36);

        var help = UiKit.Txt(layout, "Help", "DRAG A BUTTON TO MOVE IT  -  TAP IT, THEN USE  -  AND  +  TO RESIZE", 28,
            TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(1500f, 44f), false);
        help.color = new Color(1f, 1f, 1f, 0.7f);
    }

    void BuildProxy(GameSettings.Slot s)
    {
        var rt = UiKit.RT(s.Id, layoutRoot, GameSettings.AnchorVec(s.Anchor), s.Pos, new Vector2(s.Size, s.Size));
        rt.localScale = Vector3.one * s.Scale;
        Image fill, rim, icon;
        if (s.Id == "joy")
        {
            fill = UiKit.Img(UiKit.Stretch("Fill", rt), UiKit.Disc, new Color(0f, 0f, 0f, 0.3f), false, true);
            rim = UiKit.Img(UiKit.Stretch("Rim", rt), UiKit.Ring, new Color(1f, 1f, 1f, 0.6f));
            var k = UiKit.RT("Knob", rt, Mid, Vector2.zero, new Vector2(s.Size * 0.43f, s.Size * 0.43f));
            icon = UiKit.Img(k, UiKit.Disc, new Color(1f, 1f, 1f, 0.35f));
        }
        else UiKit.BuildPad(rt, s.Id, true, out fill, out rim, out icon);
        UiKit.Txt(rt, "Name", s.Name, 26, TextAnchor.MiddleCenter, Mid, new Vector2(0f, -(s.Size * 0.5f + 24f)), new Vector2(300f, 36f));
        var p = rt.gameObject.AddComponent<LayoutProxy>();
        p.Init(this, s, rt, rim);
        proxies[s.Id] = p;
    }

    void RefreshProxies()
    {
        foreach (var kv in proxies)
        {
            var s = GameSettings.Get(kv.Key);
            kv.Value.rt.anchoredPosition = s.Pos;
            kv.Value.rt.localScale = Vector3.one * s.Scale;
            kv.Value.SetSelected(kv.Key == selected);
        }
        UpdateSizeLabel();
    }

    public void Select(string id)
    {
        selected = id;
        foreach (var kv in proxies) kv.Value.SetSelected(kv.Key == id);
        UpdateSizeLabel();
    }

    void UpdateSizeLabel()
    {
        var s = GameSettings.Get(selected);
        sizeLabel.text = s.Name + "  " + Mathf.RoundToInt(s.Scale * 100f) + "%";
    }

    void Resize(float delta)
    {
        var s = GameSettings.Get(selected);
        s.Scale = Mathf.Clamp(Mathf.Round((s.Scale + delta) * 10f) / 10f, 0.6f, 1.6f);
        Clamp(s);
        var p = proxies[selected];
        p.rt.localScale = Vector3.one * s.Scale;
        p.rt.anchoredPosition = s.Pos;
        UpdateSizeLabel();
    }

    // keeps a control fully on screen
    public void Clamp(GameSettings.Slot s)
    {
        float sf = ScaleFactor;
        float W = UnityEngine.Screen.width / sf, H = UnityEngine.Screen.height / sf;
        Vector2 a = GameSettings.AnchorVec(s.Anchor);
        float half = s.Size * s.Scale * 0.5f;
        float x = Mathf.Clamp(a.x * W + s.Pos.x, half, W - half);
        float y = Mathf.Clamp(a.y * H + s.Pos.y, half, H - half);
        s.Pos = new Vector2(x - a.x * W, y - a.y * H);
    }
}

public class LayoutProxy : MonoBehaviour, IPointerDownHandler, IDragHandler
{
    MenuSystem owner;
    GameSettings.Slot slot;
    Image rim;
    public RectTransform rt;

    public void Init(MenuSystem o, GameSettings.Slot s, RectTransform r, Image rimImg) { owner = o; slot = s; rt = r; rim = rimImg; }

    public void SetSelected(bool on) { rim.color = on ? UiKit.Accent : new Color(1f, 1f, 1f, 0.6f); }

    public void OnPointerDown(PointerEventData e) { owner.Select(slot.Id); transform.SetAsLastSibling(); }

    public void OnDrag(PointerEventData e)
    {
        slot.Pos += e.delta / owner.ScaleFactor;
        owner.Clamp(slot);
        rt.anchoredPosition = slot.Pos;
    }
}
