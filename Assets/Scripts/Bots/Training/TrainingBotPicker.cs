using System;
using System.Collections.Generic;

namespace PenaltyKick.Bots.Training
{
    public enum Difficulty { Easy, Normal }

    /// <summary>
    /// 학습용 봇 선택기: 판마다 봇을 하나 골라 준다.
    /// 학습 진행률(progress 0~1)이 오를수록 '보통' 봇이 뽑힐 비율이 시작값 → 끝값으로 선형으로 늘어난다.
    /// 슈터·키퍼 모두 쓰려고 제네릭으로 만들고, 판 초기화는 생성할 때 받은 함수로 부른다.
    /// </summary>
    public sealed class TrainingBotPicker<T> where T : class
    {
        readonly Random rng;
        readonly Action<T> resetEpisode;                // 뽑은 봇의 ResetEpisode()를 부르는 방법
        readonly float normalStart, normalEnd;          // '보통' 비율: 진행률 0일 때, 1일 때
        readonly List<T> easy = new List<T>();
        readonly List<T> normal = new List<T>();

        public TrainingBotPicker(int seed, Action<T> resetEpisode, float normalStart = 0.2f, float normalEnd = 0.6f)
        {
            if (resetEpisode == null) throw new ArgumentNullException(nameof(resetEpisode));
            if (normalStart < 0f || normalStart > 1f) throw new ArgumentOutOfRangeException(nameof(normalStart), "0~1이어야 합니다.");
            if (normalEnd < 0f || normalEnd > 1f) throw new ArgumentOutOfRangeException(nameof(normalEnd), "0~1이어야 합니다.");
            rng = new Random(seed);
            this.resetEpisode = resetEpisode;
            this.normalStart = normalStart;
            this.normalEnd = normalEnd;
        }

        public int Count => easy.Count + normal.Count;

        /// <summary>봇 등록. 이어서 .Add(...).Add(...)처럼 쓸 수 있게 자기 자신을 돌려준다.</summary>
        public TrainingBotPicker<T> Add(T bot, Difficulty difficulty)
        {
            if (bot == null) throw new ArgumentNullException(nameof(bot));
            (difficulty == Difficulty.Normal ? normal : easy).Add(bot);
            return this;
        }

        /// <summary>진행률에 맞는 '보통' 비율 (진행률은 0~1로 잘라서 계산).</summary>
        public float NormalShare(float progress)
        {
            float p = Math.Max(0f, Math.Min(1f, progress));
            return normalStart + (normalEnd - normalStart) * p;
        }

        /// <summary>난이도를 먼저 뽑고 → 그 난이도 안에서 봇을 고르게 뽑고 → 판 초기화 후 돌려준다.</summary>
        public T Pick(float progress)
        {
            if (Count == 0) throw new InvalidOperationException("등록된 봇이 없습니다. Add()로 먼저 등록하세요.");

            bool wantNormal = rng.NextDouble() < NormalShare(progress);
            List<T> pool = wantNormal ? normal : easy;
            if (pool.Count == 0) pool = wantNormal ? easy : normal;   // 한쪽 난이도가 비어 있으면 다른 쪽에서

            T bot = pool[rng.Next(pool.Count)];
            resetEpisode(bot);
            return bot;
        }
    }

    /// <summary>슈터용·키퍼용 선택기를 짧게 만드는 도우미.</summary>
    public static class TrainingBotPicker
    {
        public static TrainingBotPicker<IShooterBot> ForShooters(int seed, float normalStart = 0.2f, float normalEnd = 0.6f) =>
            new TrainingBotPicker<IShooterBot>(seed, b => b.ResetEpisode(), normalStart, normalEnd);

        public static TrainingBotPicker<IGoalieBot> ForGoalies(int seed, float normalStart = 0.2f, float normalEnd = 0.6f) =>
            new TrainingBotPicker<IGoalieBot>(seed, b => b.ResetEpisode(), normalStart, normalEnd);
    }
}
