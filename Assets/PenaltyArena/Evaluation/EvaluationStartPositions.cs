using System;
using UnityEngine;

namespace PenaltyKickRL.Evaluation
{
    [Serializable]
    public sealed class EvaluationStart
    {
        public int episode;
        public Vector3 shooterFootPosition;
        public float shooterYawDegrees;
        public Vector3 goalieFootPosition;
        public float goalieYawDegrees;
    }

    [Serializable]
    public sealed class EvaluationStartSet
    {
        public int formatVersion = 1;
        public int seed;
        public string purpose = "Evaluation only; never use this list for training.";
        public string coordinates = "Arena-local metres; Y=up, X=toward goal, Z=lateral. Player positions are foot points.";
        public Vector3 ballCenter = new Vector3(-11f, .11f, 0f);
        public EvaluationStart[] starts;
    }

    public static class EvaluationStartPositions
    {
        public const int DefaultSeed = 20261118;
        public const int DefaultCount = 1000;

        public static EvaluationStartSet Generate(int seed = DefaultSeed, int count = DefaultCount)
        {
            if (seed <= 0) throw new ArgumentOutOfRangeException(nameof(seed), "Seed must be positive.");
            if (count <= 0 || count > 100000) throw new ArgumentOutOfRangeException(nameof(count));
            var random = new FixedRandom((uint)seed);
            var set = new EvaluationStartSet { seed = seed, starts = new EvaluationStart[count] };
            var ballGround = new Vector3(set.ballCenter.x, 0, set.ballCenter.z);
            for (int i = 0; i < count; i++)
            {
                float distance = random.Range(2f, 4f);
                float angle = random.Range(-15f, 15f) * Mathf.Deg2Rad;
                var shooter = ballGround + new Vector3(-distance * Mathf.Cos(angle), 0, distance * Mathf.Sin(angle));
                var direction = ballGround - shooter;
                set.starts[i] = new EvaluationStart
                {
                    episode = i + 1,
                    shooterFootPosition = shooter,
                    shooterYawDegrees = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg,
                    goalieFootPosition = new Vector3(-.2f, 0, random.Range(-.5f, .5f)),
                    goalieYawDegrees = 270f
                };
            }
            return set;
        }

        // No UnityEngine.Random calls: evaluation generation cannot disturb training randomness.
        struct FixedRandom
        {
            uint state;
            public FixedRandom(uint seed) { state = seed; }
            public float Range(float min, float max)
            {
                // xorshift32: use an explicit algorithm so the random sequence is versioned with the code.
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                double unit = state / 4294967296.0;
                return (float)(min + (max - min) * unit);
            }
        }

        public static void Validate(EvaluationStartSet set)
        {
            if (set == null || set.formatVersion != 1 || set.seed <= 0 || set.starts == null || set.starts.Length == 0)
                throw new ArgumentException("Invalid evaluation start set.");
            if (!Finite(set.ballCenter) || Vector3.Distance(set.ballCenter, new Vector3(-11,.11f,0)) > .0001f)
                throw new ArgumentException("Ball centre must be (-11, 0.11, 0).");
            for (int i = 0; i < set.starts.Length; i++)
            {
                var row = set.starts[i];
                if (row == null || row.episode != i + 1 || !Finite(row.shooterFootPosition) ||
                    !Finite(row.goalieFootPosition) || !Finite(row.shooterYawDegrees) || !Finite(row.goalieYawDegrees))
                    throw new ArgumentException("Invalid row at index " + i);
                var offset = row.shooterFootPosition - new Vector3(set.ballCenter.x, 0, set.ballCenter.z);
                float angle = Mathf.Atan2(offset.z, -offset.x) * Mathf.Rad2Deg;
                if (offset.x >= 0 || Mathf.Abs(offset.y) > .0001f || offset.magnitude < 1.9999f ||
                    offset.magnitude > 4.0001f || Mathf.Abs(angle) > 15.0001f)
                    throw new ArgumentException("Shooter out of range in episode " + row.episode);
                if (Mathf.Abs(row.goalieFootPosition.x + .2f) > .0001f || Mathf.Abs(row.goalieFootPosition.y) > .0001f ||
                    Mathf.Abs(row.goalieFootPosition.z) > .5001f)
                    throw new ArgumentException("Goalie out of range in episode " + row.episode);
                var direction = new Vector3(-offset.x, 0, -offset.z);
                float expectedYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(row.shooterYawDegrees, expectedYaw)) > .001f ||
                    Mathf.Abs(Mathf.DeltaAngle(row.goalieYawDegrees, 270)) > .001f)
                    throw new ArgumentException("Invalid starting orientation in episode " + row.episode);
            }
        }
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
    }
}
