using System;
using UnityEngine;
using PenaltyKick.Bots;

public enum KickResult { Goal, Save, Miss }

public class PenaltyEnv : MonoBehaviour
{
    [Header("참조 (PenaltyArena 안의 Anchors)")]
    public Rigidbody ball;
    public Transform goalCenter;   // PenaltyArena/Anchors/GoalCenter
    public Transform ballStart;    // PenaltyArena/Anchors/BallStart

    [Header("규격 (m)")]
    public float goalHalfWidth = 3.66f;
    public float goalHeight = 2.44f;
    public float ballRadius = 0.11f;
    public float maxSecondsAfterKick = 3f;   // 발사 후 이 시간 안에 판정이 안 나면 Miss
    public float preKickSafetySeconds = 5f;  // 발사 전 안전장치 (보통은 1.6초 킥 제한이 먼저 끝냄)

    // 결과, 골라인 통과 지점(골대 기준 좌표), 걸린 시간
    public event Action<KickResult, Vector3, float> EpisodeEnded;

    public event Action BallLaunched;

    public Vector3? GoalLineHit { get; private set; }
    public bool GroundTouchedAfterKick { get; private set; }
    public bool FrameTouchedAfterKick { get; private set; }

    Vector3 prevLocal;
    Vector3 prevVelLocal;                                 // 직전 물리 스텝(충돌 전) 공 속도, 골대 기준
    float timer;
    bool running;
    public float KickTime { get; private set; } = -1f;   // 발사 순간 (판 시작부터 초), 발사 전이면 −1
    public bool Kicked => KickTime >= 0f;
    public float Now => timer;                            // 같은 시계 (다이브 시각 기록용)
    public bool KeeperTouched { get; private set; }       // 이번 판에 공이 키퍼에 닿았는지 (Save, 또는 밖으로 가던 공 → Miss)

    // 월드 좌표 ↔ 골대 기준 좌표 (x: 골라인까지 거리, y: 높이, z: 좌우)
    public Vector3 ToGoal(Vector3 world) => goalCenter.InverseTransformPoint(world);
    public Vector3 FromGoal(Vector3 local) => goalCenter.TransformPoint(local);

    public void ResetEpisode()
    {
        ball.linearVelocity = Vector3.zero;
        ball.angularVelocity = Vector3.zero;
        ball.position = ballStart.position;
        prevLocal = ToGoal(ballStart.position);
        prevVelLocal = Vector3.zero;
        KeeperTouched = false;
        timer = 0f;
        KickTime = -1f;
        GoalLineHit = null;
        GroundTouchedAfterKick = false;
        FrameTouchedAfterKick = false;
        running = true;
    }

    void FixedUpdate()
    {
        if (!running) return;
        timer += Time.fixedDeltaTime;
        Vector3 local = ToGoal(ball.position);

        if (prevLocal.x < 0f && local.x >= 0f)          // 이번 스텝에 골라인을 넘음
        {
            float t = -prevLocal.x / (local.x - prevLocal.x);
            Vector3 hit = Vector3.Lerp(prevLocal, local, t);
            GoalLineHit = hit;
            bool inside = Mathf.Abs(hit.z) < goalHalfWidth - ballRadius
                       && hit.y < goalHeight - ballRadius;
            End(inside ? KickResult.Goal : KickResult.Miss, hit);
            return;
        }
        bool flightOver = Kicked && timer - KickTime >= maxSecondsAfterKick;
        bool neverKicked = !Kicked && timer >= preKickSafetySeconds;
        if (flightOver || neverKicked) { End(KickResult.Miss, local); return; }

        prevLocal = local;   // 판이 계속될 때만: 다음 스텝 보간의 출발점
        prevVelLocal = goalCenter.InverseTransformDirection(ball.linearVelocity);
    }

    // 공이 키퍼(태그 Keeper) 콜라이더에 닿으면 BallContact가 부름 → 선방.
    // 단, 닿기 직전 공이 그대로 갔으면 골대 밖이었다면 Miss (11/29 석용 제안). 키퍼 보상은 Save·Miss 모두 +1이라 학습엔 영향 없고 기록만 바뀜.
    // Miss일 때 hit는 "그대로 갔으면 골라인을 지났을 지점", Save일 때는 닿은 위치 (전과 같음)
    public void NotifyKeeperTouch()
    {
        if (!running) return;                       // 이미 끝난 판이면 무시
        // 발사 전 접촉은 무시 (11/29 동현 발견: t=0 가짜 Save).
        // 선방으로 판이 끝나면 같은 물리 스텝 안에서 다음 판이 바로 시작되는데, 공이 판정 구와 다이브 캡슐에 동시에 닿았으면
        // 남은 충돌 콜백이 새 판에서 다시 불려 공을 차기도 전에 Save로 끝났음
        if (!Kicked) return;
        KeeperTouched = true;
        if (GoalLinePredict.Cross(new Vec3(prevLocal.x, prevLocal.y, prevLocal.z),
                                            new Vec3(prevVelLocal.x, prevVelLocal.y, prevVelLocal.z), out float y, out float z)
                   && !GoalLinePredict.Inside(y, z))
        {
            End(KickResult.Miss, new Vector3(0f, y, z));
            return;
        }
        End(KickResult.Save, ToGoal(ball.position));
    }

    // 1.6초 안에 킥을 확정하지 못하면(KickController.TimedOut) 슈터가 부름 → Miss
    public void NotifyKickTimeout()
    {
        if (!running) return;
        End(KickResult.Miss, ToGoal(ball.position));
    }

    // 공을 실제로 발사한 순간 슈터(또는 AutoKicker)가 부름 → 발사 시각 기록
    public void NotifyKick()
    {
        if (!running || Kicked) return;
        KickTime = timer;
        BallLaunched?.Invoke();
    }

    public void RecordBallContact(string colliderName)
    {
        if (!running || !Kicked) return;
        if (colliderName == "Ground") GroundTouchedAfterKick = true;
        if (colliderName == "LeftPost" || colliderName == "RightPost" || colliderName == "Crossbar")
            FrameTouchedAfterKick = true;
    }

    void End(KickResult r, Vector3 hitLocal)
    {
        running = false;
        EpisodeEnded?.Invoke(r, hitLocal, timer);
    }
}