using UnityEngine;

// First-person movement, look, health, dash and camera feel. All input comes from TouchControls.
// The player always runs on real time: only the world (enemies, bullets) follows GameTime.Scale.
public class PlayerController : MonoBehaviour
{
    public float WalkSpeed = 5.2f;
    public float SprintSpeed = 8.6f;
    public float JumpHeight = 1.2f;
    public float Gravity = -24f;
    public float LookSensitivity = 0.16f;   // degrees per pixel at 1080p (multiplied by the Settings sensitivity slider)

    public float MaxHealth = 100f;
    public float Health = 100f;
    public bool Frozen;                      // title screen, death, results

    public const float DashTime = 0.20f;
    public const float DashSpeed = 17f;
    public const float DashCooldown = 0.85f;

    CharacterController cc;
    Transform camRoot;
    Camera cam;
    AudioSource stepSrc;
    AudioClip stepClip, whooshClip, hurtClip;

    float pitch, recoilPitch, vy, bobT, landDip, stepDist, pendingLand, lastVy;
    float dashT, dashCd, invulnT, shake, roll;
    Vector3 horizVel, dashDir, aimPoint;
    float aimRate;
    int aimFrame = -100;
    bool wasGrounded = true;

    public bool IsSprinting { get; private set; }
    public bool IsGrounded { get { return cc != null && cc.isGrounded; } }
    public float HorizontalSpeed { get; private set; }
    public float VerticalVelocity { get { return vy; } }
    public Vector2 LookDeltaDeg { get; private set; }
    public Camera Cam { get { return cam; } }
    public Vector3 Velocity { get { return cc != null ? cc.velocity : Vector3.zero; } }
    public bool Dead { get; private set; }
    public bool IsDashing { get { return dashT > 0f; } }
    public float DashBlend { get; private set; }
    public float DashReady01 { get { return Mathf.Clamp01(1f - dashCd / DashCooldown); } }
    public bool Invulnerable { get { return invulnT > 0f || (DeadEye.I != null && DeadEye.I.Executing); } }
    public Vector3 EyePos { get { return camRoot != null ? camRoot.position : transform.position + Vector3.up * 1.6f; } }

    public float ConsumeLand() { float l = pendingLand; pendingLand = 0f; return l; }

    public void Init(CharacterController controller, Transform cameraRoot, Camera camera)
    {
        cc = controller; camRoot = cameraRoot; cam = camera;
        stepSrc = gameObject.AddComponent<AudioSource>();
        stepSrc.spatialBlend = 0f; stepSrc.playOnAwake = false; stepSrc.volume = 0.35f;
        stepClip = ProcAudio.Step();
        whooshClip = ProcAudio.Whoosh();
        hurtClip = ProcAudio.Hurt();
    }

    public void AddRecoil(float up, float side)
    {
        recoilPitch += up;
        pitch -= up * 0.35f;
        transform.Rotate(0f, side, 0f);
    }

    public void AddShake(float amount) { shake = Mathf.Max(shake, amount); }

    // Dead Eye drives the camera towards a point while this is called every frame
    public void AimAt(Vector3 point, float rate)
    {
        aimPoint = point;
        aimRate = rate;
        aimFrame = Time.frameCount;
    }

    public float AngleTo(Vector3 point)
    {
        if (cam == null) return 180f;
        return Vector3.Angle(cam.transform.forward, point - cam.transform.position);
    }

    public void Heal(float amount)
    {
        if (Dead) return;
        Health = Mathf.Min(MaxHealth, Health + amount);
    }

    public void TakeDamage(float amount, Vector3 from)
    {
        if (Dead || Invulnerable) return;
        var gm = GameManager.I;
        if (gm == null || !gm.Active) return;
        Health -= amount;
        shake = Mathf.Max(shake, Mathf.Clamp(amount * 0.10f, 0.6f, 2.4f));
        if (stepSrc != null && hurtClip != null) { stepSrc.pitch = Random.Range(0.9f, 1.1f); stepSrc.PlayOneShot(hurtClip, 0.8f); }
        if (TouchControls.I != null) TouchControls.I.Hurt(Mathf.Clamp01(amount / 28f));
        if (Health <= 0f)
        {
            Health = 0f;
            Dead = true;
            gm.OnPlayerDied();
        }
    }

    public void Teleport(Vector3 pos, float yaw)
    {
        cc.enabled = false;
        transform.position = pos;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        cc.enabled = true;
        vy = 0f; horizVel = Vector3.zero; dashT = 0f; dashCd = 0f; invulnT = 0.5f;
        pitch = 0f; recoilPitch = 0f; shake = 0f;
        Health = MaxHealth;
        Dead = false;
    }

    void Update()
    {
        if (cc == null) return;
        float dt = GameTime.RealDt;
        float ads = WeaponController.AdsBlend;
        bool executing = DeadEye.I != null && DeadEye.I.Executing;
        bool deadEyeOn = DeadEye.I != null && (DeadEye.I.Active || DeadEye.I.Executing);

        if (invulnT > 0f) invulnT -= dt;
        if (dashCd > 0f) dashCd -= dt;
        shake = Mathf.Max(0f, shake - dt * 2.4f);

        if (Frozen)
        {
            LookDeltaDeg = Vector2.zero;
            HorizontalSpeed = 0f;
            IsSprinting = false;
            DashBlend = Mathf.MoveTowards(DashBlend, 0f, dt * 8f);
            ApplyCamera(dt, 0f, ads, deadEyeOn);
            return;
        }

        // ---- look (slower while aiming down sights); Dead Eye can take the camera over
        Vector2 d = Vector2.zero;
        if (Time.frameCount - aimFrame <= 1)
        {
            Vector3 to = aimPoint - camRoot.position;
            float flat = Mathf.Sqrt(to.x * to.x + to.z * to.z);
            float wantYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float wantPitch = -Mathf.Atan2(to.y, Mathf.Max(0.001f, flat)) * Mathf.Rad2Deg;
            float k = 1f - Mathf.Exp(-aimRate * dt);
            float yaw = Mathf.LerpAngle(transform.eulerAngles.y, wantYaw, k);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            pitch = Mathf.Clamp(Mathf.Lerp(pitch, wantPitch, k), -85f, 85f);
        }
        else
        {
            d = TouchControls.LookPixels * LookSensitivity * GameSettings.Sensitivity * Mathf.Lerp(1f, 0.55f, ads) * (1080f / Mathf.Max(Screen.height, 1));
            transform.Rotate(0f, d.x, 0f);
            pitch = Mathf.Clamp(pitch - d.y, -85f, 85f);
        }
        LookDeltaDeg = d;
        recoilPitch = Mathf.Lerp(recoilPitch, 0f, dt * 8f);

        // ---- move
        Vector2 m = TouchControls.Move;
        bool jumpPressed = TouchControls.ConsumeJump();
        bool dashPressed = TouchControls.ConsumeDash();
        if (executing) { m = Vector2.zero; jumpPressed = false; dashPressed = false; }
        IsSprinting = TouchControls.SprintHeld && m.y > 0.3f && !TouchControls.FireHeld && !TouchControls.AdsOn && dashT <= 0f;
        Vector3 wish = transform.right * m.x + transform.forward * m.y;
        if (wish.sqrMagnitude > 1f) wish.Normalize();

        if (dashPressed && dashCd <= 0f)
        {
            dashDir = wish.sqrMagnitude > 0.04f ? wish.normalized : transform.forward;
            dashT = DashTime;
            dashCd = DashCooldown;
            invulnT = DashTime + 0.12f;
            if (stepSrc != null) { stepSrc.pitch = Random.Range(0.95f, 1.1f); stepSrc.PlayOneShot(whooshClip, 0.9f); }
        }

        Vector3 target = wish * (IsSprinting ? SprintSpeed : WalkSpeed * Mathf.Lerp(1f, 0.6f, ads));
        bool grounded = cc.isGrounded;
        if (dashT > 0f)
        {
            dashT -= dt;
            horizVel = dashDir * DashSpeed;
        }
        else
        {
            horizVel = Vector3.MoveTowards(horizVel, target, (grounded ? 48f : 9f) * dt);
        }
        DashBlend = Mathf.MoveTowards(DashBlend, dashT > 0f ? 1f : 0f, dt * 9f);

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

        // footsteps
        float walkAmt = cc.isGrounded ? Mathf.Clamp01(HorizontalSpeed / WalkSpeed) : 0f;
        bobT += dt * (IsSprinting ? 11f : 8.5f) * walkAmt;
        stepDist += HorizontalSpeed * dt;
        if (cc.isGrounded && stepDist > (IsSprinting ? 2.3f : 1.9f) && dashT <= 0f)
        {
            stepDist = 0f;
            stepSrc.pitch = Random.Range(0.85f, 1.1f);
            stepSrc.PlayOneShot(stepClip);
        }
        landDip = Mathf.Lerp(landDip, 0f, dt * 9f);

        ApplyCamera(dt, walkAmt, ads, deadEyeOn);

        // fell out of the world
        if (transform.position.y < -30f)
        {
            if (GameManager.I != null) GameManager.I.PlayerFell();
            else Teleport(LevelBuilder.SpawnPos, 0f);
        }
    }

    void ApplyCamera(float dt, float walkAmt, float ads, bool deadEyeOn)
    {
        float bobK = 1f - 0.6f * ads;
        float strafe = Frozen ? 0f : -TouchControls.Move.x;
        roll = Mathf.Lerp(roll, strafe * 1.3f + DashBlend * (dashDir.sqrMagnitude > 0f ? Vector3.Dot(dashDir, transform.right) * -4f : 0f), dt * 7f);
        float sk = shake;
        float rx = (Random.value * 2f - 1f) * sk * 0.5f;
        float ry = (Random.value * 2f - 1f) * sk * 0.5f;
        float rz = (Random.value * 2f - 1f) * sk * 1.0f;
        camRoot.localRotation = Quaternion.Euler(pitch - recoilPitch + rx, ry, roll + rz);
        camRoot.localPosition = new Vector3(Mathf.Sin(bobT) * 0.012f * walkAmt * bobK,
            1.62f + Mathf.Abs(Mathf.Sin(bobT)) * 0.025f * walkAmt * bobK - landDip, 0f);

        float fovTarget = Mathf.Lerp(IsSprinting ? 80f : 72f, 54f, ads);
        fovTarget += DashBlend * 12f;
        if (deadEyeOn) fovTarget -= 8f;
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fovTarget, dt * 8f);
    }
}
