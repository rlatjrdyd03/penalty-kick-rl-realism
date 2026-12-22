using System;
using Unity.MLAgents.Actuators;
using UnityEngine;

namespace PenaltyKick.Bots.UnityBridge
{
    /// <summary>
    /// 에이전트(Unity·ML-Agents)와 순수 C# 봇 사이의 작은 다리.
    /// · Vector3 → Vec3 변환
    /// · 봇이 채운 float[]를 ML-Agents 행동 버퍼로 복사
    /// </summary>
    public static class BotBridge
    {
        /// <summary>Unity Vector3를 봇용 Vec3로 바꾼다. 예: transform.position.ToVec3()</summary>
        public static Vec3 ToVec3(this Vector3 v) => new Vec3(v.x, v.y, v.z);

        /// <summary>봇용 Vec3를 Unity Vector3로 바꾼다. 예: ballRb.linearVelocity = shot.Velocity.ToVector3()</summary>
        public static Vector3 ToVector3(this Vec3 v) => new Vector3(v.X, v.Y, v.Z);

        /// <summary>봇이 채운 행동 배열을 Heuristic()의 actionsOut.ContinuousActions에 그대로 복사한다.</summary>
        public static void CopyTo(float[] botActions, in ActionBuffers actionsOut)
        {
            var continuous = actionsOut.ContinuousActions;
            if (botActions == null || botActions.Length != continuous.Length)
                throw new ArgumentException(
                    $"봇 행동 개수({botActions?.Length})와 Behavior Parameters의 연속 행동 개수({continuous.Length})가 다릅니다.");
            for (int i = 0; i < botActions.Length; i++) continuous[i] = botActions[i];
        }
    }
}
