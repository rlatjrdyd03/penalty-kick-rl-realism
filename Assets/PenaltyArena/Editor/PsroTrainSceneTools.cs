using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;

namespace PenaltyKickRL.EditorTools
{
    public static class PsroTrainSceneTools
    {
        public const string TrainScenePath = "Assets/PenaltyArena/Scenes/PsroTrain16.unity";
        public const string BuildExePath = "Builds/TeamPenaltyEnv.exe";
        public const string RealismScenePath = "Assets/PenaltyArena/Scenes/PsroTrain16Realism.unity";
        public const string RealismExePath = "Builds/TeamPenaltyRealismEnv.exe";
        public const string RealismShowcaseScenePath = "Assets/PenaltyArena/Scenes/PsroRealismShowcase.unity";
        public const string RealismShowcaseExePath = "Builds/TeamPenaltyRealismShowcase.exe";

        [MenuItem("Penalty/PSRO/1. Create 16-Arena Training Scene")]
        public static void Create16ArenaScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var scene = EditorSceneManager.OpenScene("Assets/Scenes/JudgeTest.unity", OpenSceneMode.Single);

            var shooter = Object.FindFirstObjectByType<ShooterAgent>();
            var keeper = Object.FindFirstObjectByType<GoalieAgent>();
            if (shooter == null || keeper == null)
                throw new System.InvalidOperationException("ShooterAgent or GoalieAgent not found in JudgeTest.unity");

            KeeperSceneContract.Apply(keeper);

            foreach (var agent in new Agent[] { shooter, keeper })
            {
                var b = agent.GetComponent<BehaviorParameters>();
                b.BehaviorName = agent == shooter ? "Shooter" : "Goalie";
                b.TeamId = agent == shooter ? 0 : 1;
                b.BehaviorType = BehaviorType.Default;
                b.Model = null;
                if (agent == shooter)
                    b.BrainParameters.ActionSpec = new ActionSpec(5, new[] { 2 });
                else
                    KeeperSceneContract.SetActions(agent, 4);

                var d = agent.GetComponent<DecisionRequester>();
                d.DecisionPeriod = 2;
                d.TakeActionsBetweenDecisions = false;
            }

            KeeperSceneContract.Validate(shooter, keeper);

            var roots = new List<GameObject>(scene.GetRootGameObjects());
            var arena0 = new GameObject("Arena_00");
            foreach (var go in roots)
            {
                if (go.name == "Main Camera" || go.name == "Directional Light")
                    continue;
                if (go.name == "Tester")
                {
                    Object.DestroyImmediate(go);
                    continue;
                }
                go.transform.SetParent(arena0.transform, true);
            }

            const int cols = 4;
            const int total = 16;
            const float spacing = 60f;
            for (int i = 1; i < total; i++)
            {
                int r = i / cols;
                int c = i % cols;
                var clone = Object.Instantiate(arena0, new Vector3(c * spacing, 0f, r * spacing), Quaternion.identity);
                clone.name = $"Arena_{i:00}";
            }

            EditorSceneManager.SaveScene(scene, TrainScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PsroTrainSceneTools] Saved 16-arena training scene at {TrainScenePath}");
        }

        [MenuItem("Penalty/PSRO/2. Build Headless Training Player")]
        public static void BuildHeadlessPlayer()
        {
            Create16ArenaScene();
            Directory.CreateDirectory(Path.GetDirectoryName(BuildExePath)!);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { TrainScenePath },
                locationPathName = BuildExePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new System.InvalidOperationException($"Build failed: {report.summary.result} (errors: {report.summary.totalErrors})");
            }
            Debug.Log($"[PsroTrainSceneTools] Build succeeded: {BuildExePath} ({report.summary.totalSize / (1024f * 1024f):F1} MB)");
        }

        [MenuItem("Penalty/PSRO/3. Create 16-Arena Realism Scene")]
        public static void Create16ArenaRealismScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var scene = EditorSceneManager.OpenScene("Assets/Scenes/JudgeTest.unity", OpenSceneMode.Single);

            var shooter = Object.FindFirstObjectByType<ShooterAgent>();
            var keeper = Object.FindFirstObjectByType<GoalieAgent>();
            if (shooter == null || keeper == null)
                throw new System.InvalidOperationException("ShooterAgent or GoalieAgent not found in JudgeTest.unity");

            KeeperSceneContract.Apply(keeper);
            if (shooter.env != null)
            {
                shooter.env.realismEnv = true;
                shooter.env.goalieRef = keeper;
            }
            keeper.reservedDive = true;

            foreach (var agent in new Agent[] { shooter, keeper })
            {
                var b = agent.GetComponent<BehaviorParameters>();
                b.BehaviorName = agent == shooter ? "Shooter" : "Goalie";
                b.TeamId = agent == shooter ? 0 : 1;
                b.BehaviorType = BehaviorType.Default;
                b.Model = null;
                if (agent == shooter)
                {
                    b.BrainParameters.VectorObservationSize = 10;
                    b.BrainParameters.ActionSpec = new ActionSpec(8, new[] { 2 });
                }
                else
                {
                    b.BrainParameters.VectorObservationSize = 20;
                    b.BrainParameters.ActionSpec = new ActionSpec(4, new[] { 3, 2 });
                }

                var d = agent.GetComponent<DecisionRequester>();
                d.DecisionPeriod = 2;
                d.TakeActionsBetweenDecisions = false;
            }

            // Attach team's BlockBody visual figures before cloning arenas
            BlockBodyTools.CreateAll();

            var roots = new List<GameObject>(scene.GetRootGameObjects());
            var arena0 = new GameObject("Arena_00");
            foreach (var go in roots)
            {
                if (go.name == "Main Camera" || go.name == "Directional Light")
                    continue;
                if (go.name == "Tester")
                {
                    Object.DestroyImmediate(go);
                    continue;
                }
                go.transform.SetParent(arena0.transform, true);
            }

            const int cols = 4;
            const int total = 16;
            const float spacing = 60f;
            for (int i = 1; i < total; i++)
            {
                int r = i / cols;
                int c = i % cols;
                var clone = Object.Instantiate(arena0, new Vector3(c * spacing, 0f, r * spacing), Quaternion.identity);
                clone.name = $"Arena_{i:00}";
            }

            var hudGo = new GameObject("RealismBroadcastHUD");
            var hud = hudGo.AddComponent<PenaltyKickRL.Preview.RealismBroadcastHUD>();
            hud.focusedEnv = arena0.GetComponentInChildren<PenaltyEnv>();
            hud.mainCam = Camera.main;

            EditorSceneManager.SaveScene(scene, RealismScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PsroTrainSceneTools] Saved 16-arena realism scene at {RealismScenePath}");
        }

        [MenuItem("Penalty/PSRO/4. Build Headless Realism Player")]
        public static void BuildHeadlessRealismPlayer()
        {
            Create16ArenaRealismScene();
            Directory.CreateDirectory(Path.GetDirectoryName(RealismExePath)!);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { RealismScenePath },
                locationPathName = RealismExePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new System.InvalidOperationException($"Build failed: {report.summary.result} (errors: {report.summary.totalErrors})");
            }
            Debug.Log($"[PsroTrainSceneTools] Build succeeded: {RealismExePath} ({report.summary.totalSize / (1024f * 1024f):F1} MB)");
        }

        [MenuItem("Penalty/PSRO/5. Build Realism Showcase Player (Trained ONNX)")]
        public static void BuildRealismShowcasePlayer()
        {
            Create16ArenaRealismScene();
            AssetDatabase.Refresh();
            var shooterModel = AssetDatabase.LoadAssetAtPath<Unity.InferenceEngine.ModelAsset>("Assets/Models/PSRO_Realism_Shooter.onnx");
            var keeperModel = AssetDatabase.LoadAssetAtPath<Unity.InferenceEngine.ModelAsset>("Assets/Models/PSRO_Realism_Keeper.onnx");
            if (shooterModel == null || keeperModel == null)
                throw new System.InvalidOperationException("Trained ONNX models not found under Assets/Models/PSRO_Realism_*.onnx");

            foreach (var s in Object.FindObjectsByType<ShooterAgent>(FindObjectsSortMode.None))
            {
                var b = s.GetComponent<BehaviorParameters>();
                b.Model = shooterModel;
                b.BehaviorType = BehaviorType.InferenceOnly;
                b.InferenceDevice = InferenceDevice.Burst;
            }
            foreach (var k in Object.FindObjectsByType<GoalieAgent>(FindObjectsSortMode.None))
            {
                var b = k.GetComponent<BehaviorParameters>();
                b.Model = keeperModel;
                b.BehaviorType = BehaviorType.InferenceOnly;
                b.InferenceDevice = InferenceDevice.Burst;
            }

            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.SaveScene(scene, RealismShowcaseScenePath);
            AssetDatabase.SaveAssets();

            Directory.CreateDirectory(Path.GetDirectoryName(RealismShowcaseExePath)!);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { RealismShowcaseScenePath },
                locationPathName = RealismShowcaseExePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.InvalidOperationException($"Showcase build failed: {report.summary.result}");
            Debug.Log($"[PsroTrainSceneTools] Showcase build succeeded: {RealismShowcaseExePath}");
        }
    }
}
