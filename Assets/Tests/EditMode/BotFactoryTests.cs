using System;
using System.Collections.Generic;
using NUnit.Framework;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Evaluation;
using PenaltyKick.Bots.Setup;
using PenaltyKick.Bots.Training;

public class BotFactoryTests
{
    [Test]
    public void EveryKind_CreatesExpectedBot()
    {
        var goalieNames = new Dictionary<GoalieBotKind, string>
        {
            { GoalieBotKind.TrainStandStill, "train_goalie_standstill" },
            { GoalieBotKind.TrainRandomDive, "train_goalie_random_dive" },
            { GoalieBotKind.TrainFollowBall, "train_goalie_follow_ball" },
            { GoalieBotKind.TrainMix, "train_goalie_mix" },
            { GoalieBotKind.EvalPredictive, "eval_goalie_predictive" },
        };
        foreach (GoalieBotKind k in Enum.GetValues(typeof(GoalieBotKind)))
            Assert.That(BotFactory.CreateGoalie(k, seed: 1).Name == goalieNames[k], Is.True, k.ToString());

        var shooterNames = new Dictionary<ShooterBotKind, string>
        {
            { ShooterBotKind.TrainCenter, "train_shooter_center" },
            { ShooterBotKind.TrainFixedCorner, "train_shooter_fixed_corner" },
            { ShooterBotKind.TrainRandomCorner, "train_shooter_random_corner" },
            { ShooterBotKind.TrainMix, "train_shooter_mix" },
            { ShooterBotKind.EvalGap, "eval_shooter_gap" },
        };
        foreach (ShooterBotKind k in Enum.GetValues(typeof(ShooterBotKind)))
            Assert.That(BotFactory.CreateShooter(k, seed: 1).Name == shooterNames[k], Is.True, k.ToString());
    }

    [Test]
    public void EvalPredictive_UsesDiveDistance07()
    {
        var g = BotFactory.CreateGoalie(GoalieBotKind.EvalPredictive, seed: 1) as PredictiveGoalie;
        Assert.That(g != null, Is.True, "PredictiveGoalie여야 함");
        Assert.That(g.DiveDistance, Is.EqualTo(0.7f).Within(1e-6f));
    }

    [Test]
    public void Mix_PicksTrainingBotsOnly_AndChangesAcrossEpisodes()
    {
        var mix = (PickingGoalie)BotFactory.CreateGoalie(GoalieBotKind.TrainMix, seed: 3, progress: () => 0.5f);
        var seen = new HashSet<string>();
        var a = new float[GoalieAct.Size];
        for (int ep = 0; ep < 200; ep++)
        {
            mix.ResetEpisode();
            mix.Decide(new GoalieView(), a);
            string n = mix.Current.Name;
            Assert.That(n.StartsWith("train_"), Is.True, "섞기에는 학습용 봇만 들어가야 함");
            seen.Add(n);
        }
        Assert.That(seen.Count, Is.EqualTo(3), "키퍼 학습용 봇 3종이 모두 나와야 함");

        var shooterMix = (PickingShooter)BotFactory.CreateShooter(ShooterBotKind.TrainMix, seed: 3);
        var seenS = new HashSet<string>();
        for (int ep = 0; ep < 200; ep++) { shooterMix.ResetEpisode(); seenS.Add(shooterMix.Current.Name); }
        Assert.That(seenS.Count, Is.EqualTo(3), "슈터 학습용 봇 3종이 모두 나와야 함");
    }

    [Test]
    public void SameSeed_SameMixOrder()
    {
        var m1 = (PickingShooter)BotFactory.CreateShooter(ShooterBotKind.TrainMix, seed: 9);
        var m2 = (PickingShooter)BotFactory.CreateShooter(ShooterBotKind.TrainMix, seed: 9);
        for (int ep = 0; ep < 100; ep++)
        {
            m1.ResetEpisode(); m2.ResetEpisode();
            Assert.That(m1.Current.Name == m2.Current.Name, Is.True, $"{ep}번째 판이 다름");
        }
    }
}
