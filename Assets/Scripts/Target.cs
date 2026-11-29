using UnityEngine;

// Shootable dummy: flashes when hit, dies, respawns after a few seconds.
// With a character model that has a death clip it plays that clip; otherwise it falls over like before.
public class Target : MonoBehaviour
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    // set by LevelBuilder when a character model with animations was built (null for the primitive dummy)
    public ModelAnim anim;

    float hp = 100f;
    bool dead;
    float respawnAt, fall, flash;
    Renderer[] rends;
    Collider col;
    Quaternion upRot;
    MaterialPropertyBlock mpb;

    void Awake()
    {
        rends = GetComponentsInChildren<Renderer>();
        col = GetComponent<Collider>();
        upRot = transform.rotation;
        mpb = new MaterialPropertyBlock();
    }

    // returns true if this hit killed the target
    public bool Hit(float damage)
    {
        if (dead) return false;
        hp -= damage;
        flash = 0.08f;
        mpb.SetColor(BaseColorId, new Color(2.5f, 2.5f, 2.5f));
        for (int i = 0; i < rends.Length; i++) rends[i].SetPropertyBlock(mpb);
        if (hp <= 0f)
        {
            dead = true;
            col.enabled = false;
            fall = 0f;
            respawnAt = Time.time + 3f;
            if (anim != null && anim.HasDeath) anim.PlayDeath();
            return true;
        }
        return false;
    }

    void Update()
    {
        if (flash > 0f)
        {
            flash -= Time.deltaTime;
            if (flash <= 0f)
                for (int i = 0; i < rends.Length; i++) rends[i].SetPropertyBlock(null);
        }
        if (dead)
        {
            bool animatedDeath = anim != null && anim.HasDeath;
            if (!animatedDeath)
            {
                fall = Mathf.Min(1f, fall + Time.deltaTime * 3f);
                transform.rotation = upRot * Quaternion.Euler(-85f * Mathf.SmoothStep(0f, 1f, fall), 0f, 0f);
            }
            if (Time.time > respawnAt)
            {
                dead = false;
                hp = 100f;
                transform.rotation = upRot;
                col.enabled = true;
                if (anim != null) anim.PlayIdle();
            }
        }
    }
}
