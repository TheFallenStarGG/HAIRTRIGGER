using UnityEngine;

public static class ProcTex
{
    public static Texture2D Concrete(Color baseCol, int size, int gridCells, float noiseAmt, int seed)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
        var px = new Color[size * size];
        float off = seed * 37.1f;
        int cell = gridCells > 0 ? size / gridCells : 0;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.05f + off, y * 0.05f + off) * 0.6f
                        + Mathf.PerlinNoise(x * 0.35f + off, y * 0.35f + off) * 0.4f;
                float v = 1f + (n - 0.5f) * 2f * noiseAmt;
                Color c = baseCol * v;
                if (cell > 0 && (x % cell < 2 || y % cell < 2)) c *= 0.7f;
                c.a = 1f;
                px[y * size + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 4;
        tex.Apply(true);
        return tex;
    }

    // Night-skyline facade: dark wall with a grid of windows, some of them lit. Used on distant towers (unlit material).
    public static Texture2D Windows(int size, int seed)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
        var px = new Color[size * size];
        var rng = new System.Random(seed);
        const int cells = 8;
        int cell = Mathf.Max(8, size / cells);
        var lit = new float[cells * cells];
        for (int i = 0; i < lit.Length; i++) lit[i] = rng.NextDouble() < 0.42 ? 0.7f + (float)rng.NextDouble() * 0.6f : 0f;
        Color wall = new Color(0.10f, 0.11f, 0.15f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int cx = Mathf.Min(x / cell, cells - 1), cy = Mathf.Min(y / cell, cells - 1);
                int lx = x % cell, ly = y % cell;
                bool win = lx >= 3 && lx < cell - 3 && ly >= 4 && ly < cell - 4;
                Color c = wall;
                if (win)
                {
                    float l = lit[cy * cells + cx];
                    c = l > 0f ? new Color(1.0f, 0.72f, 0.38f) * l : new Color(0.04f, 0.06f, 0.09f);
                }
                c.a = 1f;
                px[y * size + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        tex.Apply(true);
        return tex;
    }
}
