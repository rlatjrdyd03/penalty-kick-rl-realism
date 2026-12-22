using System;

namespace PenaltyKick.Bots.Training
{
    /// <summary>골대의 네 구석. 왼쪽 = −Z, 오른쪽 = +Z (월드 좌표 기준) [확인 필요]</summary>
    public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

    /// <summary>구석 → 노릴 지점(m). 코너 고정·무작위 구석 슈터가 같이 쓴다.</summary>
    public static class CornerAim
    {
        /// <param name="margin">포스트·바닥·크로스바에서 이만큼 안쪽 (m)</param>
        public static void Target(Corner corner, float margin, out float y, out float z)
        {
            if (margin < 0f || margin >= BotSpec.GoalHeight / 2f)
                throw new ArgumentOutOfRangeException(nameof(margin), "0 이상, 골대 높이의 절반(1.22 m) 미만이어야 합니다.");

            bool top = corner == Corner.TopLeft || corner == Corner.TopRight;
            bool right = corner == Corner.TopRight || corner == Corner.BottomRight;

            y = top ? BotSpec.GoalHeight - margin : margin;                   // 위: 크로스바 아래, 아래: 바닥 위
            z = (right ? 1f : -1f) * (BotSpec.GoalHalfWidth - margin);       // 포스트 안쪽
        }
    }
}
