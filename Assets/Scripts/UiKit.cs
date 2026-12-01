using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Shared UI look: generated sprites (no art files needed), icons drawn in code, and small widget builders.
public static class UiKit
{
    public static readonly Color Accent = new Color(1f, 0.69f, 0.13f, 1f);
    public static readonly Color PanelCol = new Color(0.04f, 0.05f, 0.07f, 0.96f);
    static readonly Vector2 Mid = new Vector2(0.5f, 0.5f);

    static Font font;
    public static Font Font
    {
        get { if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); return font; }
    }

    static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
    static Sprite white, disc, ring, ringThick, vignette;

    public static Sprite White
    {
        get { if (white == null) white = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), Mid, 100f); return white; }
    }
    public static Sprite Disc { get { if (disc == null) disc = MakeRing(128, 0f); return disc; } }
    public static Sprite Ring { get { if (ring == null) ring = MakeRing(256, 0.93f); return ring; } }
    public static Sprite RingThick { get { if (ringThick == null) ringThick = MakeRing(256, 0.84f); return ringThick; } }
    public static Sprite Vignette { get { if (vignette == null) vignette = MakeVignette(128); return vignette; } }
    public static Sprite RRect(int r) { return Rounded(r, false, 0f); }
    public static Sprite RRectOutline(int r, float w) { return Rounded(r, true, w); }

    // ------------------------------------------------------------ sprites
    static Sprite Finish(Color32[] px, int w, int h, Vector4 border, bool sliced)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.SetPixels32(px);
        tex.Apply();
        if (sliced) return Sprite.Create(tex, new Rect(0f, 0f, w, h), Mid, 100f, 0, SpriteMeshType.FullRect, border);
        return Sprite.Create(tex, new Rect(0f, 0f, w, h), Mid, 100f);
    }

    static Sprite MakeRing(int size, float innerFrac)
    {
        var px = new Color32[size * size];
        float r = size / 2f, inner = r * innerFrac;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(r - d);
                if (innerFrac > 0f) a *= Mathf.Clamp01(d - inner);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        return Finish(px, size, size, Vector4.zero, false);
    }

    static Sprite MakeVignette(int size)
    {
        var px = new Color32[size * size];
        float r = size / 2f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - r) / r, dy = (y + 0.5f - r) / r;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.2f;
                float a = Mathf.Clamp01((d - 0.35f) / 0.65f);
                a *= a;
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        return Finish(px, size, size, Vector4.zero, false);
    }

    // rounded rectangle, 9-sliced so it stretches to any size
    static Sprite Rounded(int r, bool outline, float w)
    {
        string key = (outline ? "o" : "f") + r + "_" + w;
        Sprite s;
        if (cache.TryGetValue(key, out s)) return s;
        int size = r * 2 + 2;
        var px = new Color32[size * size];
        float half = size / 2f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float px0 = Mathf.Abs(x + 0.5f - half) - (half - r);
                float py0 = Mathf.Abs(y + 0.5f - half) - (half - r);
                float d = new Vector2(Mathf.Max(px0, 0f), Mathf.Max(py0, 0f)).magnitude + Mathf.Min(Mathf.Max(px0, py0), 0f) - r;
                float a = Mathf.Clamp01(0.5f - d);
                if (outline) a *= Mathf.Clamp01(d + w + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        s = Finish(px, size, size, new Vector4(r, r, r, r), true);
        cache[key] = s;
        return s;
    }

    // ------------------------------------------------------------ icons (drawn with distance functions)
    const float PX = 64f;   // 128px icon spans -1..1
    static float Cov(float d, float w) { return Mathf.Clamp01((w - d) * PX + 0.5f); }
    static float Seg(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.00001f, ab.sqrMagnitude));
        return (p - (a + ab * t)).magnitude;
    }
    static float Line(Vector2 p, float w, params Vector2[] pts)
    {
        float d = 1e9f;
        for (int i = 0; i < pts.Length - 1; i++) d = Mathf.Min(d, Seg(p, pts[i], pts[i + 1]));
        return Cov(d, w);
    }
    static float RingC(Vector2 p, float r, float w) { return Cov(Mathf.Abs(p.magnitude - r), w); }
    static float DiscC(Vector2 p, float r) { return Cov(p.magnitude - r, 0f); }
    static Vector2 V(float x, float y) { return new Vector2(x, y); }

    public static Sprite Icon(string id)
    {
        string key = "i_" + id;
        Sprite s;
        if (cache.TryGetValue(key, out s)) return s;
        Func<Vector2, float> f;
        switch (id)
        {
            case "fire": f = IcoFire; break;
            case "jump": f = IcoJump; break;
            case "reload": f = IcoReload; break;
            case "sprint": f = IcoSprint; break;
            case "ads": f = IcoAim; break;
            case "dash": f = IcoDash; break;
            case "deadeye": f = IcoEye; break;
            case "pause": f = IcoPause; break;
            default: f = q => 0f; break;
        }
        const int S = 128;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                var pt = new Vector2((x + 0.5f) / S * 2f - 1f, (y + 0.5f) / S * 2f - 1f);
                px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(f(pt)) * 255f));
            }
        s = Finish(px, S, S, Vector4.zero, false);
        cache[key] = s;
        return s;
    }

    static float IcoFire(Vector2 p)
    {
        float a = Mathf.Max(RingC(p, 0.52f, 0.07f), DiscC(p, 0.17f));
        a = Mathf.Max(a, Line(p, 0.06f, V(0f, 0.7f), V(0f, 0.93f)));
        a = Mathf.Max(a, Line(p, 0.06f, V(0f, -0.7f), V(0f, -0.93f)));
        a = Mathf.Max(a, Line(p, 0.06f, V(0.7f, 0f), V(0.93f, 0f)));
        a = Mathf.Max(a, Line(p, 0.06f, V(-0.7f, 0f), V(-0.93f, 0f)));
        return a;
    }
    static float IcoAim(Vector2 p)
    {
        float a = RingC(p, 0.62f, 0.06f);
        a = Mathf.Max(a, Line(p, 0.05f, V(0f, 0.62f), V(0f, 0.2f)));
        a = Mathf.Max(a, Line(p, 0.05f, V(0f, -0.62f), V(0f, -0.2f)));
        a = Mathf.Max(a, Line(p, 0.05f, V(0.62f, 0f), V(0.2f, 0f)));
        a = Mathf.Max(a, Line(p, 0.05f, V(-0.62f, 0f), V(-0.2f, 0f)));
        return Mathf.Max(a, DiscC(p, 0.06f));
    }
    static float IcoJump(Vector2 p)
    {
        return Mathf.Max(Line(p, 0.09f, V(-0.48f, 0.12f), V(0f, 0.58f), V(0.48f, 0.12f)),
                         Line(p, 0.09f, V(-0.48f, -0.4f), V(0f, 0.06f), V(0.48f, -0.4f)));
    }
    static float IcoSprint(Vector2 p)
    {
        return Mathf.Max(Line(p, 0.09f, V(-0.55f, 0.5f), V(-0.1f, 0f), V(-0.55f, -0.5f)),
                         Line(p, 0.09f, V(0f, 0.5f), V(0.45f, 0f), V(0f, -0.5f)));
    }
    static float IcoReload(Vector2 p)
    {
        float ang = Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg;
        float a = (ang > 20f && ang < 75f) ? 0f : RingC(p, 0.5f, 0.09f);
        Vector2 t = V(-Mathf.Sin(20f * Mathf.Deg2Rad), Mathf.Cos(20f * Mathf.Deg2Rad));   // direction of travel at the open end
        Vector2 e = V(Mathf.Cos(20f * Mathf.Deg2Rad), Mathf.Sin(20f * Mathf.Deg2Rad)) * 0.5f;
        Vector2 tip = e + t * 0.2f;
        Vector2 w1 = tip - (Vector2)(Quaternion.Euler(0f, 0f, 38f) * (Vector3)t) * 0.28f;
        Vector2 w2 = tip - (Vector2)(Quaternion.Euler(0f, 0f, -38f) * (Vector3)t) * 0.28f;
        return Mathf.Max(a, Line(p, 0.08f, w1, tip, w2));
    }
    static float IcoDash(Vector2 p)
    {
        float a = Line(p, 0.08f, V(-0.5f, 0f), V(0.5f, 0f));
        a = Mathf.Max(a, Line(p, 0.09f, V(0.12f, 0.4f), V(0.58f, 0f), V(0.12f, -0.4f)));
        a = Mathf.Max(a, Line(p, 0.06f, V(-0.8f, 0.3f), V(-0.35f, 0.3f)));
        a = Mathf.Max(a, Line(p, 0.06f, V(-0.8f, -0.3f), V(-0.35f, -0.3f)));
        return a;
    }
    static float IcoEye(Vector2 p)
    {
        float t = p.x / 0.85f;
        float lid = 0.42f * Mathf.Max(0f, 1f - t * t);
        float a = Mathf.Abs(p.x) < 0.9f ? Cov(Mathf.Abs(Mathf.Abs(p.y) - lid) * 0.9f, 0.07f) : 0f;
        return Mathf.Max(a, DiscC(p, 0.2f));
    }
    static float IcoPause(Vector2 p)
    {
        return Mathf.Max(Line(p, 0.1f, V(-0.22f, -0.38f), V(-0.22f, 0.38f)), Line(p, 0.1f, V(0.22f, -0.38f), V(0.22f, 0.38f)));
    }

    // ------------------------------------------------------------ widget builders
    public static RectTransform RT(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchor; rt.anchorMax = anchor;
        rt.pivot = Mid;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    public static RectTransform Stretch(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        return rt;
    }

    public static Image Img(RectTransform rt, Sprite s, Color c, bool sliced = false, bool raycast = false)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = s; img.color = c; img.raycastTarget = raycast;
        if (sliced) img.type = Image.Type.Sliced;
        return img;
    }

    public static Text Txt(Transform parent, string name, string text, int size, TextAnchor align, Vector2 anchor, Vector2 pos, Vector2 box, bool bold = true, bool wrap = false)
    {
        var rt = RT(name, parent, anchor, pos, box);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = Font; t.fontSize = size; t.alignment = align; t.color = Color.white; t.text = text;
        t.raycastTarget = false; t.supportRichText = true;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var sh = rt.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.55f);
        sh.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    public static RectTransform Panel(Transform parent, string name, Vector2 size)
    {
        var rt = RT(name, parent, Mid, Vector2.zero, size);
        Img(rt, RRect(18), PanelCol, true, true);
        var line = Stretch("Outline", rt);
        Img(line, RRectOutline(18, 2f), new Color(Accent.r, Accent.g, Accent.b, 0.35f), true);
        return rt;
    }

    public static Button Btn(Transform parent, string label, Vector2 anchor, Vector2 pos, Vector2 size, bool primary, Action onClick, int fontSize = 40)
    {
        var rt = RT(label + "Btn", parent, anchor, pos, size);
        Color bg = primary ? Accent : new Color(0.11f, 0.13f, 0.18f, 0.96f);
        var img = Img(rt, RRect(14), bg, true, true);
        var line = Stretch("Outline", rt);
        Img(line, RRectOutline(14, 2f), primary ? new Color(1f, 1f, 1f, 0.35f) : new Color(1f, 1f, 1f, 0.16f), true);
        var t = Txt(rt, "Label", label, fontSize, TextAnchor.MiddleCenter, Mid, Vector2.zero, size);
        t.color = primary ? new Color(0.08f, 0.07f, 0.04f, 1f) : Color.white;
        t.GetComponent<Shadow>().enabled = !primary;
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.transition = Selectable.Transition.ColorTint;
        var cb = b.colors;
        cb.normalColor = Color.white; cb.highlightedColor = Color.white; cb.selectedColor = Color.white;
        cb.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f); cb.fadeDuration = 0.05f;
        b.colors = cb;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        if (onClick != null) b.onClick.AddListener(() => onClick());
        return b;
    }

    public static Slider Sld(Transform parent, Vector2 pos, float width, float min, float max, float val, Action<float> onChange)
    {
        var rt = RT("Slider", parent, Mid, pos, new Vector2(width, 60f));
        Img(rt, White, new Color(1f, 1f, 1f, 0.003f), false, true);   // invisible, makes the whole row tappable
        var track = RT("Track", rt, Mid, Vector2.zero, new Vector2(width, 14f));
        Img(track, RRect(7), new Color(1f, 1f, 1f, 0.14f), true);
        var fillArea = RT("FillArea", rt, Mid, Vector2.zero, new Vector2(width - 36f, 14f));
        var fill = RT("Fill", fillArea, Mid, Vector2.zero, new Vector2(0f, 14f));
        fill.anchorMin = new Vector2(0f, 0f); fill.anchorMax = new Vector2(0f, 1f);
        fill.offsetMin = Vector2.zero; fill.offsetMax = Vector2.zero;
        Img(fill, RRect(7), Accent, true);
        var handleArea = RT("HandleArea", rt, Mid, Vector2.zero, new Vector2(width - 36f, 60f));
        var handle = RT("Handle", handleArea, Mid, Vector2.zero, new Vector2(40f, 40f));
        handle.anchorMin = new Vector2(0f, 0.5f); handle.anchorMax = new Vector2(0f, 0.5f);
        var hImg = Img(handle, Disc, Color.white, false, true);
        var s = rt.gameObject.AddComponent<Slider>();
        s.fillRect = fill; s.handleRect = handle; s.targetGraphic = hImg;
        s.direction = Slider.Direction.LeftToRight;
        s.minValue = min; s.maxValue = max; s.value = val;
        s.navigation = new Navigation { mode = Navigation.Mode.None };
        if (onChange != null) s.onValueChanged.AddListener(v => onChange(v));
        return s;
    }

    // round touch button: dark disc, bright rim, icon
    public static void BuildPad(RectTransform root, string id, bool raycast, out Image fill, out Image rim, out Image icon)
    {
        fill = Img(Stretch("Fill", root), Disc, new Color(0f, 0f, 0f, 0.42f), false, raycast);
        rim = Img(Stretch("Rim", root), Ring, new Color(1f, 1f, 1f, 0.75f));
        var ic = Stretch("Icon", root);
        ic.anchorMin = new Vector2(0.2f, 0.2f); ic.anchorMax = new Vector2(0.8f, 0.8f);
        icon = Img(ic, Icon(id), new Color(1f, 1f, 1f, 0.92f));
    }
}
