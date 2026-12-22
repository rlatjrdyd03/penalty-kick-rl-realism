using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PenaltyKickRL.Evaluation;

namespace PenaltyKickRL.EditorTools
{
    public static class EvaluationStartTools
    {
        public const string DataPath = "Assets/PenaltyArena/Evaluation/Data/evaluation-starts-1000.json";

        [MenuItem("Penalty/A5/Generate 1000 Evaluation Starts")]
        public static void Generate()
        {
            if (File.Exists(DataPath) && !Application.isBatchMode &&
                !EditorUtility.DisplayDialog("Replace evaluation positions?",
                    "This replaces the fixed evaluation set. Keep the same set for every checkpoint.", "Replace", "Cancel")) return;
            var set = EvaluationStartPositions.Generate();
            EvaluationStartPositions.Validate(set);
            Directory.CreateDirectory(Path.GetDirectoryName(DataPath));
            File.WriteAllText(DataPath, JsonUtility.ToJson(set, true) + "\n", new UTF8Encoding(false));
            AssetDatabase.Refresh();
            Validate();
            Debug.Log("A5_GENERATED: " + DataPath);
        }

        [MenuItem("Penalty/A5/Validate Evaluation Starts")]
        public static void Validate()
        {
            var text = File.ReadAllText(DataPath);
            var set = JsonUtility.FromJson<EvaluationStartSet>(text);
            EvaluationStartPositions.Validate(set);
            Require(set.starts.Length == 1000, "Exactly 1000 start pairs");
            Require(set.seed == EvaluationStartPositions.DefaultSeed, "Default evaluation seed");
            var randomBefore = UnityEngine.Random.state;
            string generated = JsonUtility.ToJson(EvaluationStartPositions.Generate(), true) + "\n";
            Require(randomBefore.Equals(UnityEngine.Random.state), "Unity global random state unchanged");
            // Git on Windows can check out text as CRLF; this must not change evaluation validity.
            Require(text.Replace("\r\n", "\n") == generated, "Saved file matches regenerated fixed seed");
            Require(JsonUtility.ToJson(EvaluationStartPositions.Generate(), true) + "\n" == generated, "Repeated generation is identical");
            Require(JsonUtility.ToJson(EvaluationStartPositions.Generate(set.seed + 1), true) + "\n" != generated, "Another seed produces another set");
            var roundTrip = JsonUtility.FromJson<EvaluationStartSet>(JsonUtility.ToJson(set));
            EvaluationStartPositions.Validate(roundTrip);
            Require(JsonUtility.ToJson(roundTrip) == JsonUtility.ToJson(set), "JSON round trip preserves positions");
            Directory.CreateDirectory("LocalVerification");
            File.WriteAllText("LocalVerification/A5-validation.txt",
                "PASS\nUnity: " + Application.unityVersion + "\nCount: 1000\nSeed: " + set.seed +
                "\nRange and orientation checks: PASS\nRepeat generation: identical\nDifferent seed: different positions\nUnity global random state: unchanged\nJSON round trip: PASS\n");
            Debug.Log("A5_VALIDATION_PASS");
        }
        static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("A5 validation failed: " + message); }
    }
}
