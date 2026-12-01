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

    static AudioClip ShotCore(string name, int seed, float len, float crackDecay, float bodyDecay, float thumpHz, float thumpGain, float lpBody)
    {
        int n = (int)(SR * len);
        var d = new float[n];
        var rng = new System.Random(seed);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (noise - lp1) * 0.55f;
            lp2 += (noise - lp2) * lpBody;
            float crack = (noise - lp1) * Mathf.Exp(-t * crackDecay);
            float body = lp2 * 3.2f * Mathf.Exp(-t * bodyDecay);
            float thump = Mathf.Sin(2f * Mathf.PI * thumpHz * t) * Mathf.Exp(-t * 25f);
            d[i] = Mathf.Clamp(crack * 0.9f + body + thump * thumpGain, -1f, 1f) * 0.85f;
        }
        return Make(name, d);
    }

    public static AudioClip Shot() { return ShotCore("shot", 5, 0.3f, 90f, 22f, 70f, 0.8f, 0.06f); }
    public static AudioClip EnemyShot() { return ShotCore("eshot", 11, 0.22f, 120f, 30f, 95f, 0.5f, 0.09f); }
    public static AudioClip BossShot() { return ShotCore("bshot", 17, 0.4f, 70f, 16f, 55f, 1.1f, 0.04f); }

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

    public static AudioClip Whoosh()
    {
        float len = 0.32f;
        int n = (int)(SR * len);
        var d = new float[n];
        var rng = new System.Random(21);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / len));
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (noise - lp) * Mathf.Lerp(0.05f, 0.35f, t / len);
            d[i] = lp * env * 1.1f;
        }
        return Make("whoosh", d);
    }

    // entering Dead Eye: sub thump, falling chirp, heartbeat
    public static AudioClip DeadEyeIn()
    {
        float len = 1.0f;
        int n = (int)(SR * len);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float thump = Mathf.Sin(2f * Mathf.PI * 50f * t) * Mathf.Exp(-t * 6f) * 0.9f;
            float phase = 2f * Mathf.PI * (1200f * t + (120f - 1200f) * t * t / (2f * 0.9f));
            float sweep = Mathf.Sin(phase) * Mathf.Exp(-t * 3.2f) * 0.3f;
            float hb = 0f;
            if (t > 0.38f) { float u = t - 0.38f; hb = Mathf.Sin(2f * Mathf.PI * 58f * u) * Mathf.Exp(-u * 16f) * 0.7f; }
            d[i] = Mathf.Clamp(thump + sweep + hb, -1f, 1f) * 0.8f;
        }
        return Make("deIn", d);
    }

    public static AudioClip DeadEyeOut()
    {
        float len = 0.45f;
        int n = (int)(SR * len);
        var d = new float[n];
        var rng = new System.Random(33);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float phase = 2f * Mathf.PI * (150f * t + (1400f - 150f) * t * t / (2f * len));
            float sweep = Mathf.Sin(phase) * Mathf.Exp(-t * 6f) * 0.35f;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 40f) * 0.4f;
            d[i] = Mathf.Clamp(sweep + noise, -1f, 1f);
        }
        return Make("deOut", d);
    }

    public static AudioClip Mark()
    {
        int n = (int)(SR * 0.12f);
        var d = new float[n];
        var rng = new System.Random(41);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float ping = Mathf.Sin(2f * Mathf.PI * 1250f * t) * Mathf.Exp(-t * 35f) * 0.5f;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 150f) * 0.4f;
            d[i] = ping + noise;
        }
        return Make("mark", d);
    }

    public static AudioClip Hurt()
    {
        int n = (int)(SR * 0.28f);
        var d = new float[n];
        var rng = new System.Random(51);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (noise - lp) * 0.08f;
            float thump = Mathf.Sin(2f * Mathf.PI * 85f * t) * Mathf.Exp(-t * 14f);
            d[i] = Mathf.Clamp(lp * 2.2f * Mathf.Exp(-t * 12f) + thump * 0.8f, -1f, 1f) * 0.8f;
        }
        return Make("hurt", d);
    }

    public static AudioClip Pickup()
    {
        int n = (int)(SR * 0.22f);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float f = t < 0.09f ? 700f : 1050f;
            d[i] = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 12f) * 0.4f;
        }
        return Make("pickup", d);
    }

    public static AudioClip Alert()
    {
        int n = (int)(SR * 0.3f);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float f = t < 0.12f ? 760f : 520f;
            float env = (t < 0.12f ? 1f : 0.8f) * Mathf.Exp(-(t % 0.12f) * 18f);
            d[i] = Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.3f;
        }
        return Make("alert", d);
    }

    public static AudioClip Boom()
    {
        int n = (int)(SR * 0.9f);
        var d = new float[n];
        var rng = new System.Random(61);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (noise - lp) * 0.03f;
            d[i] = Mathf.Clamp(lp * 5f * Mathf.Exp(-t * 4f) + Mathf.Sin(2f * Mathf.PI * 42f * t) * Mathf.Exp(-t * 5f), -1f, 1f) * 0.9f;
        }
        return Make("boom", d);
    }
}
