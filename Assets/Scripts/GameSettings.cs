using System.Globalization;
using UnityEngine;

// Saved player settings + touch-control layout. Everything persists in PlayerPrefs.
public static class GameSettings
{
    public enum Anchor { BL, BR, TR }

    public class Slot
    {
        public string Id, Name;
        public Anchor Anchor;
        public Vector2 DefPos, Pos;   // canvas units (1920x1080 reference), measured from the anchor corner
        public float Size, Scale = 1f;
    }

    public static readonly Slot[] Slots =
    {
        Make("joy",     "MOVE",     Anchor.BL,  330f,  290f, 300f),
        Make("fire",    "FIRE",     Anchor.BR, -230f,  270f, 220f),
        Make("jump",    "JUMP",     Anchor.BR, -480f,  140f, 150f),
        Make("reload",  "RELOAD",   Anchor.BR, -480f,  350f, 130f),
        Make("sprint",  "SPRINT",   Anchor.BR, -210f,  520f, 130f),
        Make("ads",     "AIM",      Anchor.BR, -470f,  560f, 140f),
        Make("dash",    "DASH",     Anchor.BR, -710f,  160f, 130f),
        Make("deadeye", "DEAD EYE", Anchor.BR, -720f,  380f, 170f),
        Make("pause",   "PAUSE",    Anchor.TR,  -70f,  -60f,  80f),
    };

    public static float Sensitivity = 1f;   // multiplies PlayerController.LookSensitivity
    public static float Opacity = 1f;       // touch button opacity
    public static float Volume = 1f;
    public static bool ShowFps = true;

    static Slot Make(string id, string name, Anchor a, float x, float y, float size)
    {
        return new Slot { Id = id, Name = name, Anchor = a, DefPos = new Vector2(x, y), Pos = new Vector2(x, y), Size = size };
    }

    static GameSettings() { Load(); }

    public static Vector2 AnchorVec(Anchor a)
    {
        switch (a)
        {
            case Anchor.BR: return new Vector2(1f, 0f);
            case Anchor.TR: return new Vector2(1f, 1f);
            default: return Vector2.zero;
        }
    }

    public static Slot Get(string id)
    {
        foreach (var s in Slots) if (s.Id == id) return s;
        return null;
    }

    public static void Apply() { AudioListener.volume = Volume; }

    public static void Load()
    {
        Sensitivity = PlayerPrefs.GetFloat("HT_sens", 1f);
        Opacity = PlayerPrefs.GetFloat("HT_opac", 1f);
        Volume = PlayerPrefs.GetFloat("HT_vol", 1f);
        ShowFps = PlayerPrefs.GetInt("HT_fps", 1) == 1;
        foreach (var s in Slots)
        {
            string v = PlayerPrefs.GetString("HT_L_" + s.Id, "");
            if (string.IsNullOrEmpty(v)) continue;
            var p = v.Split(',');
            float x, y, sc;
            if (p.Length == 3
                && float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                && float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out sc))
            {
                s.Pos = new Vector2(x, y);
                s.Scale = Mathf.Clamp(sc, 0.6f, 1.6f);
            }
        }
        Apply();
    }

    public static void Save()
    {
        PlayerPrefs.SetFloat("HT_sens", Sensitivity);
        PlayerPrefs.SetFloat("HT_opac", Opacity);
        PlayerPrefs.SetFloat("HT_vol", Volume);
        PlayerPrefs.SetInt("HT_fps", ShowFps ? 1 : 0);
        foreach (var s in Slots)
            PlayerPrefs.SetString("HT_L_" + s.Id,
                s.Pos.x.ToString("0.#", CultureInfo.InvariantCulture) + "," +
                s.Pos.y.ToString("0.#", CultureInfo.InvariantCulture) + "," +
                s.Scale.ToString("0.##", CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
    }

    public static void ResetLayout()
    {
        foreach (var s in Slots) { s.Pos = s.DefPos; s.Scale = 1f; }
    }
}
