using UnityEngine;

// First-person movement, look and camera feel. All input comes from TouchControls.
public class PlayerController : MonoBehaviour
{
    public float WalkSpeed = 4.4f;
    public float SprintSpeed = 7.2f;
    public float JumpHeight = 1.15f;
    public float Gravity = -24f;
    public float LookSensitivity = 0.16f;   // degrees per pixel at 1080p

    CharacterController cc;
    Transform camRoot;
    Camera cam;
    AudioSource stepSrc;
    AudioClip stepClip;

    float pitch, recoilPitch, vy, bobT, landDip, stepDist, pendingLand, lastVy;
    Vector3 horizVel;
    bool wasGrounded = true;

    public bool IsSprinting { get; private set; }
    public bool IsGrounded { get { return cc.isGrounded; } }
    public float HorizontalSpeed { get; private set; }
    public float VerticalVelocity { get { return vy; } }
    public Vector2 LookDeltaDeg { get; private set; }

    public float ConsumeLand() { float l = pendingLand; pendingLand = 0f; return l; }

    public void Init(CharacterController controller, Transform cameraRoot, Camera camera)
    {
        cc = controller; camRoot = cameraRoot; cam = camera;
        stepSrc = gameObject.AddComponent<AudioSource>();
        stepSrc.spatialBlend = 0f; stepSrc.playOnAwake = false; stepSrc.volume = 0.35f;
        stepClip = ProcAudio.Step();
    }

    public void AddRecoil(float up, float side)
    {
        recoilPitch += up;
        pitch -= up * 0.35f;
        transform.Rotate(0f, side, 0f);
    }

    void Update()
    {
        if (cc == null) return;
        // cap the step so a long frame (e.g. right after the level builds) can't launch us through the floor
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float ads = WeaponController.AdsBlend;

        // look (slower while aiming down sights)
        Vector2 d = TouchControls.LookPixels * LookSensitivity * Mathf.Lerp(1f, 0.55f, ads) * (1080f / Mathf.Max(Screen.height, 1));
        LookDeltaDeg = d;
        transform.Rotate(0f, d.x, 0f);
        pitch = Mathf.Clamp(pitch - d.y, -85f, 85f);
        recoilPitch = Mathf.Lerp(recoilPitch, 0f, dt * 8f);
        camRoot.localRotation = Quaternion.Euler(pitch - recoilPitch, 0f, 0f);

        // move
        Vector2 m = TouchControls.Move;
        bool jumpPressed = TouchControls.ConsumeJump();
        IsSprinting = TouchControls.SprintHeld && m.y > 0.3f && !TouchControls.FireHeld && !TouchControls.AdsOn;
        Vector3 wish = transform.right * m.x + transform.forward * m.y;
        if (wish.sqrMagnitude > 1f) wish.Normalize();
        Vector3 target = wish * (IsSprinting ? SprintSpeed : WalkSpeed * Mathf.Lerp(1f, 0.6f, ads));
        bool grounded = cc.isGrounded;
        horizVel = Vector3.MoveTowards(horizVel, target, (grounded ? 45f : 8f) * dt);

        if (grounded && vy < 0f) vy = -2f;
        if (jumpPressed && grounded) vy = Mathf.Sqrt(2f * -Gravity * JumpHeight);
        vy += Gravity * dt;
        lastVy = vy;
        cc.Move((horizVel + Vector3.up * vy) * dt);

        // landing
        if (!wasGrounded && cc.isGrounded) { pendingLand = -lastVy > 4f ? -lastVy : 0f; landDip = Mathf.Clamp(pendingLand * 0.012f, 0f, 0.12f); }
        wasGrounded = cc.isGrounded;
        Vector3 v = cc.velocity; v.y = 0f;
        HorizontalSpeed = v.magnitude;

        // footsteps + camera bob
        float walkAmt = cc.isGrounded ? Mathf.Clamp01(HorizontalSpeed / WalkSpeed) : 0f;
        bobT += dt * (IsSprinting ? 11f : 8.5f) * walkAmt;
        stepDist += HorizontalSpeed * dt;
        if (cc.isGrounded && stepDist > (IsSprinting ? 2.3f : 1.9f))
        {
            stepDist = 0f;
            stepSrc.pitch = Random.Range(0.85f, 1.1f);
            stepSrc.PlayOneShot(stepClip);
        }
        landDip = Mathf.Lerp(landDip, 0f, dt * 9f);
        float bobK = 1f - 0.6f * ads;
        camRoot.localPosition = new Vector3(Mathf.Sin(bobT) * 0.012f * walkAmt * bobK,
            1.62f + Mathf.Abs(Mathf.Sin(bobT)) * 0.025f * walkAmt * bobK - landDip, 0f);

        float fovTarget = Mathf.Lerp(IsSprinting ? 80f : 72f, 54f, ads);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fovTarget, dt * 8f);

        // fell out of the world
        if (transform.position.y < -30f)
        {
            cc.enabled = false;
            transform.position = LevelBuilder.SpawnPos;
            cc.enabled = true;
            vy = 0f;
            horizVel = Vector3.zero;
        }
    }
}
