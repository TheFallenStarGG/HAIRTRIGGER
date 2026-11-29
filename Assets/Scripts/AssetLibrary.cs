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

    // short description of how the gun model was picked and oriented (shown by DebugOverlay)
    public static string GunInfo = "gun: not loaded";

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
    //
    // Orientation contract (everything in WeaponController / GunMagSplit relies on it):
    //   barrel along +Z with the muzzle at the +Z end, up = +Y (magazine and grip hang towards -Y).
    public static bool TryGun(Transform gun, out Vector3 muzzleLocal)
    {
        muzzleLocal = new Vector3(0f, 0.012f, 0.83f);
        // AssaultRifle_5 is the full-length black AK; the rest are fallbacks
        var prefab = Pick("guns", "assaultrifle_5", "ak47", "ak-47", "ak_47", "ak", "assault", "rifle", "smg", "machine");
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
            // KEEP the rotation the model was imported with. Blender FBX files carry a -90 degree X rotation on the
            // root object; resetting it to identity lays the whole gun on its side (magazine pointing sideways).
            inst.transform.localRotation = prefab.transform.localRotation;
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            string how;
            Quaternion fix;
            if (OrientFromVertices(pivotGo, out fix))
            {
                inst.transform.localRotation = fix * inst.transform.localRotation;
                how = "vertices";
            }
            else
            {
                // fallback when the mesh is not readable: bounds only (cannot tell up from down)
                how = "bounds";
                var b0 = RendererBounds(pivotGo);
                if (b0.size.x > b0.size.z && b0.size.x >= b0.size.y)
                    inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * inst.transform.localRotation;
                var b1 = RendererBounds(pivotGo);
                if (!MuzzleForward(pivotGo, b1))
                    inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * inst.transform.localRotation;
            }

            var b = RendererBounds(pivotGo);
            if (b.size.z < 0.0001f) { Object.Destroy(pivotGo); return false; }

            float aspect = b.size.z / Mathf.Max(0.0001f, b.size.y);
            float length = aspect > 2.4f ? 1.1f : 0.5f;   // rifles about as long as the old primitive one, pistols smaller
            float s = length / b.size.z;
            var want = new Vector3(0f, -0.03f, 0.22f);
            inst.transform.localScale = inst.transform.localScale * s;
            inst.transform.localPosition = want - b.center * s;

            // muzzle = middle of the front-most vertices
            Vector3 mz;
            if (MuzzleFromVertices(pivotGo, out mz)) muzzleLocal = mz;
            else muzzleLocal = new Vector3(0f, want.y + 0.15f * b.size.y * s, want.z + length * 0.5f);

            pivot.SetParent(gun, false);
            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.identity;

            GunInfo = "gun " + prefab.name + "  orient " + how + "  rot " + inst.transform.localEulerAngles.ToString("F0");
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Gun model skipped: " + e.Message);
            GunInfo = "gun failed: " + e.Message;
            Object.Destroy(pivotGo);
            return false;
        }
    }

    // ---- gun orientation helpers ---------------------------------------------------------------------------
    // world-space vertices of every mesh under go; null if any mesh is not readable
    static List<Vector3> WorldVertices(GameObject go)
    {
        var list = new List<Vector3>();
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            Mesh m = null;
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null) m = mf.sharedMesh;
            else
            {
                var sm = r as SkinnedMeshRenderer;
                if (sm != null) m = sm.sharedMesh;
            }
            if (m == null) continue;
            if (!m.isReadable) return null;
            Matrix4x4 mat = r.localToWorldMatrix;
            var verts = m.vertices;
            for (int i = 0; i < verts.Length; i++) list.Add(mat.MultiplyPoint3x4(verts[i]));
        }
        return list;
    }

    static Vector3 AxisVec(int i)
    {
        return i == 0 ? Vector3.right : (i == 1 ? Vector3.up : Vector3.forward);
    }

    // cross-section (height x width) of the model within the rear or front 12% of its length
    static float EndArea(List<Vector3> P, Vector3 eL, Vector3 eH, Vector3 eW, float lo, float hi, bool rear)
    {
        float span = hi - lo;
        float hMin = float.MaxValue, hMax = float.MinValue, wMin = float.MaxValue, wMax = float.MinValue;
        int n = 0;
        for (int i = 0; i < P.Count; i++)
        {
            float l = Vector3.Dot(P[i], eL);
            bool inWin = rear ? l <= lo + span * 0.12f : l >= hi - span * 0.12f;
            if (!inWin) continue;
            float h = Vector3.Dot(P[i], eH), w = Vector3.Dot(P[i], eW);
            if (h < hMin) hMin = h; if (h > hMax) hMax = h;
            if (w < wMin) wMin = w; if (w > wMax) wMax = w;
            n++;
        }
        if (n < 3) return 0f;
        return (hMax - hMin) * (wMax - wMin);
    }

    // Works out which model axis is the barrel (longest), which is height (second), which end is the muzzle
    // (thinner end) and which side is up (the magazine and grip hang below the barrel line, the sights stick up).
    // fix is the rotation to apply so that barrel -> +Z (muzzle at +Z) and up -> +Y.
    static bool OrientFromVertices(GameObject go, out Quaternion fix)
    {
        fix = Quaternion.identity;
        var P = WorldVertices(go);
        if (P == null || P.Count < 20) return false;

        Vector3 mn = P[0], mx = P[0];
        for (int i = 1; i < P.Count; i++) { mn = Vector3.Min(mn, P[i]); mx = Vector3.Max(mx, P[i]); }
        Vector3 size = mx - mn;

        int[] ax = { 0, 1, 2 };
        System.Array.Sort(ax, (a, b) => size[b].CompareTo(size[a]));   // longest first
        Vector3 eL = AxisVec(ax[0]);
        Vector3 eH = AxisVec(ax[1]);
        Vector3 eW = Vector3.Cross(eH, eL);

        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < P.Count; i++)
        {
            float l = Vector3.Dot(P[i], eL);
            if (l < lo) lo = l; if (l > hi) hi = l;
        }
        // muzzle end = the end with the smaller cross-section; it has to point along +eL
        float rear = EndArea(P, eL, eH, eW, lo, hi, true);
        float front = EndArea(P, eL, eH, eW, lo, hi, false);
        if (front > rear)
        {
            eL = -eL;
            eW = Vector3.Cross(eH, eL);
            float t = -lo; lo = -hi; hi = t;
        }

        // up: median height of the front 30% is the barrel line; the side that sticks out further is the magazine/grip
        var hs = new List<float>();
        float hMin = float.MaxValue, hMax = float.MinValue;
        for (int i = 0; i < P.Count; i++)
        {
            float l = Vector3.Dot(P[i], eL), h = Vector3.Dot(P[i], eH);
            if (h < hMin) hMin = h; if (h > hMax) hMax = h;
            if (l >= hi - (hi - lo) * 0.30f) hs.Add(h);
        }
        if (hs.Count < 3) return false;
        hs.Sort();
        float med = hs[hs.Count / 2];
        if ((hMax - med) > (med - hMin)) eH = -eH;     // the big side points along +eH, so flip: it must be -Y

        fix = Quaternion.Inverse(Quaternion.LookRotation(eL, eH));
        return true;
    }

    // true when the +Z end of the model is the thinner (barrel) end. Only used when the vertex method is unavailable.
    static bool MuzzleForward(GameObject go, Bounds b)
    {
        float span = b.size.z;
        if (span < 0.0001f) return true;
        var P = WorldVertices(go);
        if (P == null) return true;
        float zRear = b.min.z + span * 0.2f, zFront = b.max.z - span * 0.2f;
        float rMin = float.MaxValue, rMax = float.MinValue, fMin = float.MaxValue, fMax = float.MinValue;
        bool any = false;
        for (int i = 0; i < P.Count; i++)
        {
            Vector3 w = P[i];
            if (w.z <= zRear) { if (w.y < rMin) rMin = w.y; if (w.y > rMax) rMax = w.y; any = true; }
            else if (w.z >= zFront) { if (w.y < fMin) fMin = w.y; if (w.y > fMax) fMax = w.y; any = true; }
        }
        if (!any || rMax < rMin || fMax < fMin) return true;
        return (fMax - fMin) <= (rMax - rMin);
    }

    // centre of the front-most vertices (the muzzle), in the same space as the model's world positions
    static bool MuzzleFromVertices(GameObject go, out Vector3 muzzle)
    {
        muzzle = Vector3.zero;
        var P = WorldVertices(go);
        if (P == null || P.Count < 20) return false;
        float zMin = float.MaxValue, zMax = float.MinValue;
        for (int i = 0; i < P.Count; i++) { if (P[i].z < zMin) zMin = P[i].z; if (P[i].z > zMax) zMax = P[i].z; }
        float cut = zMax - (zMax - zMin) * 0.03f;
        Vector3 sum = Vector3.zero; int n = 0;
        for (int i = 0; i < P.Count; i++) if (P[i].z >= cut) { sum += P[i]; n++; }
        if (n == 0) return false;
        muzzle = new Vector3(sum.x / n, sum.y / n, zMax);
        return true;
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
