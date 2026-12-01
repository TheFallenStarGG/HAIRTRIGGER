using System.Collections.Generic;
using UnityEngine;

// Procedural two-handed weapon hold for the enemy characters. Runs in LateUpdate (called from Enemy), i.e. after
// the animation has been evaluated, so it overrides the one-handed pistol pose of the arms.
public class CharacterRig : MonoBehaviour
{
    // ---- tuning (if a grip looks off on a particular gun, change these) ----
    public static float RightGripY = -0.08f, RightGripZ = 0.00f;   // right hand: metres below barrel line / fraction of gun length along it
    public static float LeftGripY = -0.03f, LeftGripZ = 0.36f;      // left hand on the foregrip
    public static bool AlignHands = false;                          // also rotate the hands to match the gun (needs the Euler offsets below)
    public static Vector3 RightHandEuler = Vector3.zero, LeftHandEuler = Vector3.zero;

    Transform spine1, spine2, spine3;
    Transform uaR, laR, hR, uaL, laL, hL;

    public bool Ready { get; private set; }
    public Vector3 ShoulderPos { get { return uaR != null ? uaR.position : transform.position + Vector3.up * 1.4f; } }

    public static CharacterRig Build(Transform root)
    {
        if (root == null) return null;
        var r = root.gameObject.AddComponent<CharacterRig>();
        r.FindBones(root);
        return r;
    }

    void FindBones(Transform root)
    {
        var all = root.GetComponentsInChildren<Transform>(true);
        uaR = Bone(all, true, "upperarm", "upper_arm");
        laR = Bone(all, true, "lowerarm", "forearm", "lower_arm");
        hR = Bone(all, true, "hand");
        uaL = Bone(all, false, "upperarm", "upper_arm");
        laL = Bone(all, false, "lowerarm", "forearm", "lower_arm");
        hL = Bone(all, false, "hand");

        var sp = new List<Transform>();
        foreach (var t in all) if (t.name.ToLowerInvariant().Contains("spine")) sp.Add(t);
        sp.Sort((a, b) => Depth(a).CompareTo(Depth(b)));
        if (sp.Count > 0) spine1 = sp[0];
        if (sp.Count > 1) spine2 = sp[1];
        if (sp.Count > 2) spine3 = sp[2];

        Ready = uaR != null && laR != null && hR != null && uaL != null && laL != null && hL != null;
        if (!Ready) Debug.LogWarning("CharacterRig: arm bones not found, enemies fall back to the old hand-held gun");
    }

    static int Depth(Transform t) { int d = 0; while (t.parent != null) { d++; t = t.parent; } return d; }

    static Transform Bone(Transform[] all, bool right, params string[] keys)
    {
        foreach (var t in all)
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("twist") || n.Contains("corrective") || n.Contains("ik_") || n.Contains("_ik")) continue;
            bool isR = n.EndsWith("_r") || n.EndsWith(".r") || n.Contains("right");
            bool isL = n.EndsWith("_l") || n.EndsWith(".l") || n.Contains("left");
            if (right ? !isR : !isL) continue;
            foreach (var k in keys)
            {
                if (!n.Contains(k)) continue;
                if (k == "hand" && (n.Contains("index") || n.Contains("thumb") || n.Contains("middle") || n.Contains("ring")
                                    || n.Contains("pinky") || n.Contains("little"))) continue;
                return t;
            }
        }
        return null;
    }

    static void Twist(Transform b, Vector3 axis, float deg)
    {
        if (b != null) b.rotation = Quaternion.AngleAxis(deg, axis) * b.rotation;
    }

    // aimDir: world direction the gun should point. bodyFwd: the way the enemy's body faces. gunLen: gun length in metres.
    public void Pose(Transform gun, Vector3 aimDir, float k, Vector3 bodyFwd, float gunLen)
    {
        if (!Ready) return;

        // 1) turn the torso towards the aim so the arms don't have to stretch across the body
        float ang; Vector3 axis;
        Quaternion.FromToRotation(bodyFwd, aimDir).ToAngleAxis(out ang, out axis);
        if (ang > 180f) ang -= 360f;
        ang = Mathf.Clamp(ang, -75f, 75f);
        Twist(spine1, axis, ang * 0.25f);
        Twist(spine2, axis, ang * 0.35f);
        Twist(spine3, axis, ang * 0.40f);

        // 2) gun sits in front of the chest, slightly towards the body centre line, pointing along the aim
        Vector3 right = Vector3.Cross(Vector3.up, aimDir).normalized;
        Vector3 pos = uaR.position + aimDir * (0.26f * gunLen + 0.05f * k) - right * (0.11f * k) + Vector3.down * (0.10f * k);
        gun.SetPositionAndRotation(pos, Quaternion.LookRotation(aimDir, Vector3.up));

        // 3) both arms reach for the grips; elbows point down and outwards
        Vector3 rg = gun.TransformPoint(new Vector3(0f, RightGripY, RightGripZ * gunLen));
        Vector3 lg = gun.TransformPoint(new Vector3(0f, LeftGripY, LeftGripZ * gunLen));
        Solve(uaR, laR, hR, rg, Vector3.down * 0.6f + right * 0.5f);
        Solve(uaL, laL, hL, lg, Vector3.down * 0.6f - right * 0.5f);

        if (AlignHands)
        {
            hR.rotation = gun.rotation * Quaternion.Euler(RightHandEuler);
            hL.rotation = gun.rotation * Quaternion.Euler(LeftHandEuler);
        }
    }

    // two-bone IK: a = upper arm, b = forearm, c = hand
    static void Solve(Transform a, Transform b, Transform c, Vector3 target, Vector3 poleDir)
    {
        Vector3 pa = a.position, pb = b.position, pc = c.position;
        float l1 = (pb - pa).magnitude, l2 = (pc - pb).magnitude;
        if (l1 < 0.001f || l2 < 0.001f) return;
        Vector3 toT = target - pa;
        float dist = toT.magnitude;
        if (dist < 0.001f) return;
        float d = Mathf.Min(dist, (l1 + l2) * 0.995f);
        Vector3 dir = toT / dist;

        Vector3 bend = poleDir - dir * Vector3.Dot(poleDir, dir);
        if (bend.sqrMagnitude < 0.0001f) bend = Vector3.Cross(dir, Vector3.up);
        bend.Normalize();

        float cosA = (l1 * l1 + d * d - l2 * l2) / (2f * l1 * d);
        float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
        Vector3 elbow = pa + dir * (l1 * cosA) + bend * (l1 * sinA);

        a.rotation = Quaternion.FromToRotation(pb - pa, elbow - pa) * a.rotation;
        // the forearm and hand moved with the upper arm: now aim the forearm at the target
        b.rotation = Quaternion.FromToRotation(c.position - b.position, (pa + dir * d) - b.position) * b.rotation;
    }
}
