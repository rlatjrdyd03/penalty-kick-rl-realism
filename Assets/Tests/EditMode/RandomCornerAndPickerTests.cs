using System;
using System.Collections.Generic;
using NUnit.Framework;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Training;

public class RandomCornerAndPickerTests
{
    // 판 초기화가 몇 번 불렸는지 세는 시험용 키퍼
    sealed class CountingGoalie : IGoalieBot
    {
        public int Resets;
        public string Name { get; }
        public CountingGoalie(string name) { Name = name; }
        public void ResetEpisode() { Resets++; }
        public void Decide(in GoalieView view, float[] actions) { }
    }

    // 쉬움 2개 + 보통 1개 키퍼 선택기
    static TrainingBotPicker<IGoalieBot> GoaliePicker(int seed, out IGoalieBot normalBot)
    {
        normalBot = new FollowBallGoalie();
        return TrainingBotPicker.ForGoalies(seed)
            .Add(new StandStillGoalie(), Difficulty.Easy)
            .Add(new RandomDiveGoalie(seed: 11), Difficulty.Easy)
            .Add(normalBot, Difficulty.Normal);
    }

    [Test]
    public void RandomCorner_SameSeed_SameCorners()
    {
        var a = new RandomCornerShooter(seed: 4);
        var b = new RandomCornerShooter(seed: 4);
        for (int ep = 0; ep < 50; ep++)
        {
            a.ResetEpisode(); b.ResetEpisode();
            Assert.That((int)a.CurrentCorner, Is.EqualTo((int)b.CurrentCorner), $"{ep}번째 판 구석이 다름");
        }
    }

    [Test]
    public void RandomCorner_UsesAllFourCorners()
    {
        var bot = new RandomCornerShooter(seed: 8);
        var counts = new int[4];
        for (int ep = 0; ep < 1000; ep++)
        {
            bot.ResetEpisode();
            counts[(int)bot.CurrentCorner]++;
        }
        foreach (var c in counts) Assert.That((float)c, Is.GreaterThan(150f), "어떤 구석이 너무 적게 나옴");
    }

    [Test]
    public void RandomCorner_AimsLikeFixedCorner()
    {
        // 같은 구석이면 코너 고정 슈터와 똑같은 행동값이 나와야 함 (같은 계산을 재사용하는지)
        var random = new RandomCornerShooter(seed: 2);
        var view = new ShooterView
        {
            SelfPos = new Vec3(BotSpec.PenaltySpotX - BotSpec.ShootDirX * 3f, 0f, 0f),   // 공 뒤 3 m
            BallPos = new Vec3(BotSpec.PenaltySpotX, 0.11f, 0f),
        };
        var a = new float[ShooterAct.Size];
        var b = new float[ShooterAct.Size];
        for (int ep = 0; ep < 20; ep++)
        {
            random.ResetEpisode();
            random.Decide(view, a);
            new FixedCornerShooter(random.CurrentCorner).Decide(view, b);
            for (int i = 0; i < ShooterAct.Size; i++) Assert.That(a[i], Is.EqualTo(b[i]));
        }
    }

    // 진행률 progress에서 1,000번 뽑았을 때 '보통' 봇이 나온 비율
    static float NormalShareOf1000(float progress)
    {
        IGoalieBot normalBot;
        var picker = GoaliePicker(21, out normalBot);
        int n = 0;
        for (int i = 0; i < 1000; i++) if (ReferenceEquals(picker.Pick(progress), normalBot)) n++;
        return n / 1000f;
    }

    [Test]
    public void Picker_NormalShare_FollowsProgress()
    {
        Assert.That(NormalShareOf1000(0f), Is.EqualTo(0.2f).Within(0.05f), "진행률 0: 보통 약 20%");
        Assert.That(NormalShareOf1000(1f), Is.EqualTo(0.6f).Within(0.05f), "진행률 1: 보통 약 60%");
    }

    [Test]
    public void Picker_SameSeed_SameOrder_AndEveryBotPicked()
    {
        var p1 = GoaliePicker(seed: 33, out _);
        var p2 = GoaliePicker(seed: 33, out _);
        var seen = new HashSet<string>();
        for (int i = 0; i < 200; i++)
        {
            string n1 = p1.Pick(0.5f).Name, n2 = p2.Pick(0.5f).Name;
            Assert.That(n1 == n2, Is.True, $"{i}번째 선택이 다름");
            seen.Add(n1);
        }
        Assert.That(seen.Count, Is.EqualTo(3), "등록한 봇 3개가 모두 한 번 이상 뽑혀야 함");
    }

    [Test]
    public void Picker_Empty_Throws()
    {
        var picker = TrainingBotPicker.ForShooters(seed: 1);
        Assert.Throws<InvalidOperationException>(() => picker.Pick(0.5f));
    }

    [Test]
    public void Picker_CallsResetEpisode_OnPickedBot()
    {
        var bot = new CountingGoalie("only");
        var picker = TrainingBotPicker.ForGoalies(seed: 1).Add(bot, Difficulty.Easy);
        for (int i = 0; i < 5; i++) picker.Pick(0f);
        Assert.That(bot.Resets, Is.EqualTo(5), "뽑을 때마다 판 초기화");
    }

    [Test]
    public void Picker_FallsBack_WhenOneDifficultyEmpty()
    {
        var onlyEasy = new CountingGoalie("easy");
        var picker = TrainingBotPicker.ForGoalies(seed: 1).Add(onlyEasy, Difficulty.Easy);
        for (int i = 0; i < 50; i++)
            Assert.That(ReferenceEquals(picker.Pick(1f), onlyEasy), Is.True, "보통이 없으면 쉬움에서 뽑음");
    }

    [Test]
    public void InvalidSettings_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RandomCornerShooter(seed: 1, margin: 2f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RandomCornerShooter(seed: 1, powerFraction: -0.1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrainingBotPicker.ForGoalies(seed: 1, normalEnd: 1.5f));
        Assert.Throws<ArgumentNullException>(() => TrainingBotPicker.ForGoalies(seed: 1).Add(null, Difficulty.Easy));
    }
}
