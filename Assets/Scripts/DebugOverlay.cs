using System.Text;
using UnityEngine;

// Temporary on-screen physics diagnostics (top-left, under the FPS counter).
// Delete this file once the floor works.
public class DebugOverlay : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        new GameObject("DebugOverlay").AddComponent<DebugOverlay>();
    }

    string text = "starting...";
    float next;
    GUIStyle style, shadow;

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.4f;
        try { text = Gather(); }
        catch (System.Exception e) { text = "overlay error: " + e.Message; }
    }

    string Gather()
    {
        var sb = new StringBuilder();

        var cc = FindObjectOfType<CharacterController>();
        if (cc == null) sb.AppendLine("CharacterController: none");
        else
        {
            Vector3 p = cc.transform.position;
            sb.AppendLine("player pos " + p.x.ToString("F1") + ", " + p.y.ToString("F1") + ", " + p.z.ToString("F1") + "  layer " + cc.gameObject.layer);
            sb.AppendLine("grounded " + cc.isGrounded + "  flags " + cc.collisionFlags + "  enabled " + cc.enabled);
        }

        sb.AppendLine("colliders: total " + FindObjectsOfType<Collider>().Length + ", box " + FindObjectsOfType<BoxCollider>().Length);

        var floor = GameObject.Find("Floor");
        if (floor == null) sb.AppendLine("Floor object: MISSING");
        else
        {
            var c = floor.GetComponent<Collider>();
            if (c == null) sb.AppendLine("Floor collider: NONE");
            else sb.AppendLine("Floor collider: " + c.GetType().Name + " enabled " + c.enabled + " top y " + c.bounds.max.y.ToString("F2") + " width " + c.bounds.size.x.ToString("F0"));
        }

        var hits = Physics.RaycastAll(new Vector3(0f, 10f, -25f), Vector3.down, 50f);
        if (hits.Length == 0) sb.AppendLine("ray down from (0,10,-25): NO HIT");
        else
        {
            RaycastHit best = hits[0];
            for (int i = 1; i < hits.Length; i++) if (hits[i].distance < best.distance) best = hits[i];
            sb.AppendLine("ray down: " + hits.Length + " hit(s), nearest " + best.collider.name + " at " + best.distance.ToString("F1"));
        }

        sb.AppendLine("gravity y " + Physics.gravity.y + "  timeScale " + Time.timeScale + "  ignore(2,0) " + Physics.GetIgnoreLayerCollision(2, 0));
        return sb.ToString();
    }

    void OnGUI()
    {
        if (style == null)
        {
            int size = Mathf.Max(14, Screen.height / 42);
            style = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = false };
            style.normal.textColor = Color.yellow;
            shadow = new GUIStyle(style);
            shadow.normal.textColor = Color.black;
        }
        float y = Screen.height * 0.08f;
        var r = new Rect(20f, y, Screen.width * 0.8f, Screen.height * 0.6f);
        GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, shadow);
        GUI.Label(r, text, style);
    }
}
