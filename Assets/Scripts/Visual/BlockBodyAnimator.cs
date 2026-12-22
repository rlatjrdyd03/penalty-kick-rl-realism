using System.Collections.Generic;
using UnityEngine;
using PenaltyKick.Bots;
using PenaltyKick.Mechanics;

/// <summary>
/// 블록 인형(몸통 캡슐 + 팔다리 기둥 4개 + 손발)을 에이전트 상태에 맞춰 움직인다. <b>보이는 것만</b> 다룬다.
/// - 콜라이더 없음. 에이전트의 위치·회전·관측·행동은 읽기만 하고 바꾸지 않는다 (키퍼가 보는 슈터 몸 방향도 그대로).
/// - 슈터: 달리기(속도 비례 팔다리 흔들기) → 킥 확정(ShooterAgent.KickPhase == Locked) 순간 오른발 뒤로 → 0.12초 뒤 발사 순간 공에 닿게 앞으로.
/// - 키퍼: 대기 자세(팔 벌림) → 다이브 때 몸 전체를 다이브 방향으로 눕히고 두 팔을 그쪽으로 뻗음.
/// 메뉴 Penalty > Body > Create Block Bodies가 만들고 연결한다.
/// </summary>
[DisallowMultipleComponent]
public class BlockBodyAnimator : MonoBehaviour
{
    public enum BodyRole { Shooter, Goalie }

    public BodyRole role;
    public ShooterAgent shooter;
    public GoalieAgent goalie;

    [Header("회전축 (어깨·엉덩이)")]
    public Transform armL;
    public Transform armR;
    public Transform legL;
    public Transform legR;

    [Header("각도 (도) - 사람 범위")]
    public float runLegSwing = 40f;       // 달리기 다리 앞뒤
    public float runArmSwing = 35f;       // 달리기 팔 앞뒤
    public float strideLength = 1.6f;     // 한 걸음 주기에 가는 거리 (m)
    public float kickBack = 55f;          // 킥 전 뒤로 빼기
    public float kickContact = 20f;       // 발이 공에 닿는 각도 (공이 몸 앞 0.3 m)
    public float kickFollow = 75f;        // 차고 난 뒤 따라 올라가기
    public float fireDelay = 0.12f;       // 킥 확정 → 발사 (KickController 기본값과 같게)
    public float keeperArmReady = 45f;    // 키퍼 대기 자세 팔 벌림
    public float keeperArmDive = 165f;    // 다이브 때 팔 (머리 위로 뻗기)

    [Header("만들 때 숨긴 원래 모양 (Remove Block Bodies가 다시 켬)")]
    public List<Renderer> hiddenRenderers = new List<Renderer>();

    float phase, amp, lockClock = -1f, fireClock = -1f;
    bool wasDived;
    Vector3 lastRoot;

    static Quaternion Limb(float forward, float side) => Quaternion.Euler(-forward, 0f, side);   // 앞(+), 옆으로 들기(+ = 몸 오른쪽)
    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    /// <summary>
    /// 기본 자세: 키퍼는 슈터 쪽(골대 기준 −X)을 보고 팔을 벌린 대기 자세, 슈터는 차렷.
    /// Play 전(편집 화면)에도 맞게 보이도록 메뉴가 만들 때 한 번 부르고, Play 시작 때도 부른다.
    /// </summary>
    public void ApplyRestPose()
    {
        if (armL == null || armR == null || legL == null || legR == null) return;
        if (role == BodyRole.Goalie && goalie != null && goalie.env != null && goalie.env.goalCenter != null)
        {
            var gc = goalie.env.goalCenter;
            transform.rotation = Quaternion.LookRotation(gc.TransformDirection(Vector3.left), gc.TransformDirection(Vector3.up));
            armL.localRotation = Limb(15f, -keeperArmReady);
            armR.localRotation = Limb(15f, keeperArmReady);
            legL.localRotation = Limb(0f, -8f);
            legR.localRotation = Limb(0f, 8f);
        }
        else
        {
            armL.localRotation = Limb(0f, -5f);
            armR.localRotation = Limb(0f, 5f);
            legL.localRotation = Limb(0f, 0f);
            legR.localRotation = Limb(0f, 0f);
        }
    }

    void Start() => ApplyRestPose();

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (role == BodyRole.Shooter && shooter != null && shooter.env != null) AnimateShooter(dt);
        else if (role == BodyRole.Goalie && goalie != null && goalie.env != null) AnimateGoalie(dt);
    }

    void Run(float speed, float maxSpeed, float dt, out float leg, out float arm)
    {
        amp = Mathf.MoveTowards(amp, Mathf.Clamp01(maxSpeed > 0f ? speed / maxSpeed : 0f), dt / 0.15f);
        phase += speed * dt / Mathf.Max(0.1f, strideLength) * 2f * Mathf.PI;
        float s = Mathf.Sin(phase);
        leg = amp * runLegSwing * s;
        arm = amp * runArmSwing * s;
    }

    void AnimateShooter(float dt)
    {
        var env = shooter.env;
        Vector3 root = shooter.transform.position;
        if ((root - lastRoot).sqrMagnitude > 1f) { lockClock = fireClock = -1f; phase = 0f; }   // 판이 바뀌어 순간이동함
        lastRoot = root;

        Vector3 v = shooter.VelLocal;
        float speed = new Vector2(v.x, v.z).magnitude;
        bool kicked = env.Kicked;                                          // 발사됨 (FireNow 이후)
        bool locked = !kicked && shooter.KickPhase == KickPhase.Locked;    // 킥 확정, 발사 대기 (0.12초)

        if (kicked) { if (fireClock < 0f) fireClock = 0f; else fireClock += dt; }
        else if (locked) { if (lockClock < 0f) lockClock = 0f; else lockClock += dt; }
        else { lockClock = fireClock = -1f; }

        Run(speed, BotSpec.ShooterMaxRunSpeed, dt, out float leg, out float arm);
        float kick, balance = 0f;
        if (fireClock >= 0f)
        {
            kick = Mathf.Lerp(kickContact, kickFollow, Smooth(fireClock / 0.12f));                 // 차고 따라 올라감
            kick = Mathf.Lerp(kick, 0f, Smooth((fireClock - 0.6f) / 0.4f));                        // 0.6초 뒤 천천히 내림
            balance = Mathf.Lerp(35f, 0f, Smooth((fireClock - 0.6f) / 0.4f));
        }
        else if (lockClock >= 0f)
        {
            float t = lockClock / Mathf.Max(0.01f, fireDelay);                                     // 0 → 1 = 확정 → 발사
            kick = t < 0.5f ? Mathf.Lerp(0f, -kickBack, Smooth(t / 0.5f))
                            : Mathf.Lerp(-kickBack, kickContact, Smooth((t - 0.5f) / 0.5f));     // 발사 순간 공에 닿음
            balance = 35f * Smooth(t);
        }
        else kick = float.NaN;

        bool kicking = !float.IsNaN(kick);
        legL.localRotation = Limb(kicking ? 0f : leg, 0f);
        legR.localRotation = Limb(kicking ? kick : -leg, 0f);
        armL.localRotation = Limb(kicking ? 0f : -arm, -(kicking ? balance : 5f));                // 왼팔 옆으로 들어 균형
        armR.localRotation = Limb(kicking ? 0f : arm, 5f);
    }

    // ---- 키퍼 다이브 (보이는 몸만 포물선) ----
    // 판정 구(에이전트 중심)는 다이브 목표까지 6.7 m/s 직선으로 가고 도착하면 그 자리에 멈춘다 (시뮬레이션·학습과 같은 규칙, 그대로 둠).
    // 보이는 몸은 같은 출발점·도착점·도착 시각을 지나는 "중력 포물선"으로 날아간다:
    //   p(τ) = 직선 위치 + 위로 ½·g·τ·(T − τ)   (T = 직선 이동 시간). 두 끝에서 판정 구와 정확히 겹치고, 가운데서 최대 g·T²/8(코너 약 0.3 m) 위.
    // 도착 뒤에는 도착 순간 속도 그대로 중력으로 떨어져 땅에 눕고, 옆으로 조금 미끄러지다 멈춘다 (판정 구는 공중에 그대로, 보이지 않음).
    const float G = 9.81f;
    const float LyingHeight = 0.18f;          // 누웠을 때 몸 중심 높이 (몸통 반지름)
    public float landingFriction = 6f;        // 땅에 닿은 뒤 미끄러짐 감속 (m/s², 마찰계수 약 0.6)
    public float maxSlide = 0.4f;             // 도착점에서 더 날아가거나 미끄러지는 최대 거리 (m)

    Vector3 diveA, diveB, visPos, visVel;    // 골대 기준 좌표
    float diveT, sinceArrive = -1f;
    bool landed;

    void AnimateGoalie(float dt)
    {
        var env = goalie.env;
        var gc = env.goalCenter;
        bool dived = goalie.HasDived;
        Vector3 rootLocal = env.ToGoal(goalie.transform.position);
        Vector3 fwd = gc.TransformDirection(Vector3.left);       // 늘 슈터 쪽
        Vector3 up = gc.TransformDirection(Vector3.up);

        if (dived && !wasDived)
        {
            diveA = rootLocal;
            diveB = new Vector3(rootLocal.x, goalie.DiveTarget.y, goalie.DiveTarget.z);
            diveT = Mathf.Max(0.05f, (diveB - diveA).magnitude / BotSpec.MaxDiveSpeed);
            sinceArrive = -1f;
            landed = false;
        }
        wasDived = dived;

        if (!dived)
        {
            transform.position = goalie.transform.position;       // 판정 구와 같은 자리
            transform.rotation = Quaternion.LookRotation(fwd, up);
            Vector3 v = goalie.VelLocal;
            Run(Mathf.Abs(v.z), BotSpec.GoalieMaxLateralSpeed, dt, out float shuffle, out _);
            armL.localRotation = Limb(15f, -keeperArmReady);
            armR.localRotation = Limb(15f, keeperArmReady);
            legL.localRotation = Limb(0f, -(8f + 0.25f * Mathf.Abs(shuffle)));
            legR.localRotation = Limb(0f, 8f + 0.25f * Mathf.Abs(shuffle));
            return;
        }

        // 다이브 방향: 몸의 위쪽(머리)이 향할 쪽. 아래로 가는 다이브는 옆으로 수평 (머리가 땅을 향하지 않게)
        Vector3 d = diveB - diveA;
        d.x = 0f;
        d.y = Mathf.Max(d.y, 0f);
        bool sideways = Mathf.Abs(d.z) > 0.3f;                    // 옆으로 뛰면 눕고, 가운데로 뛰면(점프) 서서 내려옴
        Vector3 side = sideways ? new Vector3(0f, 0f, Mathf.Sign(d.z)) : Vector3.up;
        Vector3 dirFlight = d.sqrMagnitude > 0.01f ? d.normalized : Vector3.up;

        float total = (diveB - diveA).magnitude;
        float progress = total > 1e-4f ? Mathf.Clamp01((rootLocal - diveA).magnitude / total) : 1f;
        bool arrived = progress >= 0.999f;
        if (arrived && sinceArrive < 0f)
        {
            sinceArrive = 0f;
            visPos = diveB;
            visVel = (diveB - diveA) / diveT + Vector3.up * (-0.5f * G * diveT);   // 포물선 끝의 속도
            visVel.y = Mathf.Min(visVel.y, 0f);   // 팔을 다 뻗은 도착점이 가장 높은 곳: 더 올라가지 않고 떨어지기 시작
        }
        if (sinceArrive >= 0f) sinceArrive += dt;

        // 몸 기울기: 날아가는 동안 다이브 방향으로, 도착 뒤 떨어지면서 완전히 옆으로 눕기 (가운데 점프는 다시 섬)
        float lean = arrived ? 1f : Smooth(progress / 0.7f);
        Vector3 bodyUp = Vector3.Slerp(Vector3.up, dirFlight, lean);
        if (sinceArrive >= 0f) bodyUp = Vector3.Slerp(bodyUp, side, Smooth(sinceArrive / 0.3f));
        bodyUp.Normalize();
        // 땅에 닿을 때 몸 중심 높이: 서 있으면 1.0 m, 옆으로 누우면 0.18 m (몸이 기운 만큼 사이)
        float floor = LyingHeight + (1f - LyingHeight) * Mathf.Abs(bodyUp.y);

        if (!arrived)
        {
            // 비행 중: 판정 구 위치 + 중력 포물선 높이 (두 끝에서 판정 구와 일치)
            float tau = progress * diveT;
            visPos = rootLocal + Vector3.up * (0.5f * G * tau * (diveT - tau));
        }
        else if (!landed)
        {
            // 도착 뒤: 판정 구는 멈추지만 몸은 중력으로 떨어짐. 옆 속도는 빠르게 줄어듦 (몸을 뻗어 멈추는 느낌)
            visVel.y -= G * dt;
            visVel.z *= Mathf.Exp(-dt / 0.12f);
            visPos += new Vector3(0f, visVel.y * dt, visVel.z * dt);
            if (visPos.y <= floor) { visPos.y = floor; visVel.y = 0f; landed = true; }
        }
        else
        {
            // 땅 위: 마찰로 미끄러지다 멈춤, 몸 높이는 누운 자세 높이로
            float hv = Mathf.Abs(visVel.z), nv = Mathf.Max(0f, hv - landingFriction * dt);
            visVel.z = hv > 1e-4f ? visVel.z * (nv / hv) : 0f;
            visPos += new Vector3(0f, 0f, visVel.z * dt);
            visPos.y = Mathf.MoveTowards(visPos.y, floor, dt);
        }
        if (arrived)
        {
            float drift = visPos.z - diveB.z;                     // 도착점에서 너무 멀리 가지 않게
            if (Mathf.Abs(drift) > maxSlide) { visPos.z = diveB.z + Mathf.Sign(drift) * maxSlide; visVel.z = 0f; }
            float wall = Mathf.Max(Mathf.Abs(diveB.z), BotSpec.GoalHalfWidth - 0.15f);   // 골대 기둥을 뚫고 나가지 않게
            visPos.z = Mathf.Clamp(visPos.z, -wall, wall);
            visPos.x = diveB.x;
        }
        visPos.y = Mathf.Max(visPos.y, LyingHeight);

        transform.position = env.FromGoal(visPos);
        transform.rotation = Quaternion.LookRotation(fwd, gc.TransformDirection(bodyUp));

        // 팔: 다이브 쪽으로 머리 위 뻗기 / 다리: 박차는 느낌으로 살짝 벌렸다 모음
        float arms = Mathf.Lerp(keeperArmReady, keeperArmDive, Smooth(lean));
        armL.localRotation = Limb(Mathf.Lerp(15f, 0f, lean), -arms);
        armR.localRotation = Limb(Mathf.Lerp(15f, 0f, lean), arms);
        float kickOff = progress < 0.999f ? 12f * Mathf.Sin(Mathf.PI * progress) : 4f;
        legL.localRotation = Limb(-kickOff * 0.5f, -(3f + kickOff));
        legR.localRotation = Limb(kickOff * 0.5f, 3f + kickOff);
    }
}
