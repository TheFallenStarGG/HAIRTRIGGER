using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Finds the models and animations that tools/fetch_assets.sh downloads into
// Assets/Resources/Downloaded/<pack>/ during CI and fits them into the game.
// Everything is optional: when a pack is missing or something unexpected is inside it, the callers get
// null/false and keep their built-in primitive version, so the game always works.
public static class AssetLibrary
{
    const string Root = "Downloaded/";
    static readonly string[] AnimPacks = { "anim-lib-1", "anim-lib-2" };

    static readonly Dictionary<string, GameObject[]> modelCache = new Dictionary<string, GameObject[]>();
    static readonly Dictionary<string, AnimationClip[]> clipCache = new Dictionary<string, AnimationClip[]>();
    static readonly Dictionary<Material, Material> matCache = new Dictionary<Material, Material>();
    static List<GameObject> characters;

    // ------------------------------------------------------------------ lookup
    public static GameObject[] Models(string pack)
    {
        GameObject[] m;
        if (modelCache.TryGetValue(pack, out m)) return m;
        try { m = Resources.LoadAll<GameObject>(Root + pack); }
        catch (System.Exception) { m = null; }
        if (m == null) m = new GameObject[0];
        System.Array.Sort(m, (a, b) => string.CompareOrdinal(a.name, b.name));
        modelCache[pack] = m;
        return m;
    }

    public static List<GameObject> All(string pack, System.Func<string, bool> filter)
    {
        var list = new List<GameObject>();
        foreach (var g in Models(pack))
            if (g != null && filter(g.name.ToLowerInvariant())) list.Add(g);
        return list;
    }

    // shortest-named model whose lower-case name passes the filter (shortest = the plain base variant)
    public static GameObject Best(string pack, System.Func<string, bool> filter)
    {
        GameObject best = null;
        foreach (var g in Models(pack))
        {
            if (g == null || !filter(g.name.ToLowerInvariant())) continue;
            if (best == null || g.name.Length < best.name.Length) best = g;
        }
        return best;
    }

    // tries each keyword in order, returns the shortest-named model containing the first keyword that matches anything
    static GameObject Pick(string pack, params string[] keywords)
    {
        foreach (var k in keywords)
        {
            var key = k;
            var g = Best(pack, n => n.Contains(key));
            if (g != null) return g;
        }
        return null;
    }

    static AnimationClip[] Clips(string pack)
    {
        AnimationClip[] c;
        if (clipCache.TryGetValue(pack, out c)) return c;
        try { c = Resources.LoadAll<AnimationClip>(Root + pack); }
        catch (System.Exception) { c = null; }
        if (c == null) c = new AnimationClip[0];
        clipCache[pack] = c;
        return c;
    }

    // first keyword (in order) that matches a clip name in the animation packs wins; shortest name among matches
    public static AnimationClip Clip(params string[] keywords)
    {
        foreach (var k in keywords)
        {
            AnimationClip best = null;
            foreach (var pack in AnimPacks)
                foreach (var c in Clips(pack))
                {
                    if (c == null || c.name.StartsWith("__preview")) continue;
                    if (!c.name.ToLowerInvariant().Contains(k)) continue;
                    if (best == null || c.name.Length < best.name.Length) best = c;
                }
            if (best != null) return best;
        }
        return null;
    }

    static List<GameObject> Characters()
    {
        if (characters != null) return characters;
        characters = new List<GameObject>();
        foreach (var pack in AnimPacks)
            foreach (var g in Models(pack))
                if (g != null && g.GetComponentInChildren<SkinnedMeshRenderer>(true) != null) characters.Add(g);
        return characters;
    }

    // ------------------------------------------------------------------ preparing instances
    static void Strip(GameObject go)
    {
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
        foreach (var c in go.GetComponentsInChildren<Camera>(true)) Object.Destroy(c);
        foreach (var l in go.GetComponentsInChildren<Light>(true)) Object.Destroy(l);
    }

    // Imported materials can reference shaders that aren't in the build, so every material is rebuilt from the
    // project's own URP Lit base material, keeping only the original colour and texture.
    static void FixMaterials(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var src = r.sharedMaterials;
            var dst = new Material[src.Length];
            for (int i = 0; i < src.Length; i++) dst[i] = ToLit(src[i]);
            r.sharedMaterials = dst;
        }
    }

    static Material ToLit(Material src)
    {
        if (src == null) return GameMaterials.Lit(new Color(0.6f, 0.6f, 0.6f));
        Material dst;
        if (matCache.TryGetValue(src, out dst) && dst != null) return dst;
        Color c = Color.white;
        Texture t = null;
        try
        {
            if (src.HasProperty("_BaseColor")) c = src.GetColor("_BaseColor");
            else if (src.HasProperty("_Color")) c = src.GetColor("_Color");
            if (src.HasProperty("_BaseMap")) t = src.GetTexture("_BaseMap");
            if (t == null && src.HasProperty("_MainTex")) t = src.GetTexture("_MainTex");
        }
        catch (System.Exception) { }
        c.a = 1f;
        dst = GameMaterials.Lit(c, 0.35f, 0f, t);
        matCache[src] = dst;
        return dst;
    }

    static void Prepare(GameObject go)
    {
        Strip(go);
        FixMaterials(go);
    }

    public static Bounds RendererBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        bool has = false;
        var b = new Bounds(go.transform.position, Vector3.zero);
        foreach (var r in rs)
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    public static Vector3 SizeOf(GameObject go) { return RendererBounds(go).size; }

    // ------------------------------------------------------------------ static props (roads, buildings)
    // Instantiates a model, scales it, centres it on x/z and sits it on y = 0. The returned pivot can be moved and
    // rotated freely. The parent must sit at the world origin with no rotation (it is only used for tidiness).
    public static Transform Place(GameObject prefab, Transform parent, float scale, bool castShadows)
    {
        var pivot = new GameObject(prefab.name).transform;
        if (parent != null) pivot.SetParent(parent, false);
        var inst = Object.Instantiate(prefab);
        inst.name = "Model";
        Prepare(inst);
        inst.transform.SetParent(pivot, false);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = inst.transform.localScale * scale;
        var b = RendererBounds(pivot.gameObject);
        inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = true;
        }
        return pivot;
    }

    // ------------------------------------------------------------------ first-person gun
    // Replaces the primitive rifle with a downloaded gun model. Returns false (and leaves nothing behind) if no
    // usable model exists. muzzleLocal is the muzzle position in the gun's local space.
    public static bool TryGun(Transform gun, out Vector3 muzzleLocal)
    {
        muzzleLocal = new Vector3(0f, 0.012f, 0.83f);
        var prefab = Pick("guns", "ak47", "ak-47", "ak_47", "ak", "assault", "rifle", "smg", "machine");
        if (prefab == null && Models("guns").Length > 0) prefab = Models("guns")[0];
        if (prefab == null) return false;

        // built detached at the world origin so world bounds == local bounds, then parented to the gun
        var pivotGo = new GameObject("GunModel");
        try
        {
            var pivot = pivotGo.transform;
            var inst = Object.Instantiate(prefab);
            inst.name = "Model";
            Prepare(inst);
            inst.transform.SetParent(pivot, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            // barrel along Z
            var b = RendererBounds(pivotGo);
            if (b.size.x > b.size.z && b.size.x >= b.size.y)
            {
                inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                b = RendererBounds(pivotGo);
            }
            // muzzle towards +Z (the muzzle end is the thinner end)
            if (!MuzzleForward(pivotGo, b))
            {
                inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * inst.transform.localRotation;
                b = RendererBounds(pivotGo);
            }
            if (b.size.z < 0.0001f) { Object.Destroy(pivotGo); return false; }

            float aspect = b.size.z / Mathf.Max(0.0001f, b.size.y);
            float length = aspect > 2.4f ? 1.1f : 0.5f;   // rifles about as long as the old primitive one, pistols smaller
            float s = length / b.size.z;
            var want = new Vector3(0f, -0.03f, 0.22f);
            inst.transform.localScale = inst.transform.localScale * s;
            inst.transform.localPosition = want - b.center * s;

            pivot.SetParent(gun, false);
            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.identity;
            muzzleLocal = new Vector3(0f, want.y + 0.15f * b.size.y * s, want.z + length * 0.5f);
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Gun model skipped: " + e.Message);
            Object.Destroy(pivotGo);
            return false;
        }
    }

    // true when the +Z end of the model is the thinner (barrel) end
    static bool MuzzleForward(GameObject go, Bounds b)
    {
        float span = b.size.z;
        if (span < 0.0001f) return true;
        float zRear = b.min.z + span * 0.2f, zFront = b.max.z - span * 0.2f;
        float rMin = float.MaxValue, rMax = float.MinValue, fMin = float.MaxValue, fMax = float.MinValue;
        bool any = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            Mesh m = null;
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null) m = mf.sharedMesh;
            else
            {
                var sm = r as SkinnedMeshRenderer;
                if (sm != null) m = sm.sharedMesh;
            }
            if (m == null) continue;
            if (!m.isReadable) return true;
            Matrix4x4 mat = r.localToWorldMatrix;
            var verts = m.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 w = mat.MultiplyPoint3x4(verts[i]);
                if (w.z <= zRear) { if (w.y < rMin) rMin = w.y; if (w.y > rMax) rMax = w.y; }
                else if (w.z >= zFront) { if (w.y < fMin) fMin = w.y; if (w.y > fMax) fMax = w.y; }
            }
            any = true;
        }
        if (!any || rMax < rMin || fMax < fMin) return true;
        return (fMax - fMin) <= (rMax - rMin);
    }

    // ------------------------------------------------------------------ enemy characters
    // Builds a character model (with idle/death animation when the clips exist) under 'parent'.
    // Returns false when no character model was downloaded.
    public static bool TryCharacter(Transform parent, int index, float height, out ModelAnim anim)
    {
        anim = null;
        var chars = Characters();
        if (chars.Count == 0) return false;
        var prefab = chars[index % chars.Count];

        var pivotGo = new GameObject("Character");
        try
        {
            var pivot = pivotGo.transform;
            var inst = Object.Instantiate(prefab);
            inst.name = "Model";
            Prepare(inst);
            inst.transform.SetParent(pivot, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;

            var b = RendererBounds(pivotGo);
            float s = b.size.y > 0.2f ? height / b.size.y : 1f;
            inst.transform.localScale = inst.transform.localScale * s;
            inst.transform.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);

            pivot.SetParent(parent, false);
            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.identity;

            var animator = inst.GetComponentInChildren<Animator>(true);
            if (animator == null) animator = inst.AddComponent<Animator>();
            animator.applyRootMotion = false;

            var idle = Clip("idle_loop", "idle");
            if (idle != null)
            {
                var ma = pivotGo.AddComponent<ModelAnim>();
                ma.Init(animator, idle, Clip("death01", "death", "die"));
                anim = ma;
            }
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Character model skipped: " + e.Message);
            Object.Destroy(pivotGo);
            anim = null;
            return false;
        }
    }
}

// Plays idle / death clips on a character without needing an AnimatorController.
public class ModelAnim : MonoBehaviour
{
    PlayableGraph graph;
    AnimationPlayableOutput output;
    AnimationClipPlayable current;
    AnimationClip idle, death, cur;
    float t;
    bool once, ready;

    public bool HasDeath { get { return death != null; } }

    public void Init(Animator animator, AnimationClip idleClip, AnimationClip deathClip)
    {
        idle = idleClip;
        death = deathClip;
        graph = PlayableGraph.Create("ModelAnim");
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        output = AnimationPlayableOutput.Create(graph, "Anim", animator);
        ready = true;
        PlayIdle();
        graph.Play();
    }

    void SetClip(AnimationClip clip, bool playOnce, float startTime)
    {
        if (!ready || clip == null) return;
        if (current.IsValid()) graph.DestroyPlayable(current);
        current = AnimationClipPlayable.Create(graph, clip);
        output.SetSourcePlayable(current);
        cur = clip;
        once = playOnce;
        t = startTime;
    }

    public void PlayIdle() { SetClip(idle, false, idle != null ? Random.Range(0f, idle.length) : 0f); }
    public void PlayDeath() { SetClip(death, true, 0f); }

    void Update()
    {
        if (!ready || cur == null || !current.IsValid()) return;
        t += Time.deltaTime;
        float len = Mathf.Max(0.01f, cur.length);
        float tt = once ? Mathf.Min(t, len) : t % len;
        current.SetTime(tt);
        graph.Evaluate();
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }
}
