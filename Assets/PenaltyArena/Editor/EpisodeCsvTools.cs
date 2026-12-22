using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PenaltyKickRL.Evaluation;

namespace PenaltyKickRL.EditorTools
{
    public static class EpisodeCsvTools
    {
        [MenuItem("Penalty/A7/Create and Validate Sample CSV")]
        public static void CreateAndValidateSample()
        {
            string folder = Path.Combine("LocalVerification", "A7", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "episodes-SAMPLE.csv");
            var oldCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                using (var csv = new EpisodeCsvWriter(path))
                {
                    csv.Write(new EpisodeRecord {
                        Checkpoint = "SAMPLE-only", Role = EpisodeRole.Shooter, Opponent = "가운데 키퍼",
                        Episode = 1, ShotY = 1.25f, ShotZ = -2.5f, Result = EpisodeOutcome.Goal
                    });
                    csv.Write(new EpisodeRecord {
                        Checkpoint = "SAMPLE-only", Role = EpisodeRole.Goalie, Opponent = "슈터, \"구석\"\n테스트",
                        Episode = 2, ShotY = 1.5f, ShotZ = 2.8f, DiveY = 1.4f, DiveZ = 2.7f,
                        DiveStartTime = -.12f, Result = EpisodeOutcome.Save
                    });
                    ExpectRejected(() => csv.Write(new EpisodeRecord {
                        Checkpoint = "SAMPLE-only", Opponent = "invalid", Episode = 3, ShotY = float.NaN, ShotZ = 0
                    }));
                    ExpectRejected(() => csv.Write(new EpisodeRecord {
                        Checkpoint = "SAMPLE-only", Opponent = "invalid", Episode = 3, DiveY = 1
                    }));
                }
                // Reopen the same file: append a third episode without duplicating the header.
                using (var csv = new EpisodeCsvWriter(path))
                    csv.Write(new EpisodeRecord {
                        Checkpoint = "SAMPLE-only", Role = EpisodeRole.Shooter, Opponent = "킥 시간 초과 예시",
                        Episode = 3, Result = EpisodeOutcome.Miss
                    });
            }
            finally { CultureInfo.CurrentCulture = oldCulture; }

            string content = File.ReadAllText(path);
            Require(content.Split(new[] { EpisodeCsvWriter.Header }, StringSplitOptions.None).Length == 2, "Header occurs once");
            Require(content.Contains(",1.25,-2.5,"), "Decimals use dots under de-DE culture");
            Require(content.Contains("\"슈터, \"\"구석\"\"\n테스트\""), "CSV quotes and embedded newline escaped");
            Require(content.Contains(",3,,,,,,Miss"), "No-kick episode has empty measurements");
            var bytes = File.ReadAllBytes(path);
            Require(bytes.Length > 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf, "UTF-8 BOM");

            string wrong = Path.Combine(folder, "wrong-header-SAMPLE.csv");
            File.WriteAllText(wrong, "wrong,columns\r\n", new UTF8Encoding(true));
            ExpectRejected(() => { using (var csv = new EpisodeCsvWriter(wrong)) {} });
            Require(File.ReadAllText(wrong) == "wrong,columns\r\n", "Mismatched file is preserved");
            string partial = Path.Combine(folder, "incomplete-SAMPLE.csv");
            string partialContent = EpisodeCsvWriter.Header + "\r\nunfinished";
            File.WriteAllText(partial, partialContent, new UTF8Encoding(true));
            ExpectRejected(() => { using (var csv = new EpisodeCsvWriter(partial)) {} });
            Require(File.ReadAllText(partial) == partialContent, "Incomplete file is preserved");
            File.WriteAllText("LocalVerification/A7-validation.txt",
                "PASS\nUnity: " + Application.unityVersion + "\nSample: " + Path.GetFullPath(path) +
                "\nHeader once; append after reopen; UTF-8 Korean; quotes/comma/newline; invariant decimal; null measurements; negative anticipatory dive time; invalid measurements rejected; wrong header and incomplete file preserved.\n");
            Debug.Log("A7_VALIDATION_PASS: " + Path.GetFullPath(path));
        }

        static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("A7 validation failed: " + message); }
        static void ExpectRejected(Action action)
        {
            try { action(); }
            catch (ArgumentException) { return; }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("A7 validation failed: invalid input was accepted.");
        }
    }
}
