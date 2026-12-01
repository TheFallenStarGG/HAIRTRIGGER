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
    public Vector3 MagHalf = new Vector3(0.018f, 0.030f, 0f);    // x = half width, y = half depth (front to back)

    public Vector3 GripAnchor = new Vector3(0f, -0.10f, 0.06f);
    public Vector3 ForeAnchor = new Vector3(0f, -0.05f, 0.44f);
    public Vector3 HandleAnchor = new Vector3(0.03f, 0.0f, 0.26f);
    public Vector3 SightRear = new Vector3(0f, 0.045f, 0.31f);
    public Vector3 SightFront = new Vector3(0f, 0.045f, 0.69f);

    // ---- hand placement data (what the hand wraps around)
    public Vector3 GripPoint = new Vector3(0f, -0.07f, 0.05f);   // where the right palm/fingers sit on the pistol grip
    public Vector3 GripAxis = new Vector3(0f, -0.92f, -0.38f);   // top-to-bottom direction of the grip
    public Vector3 GripHalf = new Vector3(0.018f, 0.026f, 0f);   // x = half width, y = half depth (front to back)
    public Vector3 TriggerPoint = new Vector3(0f, -0.02f, 0.10f);
    public Vector3 ForeCenter = new Vector3(0f, -0.03f, 0.44f);  // centre of the handguard section the left hand holds
    public Vector3 ForeHalf = new Vector3(0.026f, 0.026f, 0f);   // x = half width, y = half height
    public Vector3 EjectPoint = new Vector3(0.04f, 0.012f, 0.26f);
}

public static class GunMagSplit
{
    // Fallback region (fractions of the gun's length / height) used only when the magazine cannot be found as
    // its own piece of the mesh. If a gun needs it and the cut looks wrong, these are the numbers to tune.
    public static float MagFrom = 0.43f;   // rear edge, 0 = stock end, 1 = muzzle
    public static float MagTo = 0.72f;     // front edge (the mag curves forward)
    public static float MagTopH = 0.36f;   // only below this fraction of the gun's height

    // short description of what the splitter did
    public static string Info = "mag: not split";

    class Item
    {
        public MeshRenderer R; public Mesh M; public Vector3[] V, N;
        public List<int>[] Body, Mag;
        public int[] Root;   // connected-piece id for every vertex (vertices at the same position are welded)
    }

    class Piece
    {
        public float MinY = 1e9f, MaxY = -1e9f, MinZ = 1e9f, MaxZ = -1e9f;
        public int Tris;
    }

    static int Find(int[] p, int a)
    {
        while (p[a] != a) { p[a] = p[p[a]]; a = p[a]; }
        return a;
    }

    // Labels every vertex with the id of the connected piece of mesh it belongs to.
    static void ComputePieces(Item it, float tol)
    {
        var weld = new Dictionary<Vector3Int, int>();
        var w = new int[it.V.Length];
        for (int i = 0; i < it.V.Length; i++)
        {
            var k = new Vector3Int(Mathf.RoundToInt(it.V[i].x / tol), Mathf.RoundToInt(it.V[i].y / tol), Mathf.RoundToInt(it.V[i].z / tol));
            int id;
            if (!weld.TryGetValue(k, out id)) { id = weld.Count; weld[k] = id; }
            w[i] = id;
        }
        var par = new int[weld.Count];
        for (int i = 0; i < par.Length; i++) par[i] = i;
        for (int s = 0; s < it.M.subMeshCount; s++)
        {
            var tr = it.M.GetTriangles(s);
            for (int i = 0; i + 2 < tr.Length; i += 3)
            {
                int ra = Find(par, w[tr[i]]), rb = Find(par, w[tr[i + 1]]);
                if (ra != rb) par[ra] = rb;
                int r0 = Find(par, w[tr[i]]), rc = Find(par, w[tr[i + 2]]);
                if (r0 != rc) par[r0] = rc;
            }
        }
        it.Root = new int[it.V.Length];
        for (int i = 0; i < it.V.Length; i++) it.Root[i] = Find(par, w[i]);
    }

    public static GunParts Split(Transform gun)
    {
        Info = "mag: split failed";
        var root = gun.Find("GunModel");
        if (root == null) return null;
        var items = new List<Item>();
        Vector3 mn = new Vector3(1e9f, 1e9f, 1e9f), mx = -mn;

        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var m = mf.sharedMesh;
            if (!m.isReadable) { Info = "mag: mesh not readable"; return null; }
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
        var gripV = new List<Vector3>();
        var foreV = new List<Vector3>();
        foreach (var it in items)
            foreach (var v in it.V)
            {
                float f = (v.z - mn.z) / size.z, h = (v.y - mn.y) / size.y;
                if (f >= 0.28f && f <= 0.42f && h <= 0.40f) { gripSum += v; gripN++; }
                if (f >= 0.60f && f <= 0.80f) { foreSum += v; foreN++; }
                if (f >= 0.20f && f <= 0.40f && h <= 0.40f) gripV.Add(v);
                if (f >= 0.62f && f <= 0.80f && h >= 0.50f) foreV.Add(v);
                if (f >= 0.45f && f <= 0.70f && v.y > rearY) { rearY = v.y; rearZ = v.z; }
                if (f >= 0.88f && f <= 0.98f && v.y > frontY) { frontY = v.y; frontZ = v.z; }
                if (f >= 0.48f && f <= 0.60f) { handleSum += v; handleN++; if (v.x > handleX) handleX = v.x; }
            }
        if (gripN > 5) parts.GripAnchor = new Vector3(0f, gripSum.y / gripN, gripSum.z / gripN);
        if (foreN > 5) parts.ForeAnchor = new Vector3(0f, foreSum.y / foreN, mn.z + size.z * 0.70f);
        if (handleN > 5) parts.HandleAnchor = new Vector3(Mathf.Max(0.01f, handleX), handleSum.y / handleN, mn.z + size.z * 0.54f);
        if (rearY > -1e8f) parts.SightRear = new Vector3(0f, rearY, rearZ);
        if (frontY > -1e8f) parts.SightFront = new Vector3(0f, frontY, frontZ);
        parts.EjectPoint = parts.HandleAnchor + new Vector3(0.012f, 0.014f, 0f);

        // ---- pistol grip box: gives the right hand something real to wrap around
        if (gripV.Count > 8)
        {
            Vector3 gMin = gripV[0], gMax = gripV[0];
            foreach (var v in gripV) { gMin = Vector3.Min(gMin, v); gMax = Vector3.Max(gMax, v); }
            float gr = Mathf.Max(0.001f, gMax.y - gMin.y);
            Vector3 topS = Vector3.zero, botS = Vector3.zero; int tN = 0, bN = 0;
            foreach (var v in gripV)
            {
                if (v.y > gMax.y - gr * 0.30f) { topS += v; tN++; }
                else if (v.y < gMin.y + gr * 0.30f) { botS += v; bN++; }
            }
            if (tN > 0 && bN > 0)
            {
                Vector3 topC = topS / tN, botC = botS / bN;
                topC.x = 0f; botC.x = 0f;
                Vector3 ax = botC - topC;
                if (ax.sqrMagnitude > 1e-6f)
                {
                    parts.GripAxis = ax.normalized;
                    parts.GripPoint = topC + ax * 0.40f;
                    parts.TriggerPoint = new Vector3(0f, topC.y - 0.004f, gMax.z + 0.022f);
                }
            }
            parts.GripHalf = new Vector3(
                Mathf.Clamp((gMax.x - gMin.x) * 0.5f, 0.012f, 0.040f),
                Mathf.Clamp((gMax.z - gMin.z) * 0.5f, 0.016f, 0.050f), 0f);
        }

        // ---- handguard section for the left hand
        if (foreV.Count > 8)
        {
            Vector3 fMin = foreV[0], fMax = foreV[0];
            foreach (var v in foreV) { fMin = Vector3.Min(fMin, v); fMax = Vector3.Max(fMax, v); }
            float bottom = fMin.y, topY = Mathf.Lerp(fMin.y, fMax.y, 0.75f);
            parts.ForeCenter = new Vector3(0f, (bottom + topY) * 0.5f, mn.z + size.z * 0.70f);
            parts.ForeHalf = new Vector3(
                Mathf.Clamp((fMax.x - fMin.x) * 0.5f, 0.020f, 0.060f),
                Mathf.Clamp((topY - bottom) * 0.5f, 0.015f, 0.050f), 0f);
        }
        else
        {
            parts.ForeCenter = parts.ForeAnchor;
        }

        // ---- find the magazine as its own connected piece of the mesh:
        // it is the piece that reaches the lowest part of the gun, is the tallest of those, and is short
        // front-to-back (a whole-gun piece, e.g. a pistol's slide + grip, is rejected)
        int magItem = -1, magRoot = -1;
        int totalTris = 0;
        foreach (var it in items) for (int s = 0; s < it.M.subMeshCount; s++) totalTris += it.M.GetTriangles(s).Length / 3;
        float tol = Mathf.Max(1e-5f, size.z * 0.0005f);
        float yLow = mn.y + 0.35f * size.y;
        float bestExt = 0f;
        for (int ii = 0; ii < items.Count; ii++)
        {
            var it = items[ii];
            ComputePieces(it, tol);
            var pieces = new Dictionary<int, Piece>();
            for (int s = 0; s < it.M.subMeshCount; s++)
            {
                var tr = it.M.GetTriangles(s);
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    int rt = it.Root[tr[i]];
                    Piece p;
                    if (!pieces.TryGetValue(rt, out p)) { p = new Piece(); pieces[rt] = p; }
                    p.Tris++;
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 v = it.V[tr[i + k]];
                        if (v.y < p.MinY) p.MinY = v.y; if (v.y > p.MaxY) p.MaxY = v.y;
                        if (v.z < p.MinZ) p.MinZ = v.z; if (v.z > p.MaxZ) p.MaxZ = v.z;
                    }
                }
            }
            foreach (var kv in pieces)
            {
                var p = kv.Value;
                if (p.MinY > yLow) continue;                         // doesn't reach the bottom of the gun
                if (p.Tris < 12 || p.Tris > totalTris / 2) continue;
                if (p.MaxZ - p.MinZ > size.z * 0.45f) continue;      // too long to be a magazine
                float ext = p.MaxY - p.MinY;
                if (ext > bestExt) { bestExt = ext; magItem = ii; magRoot = kv.Key; }
            }
        }

        // ---- classify triangles
        int total = 0, magCount = 0;
        for (int ii = 0; ii < items.Count; ii++)
        {
            var it = items[ii];
            int sc = it.M.subMeshCount;
            it.Body = new List<int>[sc]; it.Mag = new List<int>[sc];
            for (int s = 0; s < sc; s++)
            {
                it.Body[s] = new List<int>(); it.Mag[s] = new List<int>();
                var tr = it.M.GetTriangles(s);
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    bool isMag;
                    if (magItem >= 0) isMag = ii == magItem && it.Root[tr[i]] == magRoot;
                    else
                    {
                        Vector3 c = (it.V[tr[i]] + it.V[tr[i + 1]] + it.V[tr[i + 2]]) / 3f;
                        float f = (c.z - mn.z) / size.z, h = (c.y - mn.y) / size.y;
                        isMag = f >= MagFrom && f <= MagTo && h <= MagTopH;
                    }
                    var l = isMag ? it.Mag[s] : it.Body[s];
                    l.Add(tr[i]); l.Add(tr[i + 1]); l.Add(tr[i + 2]);
                    total++; if (isMag) magCount++;
                }
            }
        }
        Info = "mag: " + (magItem >= 0 ? "piece" : "region") + " " + magCount + "/" + total + " tris";
        if (magCount < 12 || magCount > total / 2) { Info += " (rejected)"; return parts; }   // nothing sensible to cut: leave the model alone

        // ---- magazine centre + slide axis + footprint
        Vector3 sum = Vector3.zero; int n = 0; float minY = 1e9f, maxY = -1e9f;
        float minX = 1e9f, maxX = -1e9f, minZ = 1e9f, maxZ = -1e9f;
        foreach (var it in items)
        {
            var seen = new HashSet<int>();
            foreach (var l in it.Mag) foreach (int idx in l)
                if (seen.Add(idx))
                {
                    Vector3 v = it.V[idx];
                    sum += v; n++;
                    minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y);
                    minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x);
                    minZ = Mathf.Min(minZ, v.z); maxZ = Mathf.Max(maxZ, v.z);
                }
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
        parts.MagHalf = new Vector3(
            Mathf.Clamp((maxX - minX) * 0.5f, 0.012f, 0.040f),
            Mathf.Clamp((maxZ - minZ) * 0.5f, 0.014f, 0.050f), 0f);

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
