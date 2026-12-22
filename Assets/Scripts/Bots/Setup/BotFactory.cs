using System;
using PenaltyKick.Bots.Evaluation;
using PenaltyKick.Bots.Training;

namespace PenaltyKick.Bots.Setup
{
    /// <summary>에이전트 인스펙터에서 고를 키퍼 봇 종류. Train*은 학습용, Eval*은 평가용.</summary>
    public enum GoalieBotKind { TrainStandStill, TrainRandomDive, TrainFollowBall, TrainMix, EvalPredictive }

    /// <summary>에이전트 인스펙터에서 고를 슈터 봇 종류.</summary>
    public enum ShooterBotKind { TrainCenter, TrainFixedCorner, TrainRandomCorner, TrainMix, EvalGap }

    /// <summary>
    /// 종류(enum) → 봇 객체. 에이전트는 이 함수 하나만 부르면 된다.
    /// 학습용과 평가용을 둘 다 아는 곳은 여기뿐이다 (Evaluation 코드는 여전히 Training을 모른다).
    /// </summary>
    public static class BotFactory
    {
        /// <param name="progress">TrainMix에서 쓸 학습 진행률(0~1) 함수. 없으면 항상 0.</param>
        public static IGoalieBot CreateGoalie(GoalieBotKind kind, int seed, Func<float> progress = null)
        {
            switch (kind)
            {
                case GoalieBotKind.TrainStandStill: return new StandStillGoalie();
                case GoalieBotKind.TrainRandomDive: return new RandomDiveGoalie(seed);
                case GoalieBotKind.TrainFollowBall: return new FollowBallGoalie();
                case GoalieBotKind.TrainMix:
                    var picker = TrainingBotPicker.ForGoalies(seed)
                        .Add(new StandStillGoalie(), Difficulty.Easy)
                        .Add(new RandomDiveGoalie(seed + 1), Difficulty.Easy)
                        .Add(new FollowBallGoalie(), Difficulty.Normal);
                    return new PickingGoalie(picker, progress);
                case GoalieBotKind.EvalPredictive:   // 다이브 거리 0.7 m (시뮬레이션 추천, Unity 1,000판 균형의 시작값)
                    return new PredictiveGoalie(diveDistance: PredictiveGoalie.DefaultDiveDistance);
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "모르는 키퍼 봇 종류");
            }
        }

        /// <param name="corner">TrainFixedCorner에서 노릴 구석</param>
        public static IShooterBot CreateShooter(ShooterBotKind kind, int seed, Func<float> progress = null,
                                                Corner corner = Corner.BottomRight)
        {
            switch (kind)
            {
                case ShooterBotKind.TrainCenter: return new CenterShooter();
                case ShooterBotKind.TrainFixedCorner: return new FixedCornerShooter(corner);
                case ShooterBotKind.TrainRandomCorner: return new RandomCornerShooter(seed);
                case ShooterBotKind.TrainMix:
                    var picker = TrainingBotPicker.ForShooters(seed)
                        .Add(new CenterShooter(), Difficulty.Easy)
                        .Add(new FixedCornerShooter(corner), Difficulty.Easy)
                        .Add(new RandomCornerShooter(seed + 1), Difficulty.Normal);
                    return new PickingShooter(picker, progress);
                case ShooterBotKind.EvalGap: return new GapShooter(seed);
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "모르는 슈터 봇 종류");
            }
        }
    }
}
