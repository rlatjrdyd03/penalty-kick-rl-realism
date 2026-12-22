using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using PenaltyKick.Bots.Evaluation;

namespace PenaltyKick.Tools.EvalBalance
{
    /// <summary>
    /// 평가용 봇 난이도 미리 맞추기: EvalGap vs EvalPredictive를 A5 시작 위치 1,000개로 붙인다.
    /// 사용: dotnet run -- [A5 json 경로] [결과 폴더]
    ///   1) baseline: 기본 조정값 × 미정 값(J3 속도, 키퍼 손 닿는 거리) 여러 조합
    ///   2) sweep: 조정값(다이브 거리·포스트 여유·높이·세기) × 미정 값 전체 격자
    ///   3) episodes-baseline.csv: 기준 조합 1,000판을 A7 CSV 형식으로 (B2·B3 분석 연습용)
    /// </summary>
    public static class Program
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static int Main(string[] args)
        {
            string startsPath = args.Length > 0 ? args[0] : "../../Assets/PenaltyArena/Evaluation/Data/evaluation-starts-1000.json";
            string outDir = args.Length > 1 ? args[1] : "results";
            Directory.CreateDirectory(outDir);
            var starts = LoadStarts(startsPath);
            Console.WriteLine($"시작 위치 {starts.Count}개 ({startsPath})");

            // 미정 값 격자 (J3에서 정할 값 + 단순화한 키퍼 몸)
            float[] runSpeeds = { 3f, 4f, 5f, 6f };
            float[] latSpeeds = { 1.5f, 2.5f, 3.5f };
            float[] reaches = { 0.8f, 1.0f, 1.2f };
            // 조정값 격자 (RuleBots.md 5·6번)
            float[] diveDists = { 0.3f, 0.5f, 0.7f, 1.0f };
            float[] margins = { 0.4f, 0.5f };
            float[] heights = { 0.4f, 0.5f };
            float[] powers = { 0.85f, 0.875f };

            using (var w = new StreamWriter(Path.Combine(outDir, "sweep.csv"), false, new UTF8Encoding(false)))
            {
                w.WriteLine("run_speed,lateral_speed,reach,dive_distance,margin,aim_height,power,episodes,goal,save,miss,timeout," +
                            "goal_rate,save_rate,dive_side_correct_rate,fallback_rate,mean_dive_start_rel,dived_before_kick_rate");
                int n = 0;
                foreach (var rs in runSpeeds) foreach (var ls in latSpeeds) foreach (var rc in reaches)
                foreach (var dd in diveDists) foreach (var mg in margins) foreach (var ah in heights) foreach (var pw in powers)
                {
                    var c = new SimConfig
                    {
                        ShooterRunSpeed = rs, GoalieLateralSpeed = ls, GoalieReach = rc,
                        DiveDistance = dd, Margin = mg, AimHeight = ah, Power = pw,
                    };
                    var logs = RunAll(c, starts, seed: 1);
                    w.WriteLine(Row(c, logs));
                    n++;
                }
                Console.WriteLine($"sweep.csv: {n}개 조합 × {starts.Count}판");
            }

            // 기준 조합: 기본 조정값, J3 값은 중간(5 m/s, 2.5 m/s), 손 닿는 거리 1.0 m. 시드 5개로 흔들림 확인
            var baseCfg = new SimConfig();
            using (var w = new StreamWriter(Path.Combine(outDir, "baseline-seeds.csv"), false, new UTF8Encoding(false)))
            {
                w.WriteLine("seed,goal,save,miss,timeout,goal_rate,left_dive_rate");
                for (int seed = 1; seed <= 5; seed++)
                {
                    var logs = RunAll(baseCfg, starts, seed);
                    int g = logs.Count(l => l.Result == Outcome.Goal), s = logs.Count(l => l.Result == Outcome.Save);
                    int m = logs.Count(l => l.Result == Outcome.Miss), k = logs.Count(l => l.Result == Outcome.Timeout);
                    double left = LeftDiveRate(logs);
                    w.WriteLine(string.Join(",", seed, g, s, m, k, F((double)g / logs.Count), F(left)));
                    Console.WriteLine($"기준 조합 seed {seed}: 득점 {g} / 선방 {s} / 밖 {m} / 시간 초과 {k} / 왼쪽 다이브 {left:P0}");
                }
            }

            // 몸 방향 정의 비교 (J3 결정용): 킥 확정 순간 몸을 슛 목표 쪽으로 돌리면?
            using (var w = new StreamWriter(Path.Combine(outDir, "facing-variant.csv"), false, new UTF8Encoding(false)))
            {
                w.WriteLine("facing_turns_to_aim,run_speed,dive_distance,goal_rate,dive_side_correct_rate");
                foreach (var turn in new[] { false, true }) foreach (var rs in runSpeeds) foreach (var dd in diveDists)
                {
                    var c = new SimConfig { FacingTurnsToAimAtLock = turn, ShooterRunSpeed = rs, DiveDistance = dd };
                    var cols = Row(c, RunAll(c, starts, seed: 1)).Split(',');
                    w.WriteLine(string.Join(",", turn ? 1 : 0, F(rs), F(dd), cols[12], cols[14]));
                }
            }

            // 접근 쪽 비교 (팀 결정 확인용): 늘 +Z 쪽에서 들어올 때 vs 판마다 무작위
            using (var w = new StreamWriter(Path.Combine(outDir, "approach-variant.csv"), false, new UTF8Encoding(false)))
            {
                w.WriteLine("random_approach,run_speed,dive_distance,goal_rate,dive_side_correct_rate,left_dive_rate");
                foreach (var rnd in new[] { false, true }) foreach (var rs in runSpeeds) foreach (var dd in diveDists)
                {
                    var c = new SimConfig { RandomApproachSide = rnd, ShooterRunSpeed = rs, DiveDistance = dd };
                    var logs = RunAll(c, starts, seed: 1);
                    var cols = Row(c, logs).Split(',');
                    w.WriteLine(string.Join(",", rnd ? 1 : 0, F(rs), F(dd), cols[12], cols[14], F(LeftDiveRate(logs))));
                }
            }

            // A7 형식 에피소드 CSV (기준 조합, seed 1). 시간 초과는 팀 규칙대로 Miss, 슛 목표는 빈칸
            using (var w = new StreamWriter(Path.Combine(outDir, "episodes-baseline.csv"), false, new UTF8Encoding(true)))
            {
                w.WriteLine("checkpoint,role,opponent,episode,shot_y,shot_z,dive_y,dive_z,dive_start_time,result");
                foreach (var l in RunAll(baseCfg, starts, seed: 1))
                    w.WriteLine(string.Join(",", "SIM-eval_shooter_gap", "Shooter", "eval_goalie_predictive", l.Episode,
                        l.Result == Outcome.Timeout ? "" : F(l.ShotY), l.Result == Outcome.Timeout ? "" : F(l.ShotZ),
                        l.Dived ? F(l.DiveY) : "", l.Dived ? F(l.DiveZ) : "",
                        l.Dived && !float.IsNaN(l.DiveStartRel) && l.Result != Outcome.Timeout ? F(l.DiveStartRel) : "",
                        l.Result == Outcome.Timeout ? "Miss" : l.Result.ToString()));
            }
            Console.WriteLine($"결과: {Path.GetFullPath(outDir)}");
            return 0;
        }

        public static List<EpisodeLog> RunAll(SimConfig c, List<StartPos> starts, int seed)
        {
            var shooter = new GapShooter(seed, c.ApproachAngle, c.Margin, c.AimHeight, c.Power,
                                         randomApproachSide: c.RandomApproachSide);
            var goalie = new PredictiveGoalie(c.DiveDistance, heightJitter: c.DiveHeightJitter);
            return starts.Select(s => SimpleMatch.Play(c, s, shooter, goalie)).ToList();
        }

        static string Row(SimConfig c, List<EpisodeLog> logs)
        {
            int n = logs.Count;
            int g = logs.Count(l => l.Result == Outcome.Goal), s = logs.Count(l => l.Result == Outcome.Save);
            int m = logs.Count(l => l.Result == Outcome.Miss), k = logs.Count(l => l.Result == Outcome.Timeout);
            var kickedDived = logs.Where(l => l.Result != Outcome.Timeout && l.Dived).ToList();
            double sideOk = kickedDived.Count == 0 ? double.NaN : kickedDived.Count(l => l.DiveSide == l.ShotSide) / (double)kickedDived.Count;
            double fallback = logs.Count(l => l.ShooterUsedFallback) / (double)n;
            double meanDive = kickedDived.Count == 0 ? double.NaN : kickedDived.Average(l => (double)l.DiveStartRel);
            double before = kickedDived.Count == 0 ? double.NaN : kickedDived.Count(l => l.DiveStartRel < 0) / (double)kickedDived.Count;
            return string.Join(",", F(c.ShooterRunSpeed), F(c.GoalieLateralSpeed), F(c.GoalieReach), F(c.DiveDistance),
                F(c.Margin), F(c.AimHeight), F(c.Power), n, g, s, m, k, F((double)g / n), F((double)s / n),
                F(sideOk), F(fallback), F(meanDive), F(before));
        }

        /// <summary>킥한 판 중 키퍼가 −Z(왼쪽)으로 다이브한 비율.</summary>
        static double LeftDiveRate(List<EpisodeLog> logs)
        {
            var d = logs.Where(l => l.Result != Outcome.Timeout && l.Dived).ToList();
            return d.Count == 0 ? double.NaN : d.Count(l => l.DiveSide < 0) / (double)d.Count;
        }

        static string F(double v) => double.IsNaN(v) ? "" : v.ToString("0.####", Inv);

        static List<StartPos> LoadStarts(string path)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var list = new List<StartPos>();
            foreach (var e in doc.RootElement.GetProperty("starts").EnumerateArray())
            {
                var sh = e.GetProperty("shooterFootPosition");
                var gk = e.GetProperty("goalieFootPosition");
                list.Add(new StartPos
                {
                    Episode = e.GetProperty("episode").GetInt32(),
                    ShooterX = (float)sh.GetProperty("x").GetDouble(), ShooterZ = (float)sh.GetProperty("z").GetDouble(),
                    GoalieX = (float)gk.GetProperty("x").GetDouble(), GoalieZ = (float)gk.GetProperty("z").GetDouble(),
                });
            }
            return list;
        }
    }
}
