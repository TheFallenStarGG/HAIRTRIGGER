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
}
