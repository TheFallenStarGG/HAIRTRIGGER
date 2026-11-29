using UnityEngine;

// Procedurally generated sound effects so the project needs no audio files.
public static class ProcAudio
{
    const int SR = 44100;

    static AudioClip Make(string name, float[] data)
    {
        var c = AudioClip.Create(name, data.Length, 1, SR, false);
        c.SetData(data, 0);
        return c;
    }

    public static AudioClip Shot()
    {
        int n = (int)(SR * 0.3f);
        var d = new float[n];
        var rng = new System.Random(5);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (noise - lp1) * 0.55f;
            lp2 += (noise - lp2) * 0.06f;
            float crack = (noise - lp1) * Mathf.Exp(-t * 90f);
            float body = lp2 * 3.2f * Mathf.Exp(-t * 22f);
            float thump = Mathf.Sin(2f * Mathf.PI * 70f * t) * Mathf.Exp(-t * 25f);
            d[i] = Mathf.Clamp(crack * 0.9f + body + thump * 0.8f, -1f, 1f) * 0.85f;
        }
        return Make("shot", d);
    }

    public static AudioClip Click(float toneHz)
    {
        int n = (int)(SR * 0.07f);
        var d = new float[n];
        var rng = new System.Random((int)toneHz);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            d[i] = (Mathf.Sin(2f * Mathf.PI * toneHz * t) * Mathf.Exp(-t * 110f) * 0.6f
                  + noise * Mathf.Exp(-t * 200f) * 0.5f);
        }
        return Make("click", d);
    }

    public static AudioClip Tick()
    {
        int n = (int)(SR * 0.06f);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            d[i] = Mathf.Sin(2f * Mathf.PI * 1600f * t) * Mathf.Exp(-t * 60f) * 0.5f;
        }
        return Make("tick", d);
    }

    public static AudioClip Step()
    {
        int n = (int)(SR * 0.16f);
        var d = new float[n];
        var rng = new System.Random(9);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (noise - lp) * 0.12f;
            d[i] = lp * Mathf.Exp(-t * 30f) * 1.6f;
        }
        return Make("step", d);
    }
}
