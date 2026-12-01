using UnityEngine;

// Creates URP materials at runtime from base materials that BuildScript stores in Assets/Resources.
public static class GameMaterials
{
    static Material _lit, _unlit, _particle;

    static Material LoadBase(string resName, string shaderName)
    {
        var m = Resources.Load<Material>(resName);
        if (m == null)
        {
            var sh = Shader.Find(shaderName);
            if (sh == null) sh = Shader.Find("Hidden/InternalErrorShader");
            m = new Material(sh);
        }
        return m;
    }

    public static Material Lit(Color c, float smoothness = 0.35f, float metallic = 0f, Texture tex = null, float tiling = 1f)
    {
        if (_lit == null) _lit = LoadBase("BaseLit", "Universal Render Pipeline/Lit");
        var m = new Material(_lit);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", metallic);
        if (tex != null)
        {
            m.SetTexture("_BaseMap", tex);
            m.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
        }
        return m;
    }

    public static Material Unlit(Color c)
    {
        if (_unlit == null) _unlit = LoadBase("BaseUnlit", "Universal Render Pipeline/Unlit");
        var m = new Material(_unlit);
        m.SetColor("_BaseColor", c);
        return m;
    }

    public static Material UnlitTex(Texture tex, float tilingX, float tilingY)
    {
        var m = Unlit(Color.white);
        m.SetTexture("_BaseMap", tex);
        m.SetTextureScale("_BaseMap", new Vector2(tilingX, tilingY));
        return m;
    }

    public static Material Particle(Color c)
    {
        if (_particle == null) _particle = LoadBase("BaseParticle", "Universal Render Pipeline/Particles/Unlit");
        var m = new Material(_particle);
        m.SetColor("_BaseColor", c);
        return m;
    }
}
