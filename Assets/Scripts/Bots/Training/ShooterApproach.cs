using System;

namespace PenaltyKick.Bots.Training
{
    /// <summary>
    /// 학습용 슈터 봇의 공통 동작: 공을 향해 일정 속도로 다가가고, 슛목표·세기는 매 스텝 같은 값으로 채운다.
    /// 킥 확정(공 0.3 m 안)과 발사는 에이전트 코드가 한다.
    /// </summary>
    public static class ShooterApproach
    {
        /// <param name="aimY">노릴 높이 (m, 0~3.0, 골대 높이 2.44 m 위도 가능)</param>
        /// <param name="aimZ">노릴 좌우 위치 (m, −4.5~4.5, 골대 밖도 가능)</param>
        /// <param name="powerFraction">슛 세기 = 최대 속도의 몇 배 (0~1)</param>
        /// <param name="speedFraction">달리는 속도 = 최대 이동 속도의 몇 배 (0 초과~1)</param>
        public static void Fill(in ShooterView view, float[] actions,
                                float aimY, float aimZ, float powerFraction, float speedFraction = 0.7f)
        {
            if (actions == null || actions.Length != ShooterAct.Size)
                throw new ArgumentException($"슈터 행동 배열은 길이 {ShooterAct.Size}여야 합니다.");
            if (speedFraction <= 0f || speedFraction > 1f)
                throw new ArgumentOutOfRangeException(nameof(speedFraction), "0 초과 1 이하여야 합니다.");
            if (powerFraction < 0f || powerFraction > 1f)
                throw new ArgumentOutOfRangeException(nameof(powerFraction), "0 이상 1 이하여야 합니다.");

            // 1) 이동: 내 위치 → 공 방향 (x-z 평면, 높이 y는 무시)
            float dx = view.BallPos.X - view.SelfPos.X;
            float dz = view.BallPos.Z - view.SelfPos.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);

            if (dist <= BotSpec.KickReach)                      // 공 0.3 m 안: 멈추고 킥을 기다림
            {
                actions[ShooterAct.MoveX] = 0f;
                actions[ShooterAct.MoveZ] = 0f;
            }
            else                                                 // 방향을 길이 1로 만든 뒤 속도 비율을 곱함
            {
                actions[ShooterAct.MoveX] = dx / dist * speedFraction;
                actions[ShooterAct.MoveZ] = dz / dist * speedFraction;
            }

            // 2) 슛목표·세기: 접근 중에도 늘 같은 값 (언제 킥이 확정돼도 같은 슛)
            actions[ShooterAct.AimY] = ActionScale.AimHeightToAct(aimY);
            actions[ShooterAct.AimZ] = ActionScale.AimSideToAct(aimZ);
            actions[ShooterAct.Power] = ActionScale.SpeedToAct(powerFraction * BotSpec.MaxShotSpeed);
        }
    }
}
