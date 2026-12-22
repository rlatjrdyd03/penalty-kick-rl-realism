using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Policies;
using PenaltyKick.Bots.Setup;
using PenaltyKickRL.Preview;

namespace PenaltyKickRL.EditorTools
{
    public static class AgentIntegrationRunTools
    {
        public const string Path = "Assets/PenaltyArena/Scenes/AgentIntegrationRun.unity";
        [MenuItem("Penalty/Integration/Create Agent Run Scene")]
        public static void Create()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/JudgeTest.unity");
            var shooter = Object.FindFirstObjectByType<ShooterAgent>();
            var keeper = Object.FindFirstObjectByType<GoalieAgent>();
            KeeperSceneContract.Apply(keeper);
            // Kinematic keeper is not displaced by the ground while the sphere dives.
            shooter.heuristicBot = ShooterBotKind.TrainRandomCorner;
            keeper.heuristicBot = GoalieBotKind.TrainRandomDive;
            if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-centerCase")>=0)
            {shooter.heuristicBot=ShooterBotKind.TrainCenter;keeper.heuristicBot=GoalieBotKind.TrainStandStill;}
            foreach (var agent in new Component[]{shooter,keeper})
            {
                var behavior = agent.GetComponent<BehaviorParameters>();
                behavior.BehaviorType = BehaviorType.HeuristicOnly;
                behavior.BehaviorName = agent == shooter ? "Shooter" : "Goalie";
                behavior.TeamId = agent == shooter ? 0 : 1;
                KeeperSceneContract.SetActions((Agent)agent,agent==shooter?5:4);
                var decisions = agent.GetComponent<DecisionRequester>();
                decisions.DecisionPeriod = 2; decisions.TakeActionsBetweenDecisions = false;
            }
            var monitor = new GameObject("IntegrationVerification").AddComponent<AgentIntegrationMonitor>();
            monitor.env = shooter.env; monitor.shooter = shooter; monitor.keeper = keeper;
            KeeperSceneContract.Validate(shooter,keeper);
            EditorSceneManager.SaveScene(scene, Path);
            AssetDatabase.SaveAssets();
        }
        [MenuItem("Penalty/Integration/Open Agent Run Scene")]
        public static void Open()
        {
            if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(Path);
        }
        public static void RunBatch()
        {
            Create();
            EditorApplication.EnterPlaymode();
        }
    }
}
