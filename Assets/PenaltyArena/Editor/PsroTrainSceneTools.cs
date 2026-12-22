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
    }
}
