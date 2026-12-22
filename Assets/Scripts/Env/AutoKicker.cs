using UnityEngine;
using PenaltyKick.Bots;
using PenaltyKick.Bots.UnityBridge;

public class AutoKicker : MonoBehaviour
{
    public PenaltyEnv env;
    public float speed = 25f;
    int goals, saves, misses;

    void OnEnable() { env.EpisodeEnded += OnEnded; }
    void OnDisable() { env.EpisodeEnded -= OnEnded; }
    void Start() { env.ResetEpisode(); Kick(); }

    float lastY, lastZ;

    void Kick()
    {
        lastY = Random.Range(0.2f, 2.3f);
        lastZ = Random.Range(-3.9f, 3.9f);
        Vec3 ballLocal = env.ToGoal(env.ballStart.position).ToVec3();   // 골대 기준 좌표 (골라인 x = 0)
        var shot = ShotLaunch.Solve(ballLocal, lastY, lastZ, speed);     // 목표·세기 → 초기 속도
        env.ball.linearVelocity = env.goalCenter.TransformDirection(shot.Velocity.ToVector3());
    }

    void OnEnded(KickResult r, Vector3 hit, float time)
    {
        if (r == KickResult.Goal) goals++;
        else if (r == KickResult.Save) saves++;
        else misses++;
        int n = goals + saves + misses;
        Debug.Log($"#{n} {r} 목표 y={lastY:F2} z={lastZ:F2} → 실제 y={hit.y:F2} z={hit.z:F2} t={time:F2}s  골 {(float)goals / n:P0} 선방 {(float)saves / n:P0} 밖 {(float)misses / n:P0}");
        env.ResetEpisode();
        Kick();
        env.NotifyKick();
    }
}