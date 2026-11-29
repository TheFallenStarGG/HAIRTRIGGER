using System.Collections.Generic;
using UnityEngine;

// Anchor points (all in the gun's local space) found by analysing the gun mesh,
// plus the magazine cut out of it as separate meshes.
public class GunParts
{
    public readonly List<Mesh> MagMeshes = new List<Mesh>();
    public readonly List<Material[]> MagMats = new List<Material[]>();
    public bool HasMag;
    public Vector3 MagCenter = new Vector3(0f, -0.11f, 0.30f);
    public Vector3 MagAxis = new Vector3(0f, -0.97f, 0.22f);     // direction the mag slides out
    public Vector3 GripAnchor = new Vector3(0f, -0.10f, 0.06f);
    public Vector3 ForeAnchor = new Vector3(0f, -0.05f, 0.44f);
    public Vector3 HandleAnchor = new Vector3(0.03f, 0.0f, 0.26f);
    public Vector3 SightRear = new Vector3(0f, 0.045f, 0.31f);
    public Vector3 SightFront = new Vector3(0f, 0.045f, 0.69f);
}

public static class GunMagSplit
{
    // Region (as fractions of the gun's length / height) whose triangles become the magazine.
    // If the cut looks wrong in game, these are the numbers to tune.
    public static float MagFrom = 0.43f;   // rear edge, 0 = stock end, 1 = muzzle
    public static float MagTo = 0.72f;     // front edge (the mag curves forward)
    public static float MagTopH = 0.36f;   // only below this fraction of the gun's height

    class Item
    {
        public MeshRenderer R; public Mesh M; public Vector3[] V, N;
        public List<int>[] Body, Mag;
    }

    public static GunParts Split(Transform gun)
    {
        var root = gun.Find("GunModel");
        if (root == null) return null;
        var items = new List<Item>();
        Vector3 mn = new Vector3(1e9f, 1e9f, 1e9f), mx = -mn;

        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var m = mf.sharedMesh;
            if (!m.isReadable) return null;
            Matrix4x4 M = gun.worldToLocalMatrix * r.localToWorldMatrix;
            var src = m.vertices; var nrm = m.normals;
            var it = new Item { R = r, M = m, V = new Vector3[src.Length], N = new Vector3[src.Length] };
            for (int i = 0; i < src.Length; i++)
            {
                it.V[i] = M.MultiplyPoint3x4(src[i]);
                it.N[i] = nrm.Length == src.Length ? M.MultiplyVector(nrm[i]).normalized : Vector3.up;
                mn = Vector3.Min(mn, it.V[i]); mx = Vector3.Max(mx, it.V[i]);
            }
            items.Add(it);
        }
        if (items.Count == 0) return null;
        Vector3 size = mx - mn;
        if (size.z < 0.2f || size.y < 0.01f) return null;

        var parts = new GunParts();

        // ---- anchors from vertex statistics
        Vector3 gripSum = Vector3.zero, foreSum = Vector3.zero, handleSum = Vector3.zero;
        int gripN = 0, foreN = 0, handleN = 0;
        float rearY = -1e9f, rearZ = 0f, frontY = -1e9f, frontZ = 0f, handleX = -1e9f;
        foreach (var it in items)
            foreach (var v in it.V)
            {
                float f = (v.z - mn.z) / size.z, h = (v.y - mn.y) / size.y;
                if (f >= 0.28f && f <= 0.42f && h <= 0.40f) { gripSum += v; gripN++; }
                if (f >= 0.60f && f <= 0.80f) { foreSum += v; foreN++; }
                if (f >= 0.45f && f <= 0.70f && v.y > rearY) { rearY = v.y; rearZ = v.z; }
                if (f >= 0.88f && f <= 0.98f && v.y > frontY) { frontY = v.y; frontZ = v.z; }
                if (f >= 0.48f && f <= 0.60f) { handleSum += v; handleN++; if (v.x > handleX) handleX = v.x; }
            }
        if (gripN > 5) parts.GripAnchor = new Vector3(0f, gripSum.y / gripN, gripSum.z / gripN);
        if (foreN > 5) parts.ForeAnchor = new Vector3(0f, foreSum.y / foreN, mn.z + size.z * 0.70f);
        if (handleN > 5) parts.HandleAnchor = new Vector3(Mathf.Max(0.01f, handleX), handleSum.y / handleN, mn.z + size.z * 0.54f);
        if (rearY > -1e8f) parts.SightRear = new Vector3(0f, rearY, rearZ);
        if (frontY > -1e8f) parts.SightFront = new Vector3(0f, frontY, frontZ);

        // ---- classify triangles
        int total = 0, magCount = 0;
        foreach (var it in items)
        {
            int sc = it.M.subMeshCount;
            it.Body = new List<int>[sc]; it.Mag = new List<int>[sc];
            for (int s = 0; s < sc; s++)
            {
                it.Body[s] = new List<int>(); it.Mag[s] = new List<int>();
                var tr = it.M.GetTriangles(s);
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    Vector3 c = (it.V[tr[i]] + it.V[tr[i + 1]] + it.V[tr[i + 2]]) / 3f;
                    float f = (c.z - mn.z) / size.z, h = (c.y - mn.y) / size.y;
                    bool isMag = f >= MagFrom && f <= MagTo && h <= MagTopH;
                    var l = isMag ? it.Mag[s] : it.Body[s];
                    l.Add(tr[i]); l.Add(tr[i + 1]); l.Add(tr[i + 2]);
                    total++; if (isMag) magCount++;
                }
            }
        }
        if (magCount < 12 || magCount > total / 2) return parts;   // nothing sensible to cut: leave the model alone

        // ---- magazine centre + slide axis
        Vector3 sum = Vector3.zero; int n = 0; float minY = 1e9f, maxY = -1e9f;
        foreach (var it in items)
        {
            var seen = new HashSet<int>();
            foreach (var l in it.Mag) foreach (int idx in l)
                if (seen.Add(idx)) { sum += it.V[idx]; n++; minY = Mathf.Min(minY, it.V[idx].y); maxY = Mathf.Max(maxY, it.V[idx].y); }
        }
        Vector3 center = sum / n;
        Vector3 top = Vector3.zero, bot = Vector3.zero; int tn = 0, bn = 0;
        float range = Mathf.Max(0.001f, maxY - minY);
        foreach (var it in items)
        {
            var seen = new HashSet<int>();
            foreach (var l in it.Mag) foreach (int idx in l)
                if (seen.Add(idx))
                {
                    var v = it.V[idx];
                    if (v.y > maxY - range * 0.2f) { top += v; tn++; }
                    else if (v.y < minY + range * 0.2f) { bot += v; bn++; }
                }
        }
        Vector3 axis = (tn > 0 && bn > 0) ? (bot / bn - top / tn) : new Vector3(0f, -1f, 0.2f);
        axis.x = 0f;
        if (axis.sqrMagnitude < 1e-6f) axis = new Vector3(0f, -1f, 0.2f);
        parts.MagCenter = center;
        parts.MagAxis = axis.normalized;

        // ---- build body + mag meshes (both baked into gun space)
        int bodyIdx = 0;
        foreach (var it in items)
        {
            int sc = it.M.subMeshCount;
            var bm = new Mesh { name = "GunBody" };
            if (it.V.Length > 65000) bm.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            bm.vertices = it.V; bm.normals = it.N;
            var uv = it.M.uv; if (uv.Length == it.V.Length) bm.uv = uv;
            bm.subMeshCount = sc;
            for (int s = 0; s < sc; s++) bm.SetTriangles(it.Body[s], s);
            bm.RecalculateBounds();

            var go = new GameObject("GunBody" + (bodyIdx++));
            go.transform.SetParent(gun, false);
            go.AddComponent<MeshFilter>().sharedMesh = bm;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = it.R.sharedMaterials;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            // magazine part, re-indexed and centred on the magazine's centre
            var map = new Dictionary<int, int>();
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>();
            var mtris = new List<int>[sc];
            bool hasUv = uv.Length == it.V.Length;
            for (int s = 0; s < sc; s++)
            {
                mtris[s] = new List<int>();
                foreach (int idx in it.Mag[s])
                {
                    int ni;
                    if (!map.TryGetValue(idx, out ni))
                    {
                        ni = verts.Count; map[idx] = ni;
                        verts.Add(it.V[idx] - center); norms.Add(it.N[idx]);
                        uvs.Add(hasUv ? uv[idx] : Vector2.zero);
                    }
                    mtris[s].Add(ni);
                }
            }
            if (verts.Count > 0)
            {
                var mm = new Mesh { name = "GunMag" };
                if (verts.Count > 65000) mm.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mm.SetVertices(verts); mm.SetNormals(norms); mm.SetUVs(0, uvs);
                mm.subMeshCount = sc;
                for (int s = 0; s < sc; s++) mm.SetTriangles(mtris[s], s);
                mm.RecalculateBounds();
                parts.MagMeshes.Add(mm);
                parts.MagMats.Add(it.R.sharedMaterials);
            }
        }

        root.gameObject.SetActive(false);
        Object.Destroy(root.gameObject);
        parts.HasMag = parts.MagMeshes.Count > 0;
        return parts;
    }
}
