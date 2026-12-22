namespace PenaltyKick.Bots
{
    /// <summary>슈터 봇이 보는 정보. 슈터는 지연 없음.</summary>
    public struct ShooterView
    {
        public Vec3 SelfPos, SelfVel;       // 슈터 위치·속도
        public Vec3 BallPos;                // 공 위치
        public Vec3 GoaliePos, GoalieVel;   // 키퍼 위치·속도
        public bool GoalieDived;            // 키퍼가 이미 다이브를 시작했는지
        public int StepsLeft;               // 에피소드 남은 스텝
    }

    /// <summary>키퍼 봇이 보는 정보. 에이전트 코드가 6스텝 전 값을 넣어 준다(지연 적용은 봇 밖에서).</summary>
    public struct GoalieView
    {
        public Vec3 SelfPos, SelfVel;                     // 키퍼 위치·속도
        public Vec3 ShooterPos, ShooterVel, ShooterFacing; // 슈터 위치·속도·몸 방향(단위 벡터)
        public Vec3 BallPos, BallVel;                     // 공 위치·속도
        public bool BallKicked;                           // 공이 이미 차였는지 (지연된 정보)
        public bool HasDived;                             // 내가 이미 다이브했는지
    }
}
