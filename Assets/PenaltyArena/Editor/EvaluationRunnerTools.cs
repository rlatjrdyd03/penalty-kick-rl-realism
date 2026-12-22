using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Policies;
using PenaltyKickRL.Evaluation;

namespace PenaltyKickRL.EditorTools
{
    public static class EvaluationRunnerTools
    {
        public const string ScenePath="Assets/PenaltyArena/Scenes/EvaluationRun.unity";
        [MenuItem("Penalty/A6/Create Evaluation Scene")]
        public static void Create()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            if(!Application.isBatchMode&&!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            var scene=EditorSceneManager.OpenScene("Assets/Scenes/JudgeTest.unity");
            var s=Object.FindFirstObjectByType<ShooterAgent>();var g=Object.FindFirstObjectByType<GoalieAgent>();
            KeeperSceneContract.Apply(g);
            foreach(var kicker in Object.FindObjectsByType<AutoKicker>(FindObjectsInactive.Include,FindObjectsSortMode.None)) kicker.enabled=false;
            var runner=new GameObject("EvaluationRunner").AddComponent<EvaluationRunner>();
            runner.env=s.env;runner.shooter=s;runner.goalie=g;
            runner.startsJson=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/PenaltyArena/Evaluation/Data/evaluation-starts-1000.json");
            runner.sourceRevision="f6e6ad5";
            ApplyTo(runner);
            KeeperSceneContract.Validate(s,g);
            EditorSceneManager.SaveScene(scene,ScenePath);AssetDatabase.SaveAssets();
        }
        [MenuItem("Penalty/A6/Open Evaluation Scene")]
        public static void Open()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())EditorSceneManager.OpenScene(ScenePath);
        }
        [MenuItem("Penalty/A6/Apply Evaluation Configuration")]
        public static void Apply()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new System.InvalidOperationException("Stop Play first.");
            var runner=Object.FindFirstObjectByType<EvaluationRunner>();
            if(runner==null)throw new System.InvalidOperationException("Open the A6 scene first.");
            ApplyTo(runner);EditorSceneManager.MarkSceneDirty(runner.gameObject.scene);
        }
        static void ApplyTo(EvaluationRunner r)
        {
            if(r.mode!=EvaluationMode.RuleBots&&r.model==null)throw new System.ArgumentException("Assign Model before applying model mode.");
            foreach(var agent in new Agent[]{r.shooter,r.goalie})
            {
                bool target=r.mode==EvaluationMode.ModelVsModel||(r.mode==EvaluationMode.ShooterModel&&agent==r.shooter)||(r.mode==EvaluationMode.GoalieModel&&agent==r.goalie);
                var b=agent.GetComponent<BehaviorParameters>();
                b.BehaviorName=agent==r.shooter?"Shooter":"Goalie";b.TeamId=agent==r.shooter?0:1;
                KeeperSceneContract.SetActions(agent,agent==r.shooter?5:4);
                if(agent==r.shooter && System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-shooterSideAction")>=0)
                    b.BrainParameters.ActionSpec=new Unity.MLAgents.Actuators.ActionSpec(5,new[]{2});
                b.Model=target?(r.mode==EvaluationMode.ModelVsModel&&agent==r.goalie?r.goalieModel:r.model):null;b.InferenceDevice=InferenceDevice.Burst;b.DeterministicInference=false;
                b.BehaviorType=target?BehaviorType.InferenceOnly:BehaviorType.HeuristicOnly;
                var d=agent.GetComponent<DecisionRequester>();d.DecisionPeriod=2;d.TakeActionsBetweenDecisions=false;
            }
        }
        public static void RunBatch()
        {
            string[] args=System.Environment.GetCommandLineArgs();
            string modelPath=GetArg(args,"-modelPath");
            if(!string.IsNullOrEmpty(modelPath)) AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if(System.IO.File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            else Create();
            var r=Object.FindFirstObjectByType<EvaluationRunner>();
            if(r==null) { Create(); r=Object.FindFirstObjectByType<EvaluationRunner>(); }
            if(System.Array.IndexOf(args,"-goalieRole")>=0)r.ruleBotRole=EpisodeRole.Goalie;
            if(System.Array.IndexOf(args,"-missingModelCase")>=0)r.mode=EvaluationMode.ShooterModel;
            string modeArg=GetArg(args,"-mode");
            if(!string.IsNullOrEmpty(modeArg)) r.mode=(EvaluationMode)System.Enum.Parse(typeof(EvaluationMode),modeArg,true);
            string opponentArg=GetArg(args,"-goalieOpponent");
            if(!string.IsNullOrEmpty(opponentArg))
                r.goalieOpponent=System.Enum.Parse<PenaltyKick.Bots.Setup.ShooterBotKind>(opponentArg,true);
            string checkpointArg=GetArg(args,"-checkpoint");
            if(!string.IsNullOrEmpty(checkpointArg)) r.checkpoint=checkpointArg;
            string episodesArg=GetArg(args,"-episodes");
            if(!string.IsNullOrEmpty(episodesArg)) r.episodes=int.Parse(episodesArg,System.Globalization.CultureInfo.InvariantCulture);
            string timeScaleArg=GetArg(args,"-timeScale");
            if(!string.IsNullOrEmpty(timeScaleArg)) r.timeScale=float.Parse(timeScaleArg,System.Globalization.CultureInfo.InvariantCulture);
            string outputDirArg=GetArg(args,"-outputDir");
            if(!string.IsNullOrEmpty(outputDirArg)) r.customOutputDirectory=outputDirArg;
            string sourceRevArg=GetArg(args,"-sourceRevision");
            if(!string.IsNullOrEmpty(sourceRevArg)) r.sourceRevision=sourceRevArg;
            string goaliePath=GetArg(args,"-goalieModelPath");
            if(!string.IsNullOrEmpty(goaliePath)) r.goalieModel=AssetDatabase.LoadAssetAtPath<Unity.InferenceEngine.ModelAsset>(goaliePath);
            if(!string.IsNullOrEmpty(modelPath))
            {
                var loaded=AssetDatabase.LoadAssetAtPath<Unity.InferenceEngine.ModelAsset>(modelPath);
                if(loaded==null) throw new System.IO.FileNotFoundException("Model asset not found: "+modelPath);
                r.model=loaded;
                if(string.IsNullOrEmpty(modeArg)) r.mode=EvaluationMode.ShooterModel;
                ApplyTo(r);
            }
            KeeperSceneContract.Validate(r.shooter,r.goalie);
            EditorApplication.EnterPlaymode();
        }
        static string GetArg(string[] args,string name)
        {
            int idx=System.Array.IndexOf(args,name);
            return idx>=0 && idx+1<args.Length ? args[idx+1] : null;
        }
    }
}
