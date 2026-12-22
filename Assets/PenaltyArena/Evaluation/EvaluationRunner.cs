using System;
using System.IO;
using System.Globalization;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Policies;
using Unity.InferenceEngine;
using PenaltyKick.Bots;
using PenaltyKick.Bots.Setup;
using PenaltyKick.Bots.Evaluation;

namespace PenaltyKickRL.Evaluation
{
    public enum EvaluationMode { RuleBots, ShooterModel, GoalieModel, ModelVsModel }

    // Register before Agents: ShooterAgent.EndEpisode immediately resets the environment clock.
    [DefaultExecutionOrder(-11000)]
    public sealed class EvaluationRunner : MonoBehaviour
    {
        public PenaltyEnv env;
        public ShooterAgent shooter;
        public GoalieAgent goalie;
        public TextAsset startsJson;
        public EvaluationMode mode;
        public EpisodeRole ruleBotRole=EpisodeRole.Shooter;
        public ModelAsset model;
        public ModelAsset goalieModel;
        public ShooterBotKind goalieOpponent=ShooterBotKind.EvalGap;
        public string checkpoint="BOTS-baseline";
        public int episodes=1000;
        public int seed=20261120;
        public float predictiveDiveDistance=.7f;
        public float timeScale=20;
        public string sourceRevision;
        public string customOutputDirectory;
        public int CompletedEpisodes { get; private set; }
        public bool Completed { get; private set; }
        public string Failure { get; private set; }
        public string OutputDirectory { get; private set; }
        EvaluationStartSet starts;
        EpisodeCsvWriter csv;
        StreamWriter resetAudit;
        int shooterResets,goalieResets;
        int lastShooterReset=-1,lastGoalieReset=-1;
        int goals,saves,misses;
        float previousScale,lastProgress;
        string opponent;
        EpisodeRole role;
        bool finished;
        float? keeperZAtKick;

        void Awake()
        {
            previousScale=Time.timeScale;
            try
            {
                ValidateSetup();
                starts=JsonUtility.FromJson<EvaluationStartSet>(startsJson.text);
                EvaluationStartPositions.Validate(starts);
                if(episodes<1 || episodes>starts.starts.Length) throw new ArgumentException("Episodes must fit the fixed start set.");
                if(float.IsNaN(timeScale)||float.IsInfinity(timeScale)||timeScale<=0 || predictiveDiveDistance<=0 ||
                    float.IsNaN(predictiveDiveDistance)||float.IsInfinity(predictiveDiveDistance)) throw new ArgumentException("Invalid time scale/dive distance.");
                UnityEngine.Random.InitState(seed);
                shooter.EvaluationStartProvider=CurrentStart;
                goalie.EvaluationStartProvider=CurrentStart;
                shooter.EvaluationResetCompleted=()=>AuditReset(true);
                goalie.EvaluationResetCompleted=()=>AuditReset(false);
                shooter.heuristicBot=mode==EvaluationMode.GoalieModel?goalieOpponent:ShooterBotKind.EvalGap; shooter.botSeed=seed;
                goalie.heuristicBot=GoalieBotKind.EvalPredictive; goalie.botSeed=seed+1;
                goalie.EvaluationBotFactory=()=>new PredictiveGoalie(diveDistance:predictiveDiveDistance);
                role=mode==EvaluationMode.RuleBots?ruleBotRole:(mode==EvaluationMode.GoalieModel?EpisodeRole.Goalie:EpisodeRole.Shooter);
                opponent=mode==EvaluationMode.ModelVsModel?goalieModel.name:role==EpisodeRole.Shooter?"eval_goalie_predictive":BotFactory.CreateShooter(shooter.heuristicBot,seed).Name;
                OutputDirectory=string.IsNullOrWhiteSpace(customOutputDirectory)
                    ? Path.Combine(Application.isEditor?"LocalVerification":Application.persistentDataPath,"Evaluation",
                        DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8))
                    : Path.GetFullPath(customOutputDirectory);
                if(File.Exists(Path.Combine(OutputDirectory,"episodes.csv"))||File.Exists(Path.Combine(OutputDirectory,"evaluation.csv")))
                    throw new InvalidOperationException("Output directory already contains evaluation CSV files.");
                Directory.CreateDirectory(OutputDirectory);
                csv=new EpisodeCsvWriter(Path.Combine(OutputDirectory,"episodes.csv"));
                resetAudit=new StreamWriter(Path.Combine(OutputDirectory,"starts-audit.csv"));
                resetAudit.WriteLine("episode,role,x,y,z");
                File.WriteAllText(Path.Combine(OutputDirectory,"settings.json"),JsonUtility.ToJson(new Settings {
                    checkpoint=checkpoint,mode=mode.ToString(),role=role.ToString(),seed=seed,episodes=episodes,startSeed=starts.seed,
                    diveDistance=predictiveDiveDistance,unity=Application.unityVersion,sourceRevision=sourceRevision,
                    startData=startsJson.text,modelName=model!=null?model.name:"none",timing="Goalie: 6 queued decisions (0.24s), launch perception ~0.28s. Shooter model: keeper state delayed 4 decisions (0.16s). Rule bots retain their existing observation path."
                },true));
                env.BallLaunched+=RecordKeeperPosition;
                env.EpisodeEnded+=Ended;
                Application.logMessageReceived+=Logged;
                Time.timeScale=timeScale; lastProgress=Time.realtimeSinceStartup;
            }
            catch(Exception e) { Failure=e.Message; Finish(); }
        }
        EvaluationStart CurrentStart()=>starts.starts[Mathf.Min(CompletedEpisodes,episodes-1)];
        void AuditReset(bool isShooter)
        {
            if(Completed||finished||resetAudit==null)return;
            var row=CurrentStart();
            var actual=env.ToGoal(isShooter?shooter.transform.position:goalie.transform.position);
            var expected=isShooter?row.shooterFootPosition:row.goalieFootPosition+Vector3.up;
            if(Vector3.Distance(actual,expected)>.0001f)Failure="Fixed start position was not applied.";
            // Academy may initialise/reset the first episode twice before its first action.
            if((isShooter?lastShooterReset:lastGoalieReset)==CompletedEpisodes)return;
            if(isShooter)lastShooterReset=CompletedEpisodes;else lastGoalieReset=CompletedEpisodes;
            if(isShooter)shooterResets++;else goalieResets++;
            resetAudit.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1},{2:R},{3:R},{4:R}",CompletedEpisodes+1,isShooter?"Shooter":"Goalie",actual.x,actual.y,actual.z));
        }

        void ValidateSetup()
        {
            if(env==null||shooter==null||goalie==null||startsJson==null) throw new ArgumentException("Assign environment, Agents and A5 data.");
            if(shooter.env!=env||goalie.env!=env||shooter.goalie!=goalie.transform||goalie.shooter!=shooter)
                throw new ArgumentException("Agents must share one environment and reference each other.");
            if(string.IsNullOrWhiteSpace(checkpoint)) throw new ArgumentException("Checkpoint is required.");
            if(mode==EvaluationMode.ModelVsModel && goalieModel==null) throw new ArgumentException("Assign goalie model.");
            if(mode!=EvaluationMode.RuleBots && (model==null || checkpoint.StartsWith("BOTS",StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Model evaluation requires a model and its checkpoint label.");
            foreach(var a in new Agent[]{shooter,goalie})
            {
                bool target=mode==EvaluationMode.ModelVsModel||(mode==EvaluationMode.ShooterModel && a==shooter)||(mode==EvaluationMode.GoalieModel && a==goalie);
                var b=a.GetComponent<BehaviorParameters>(); var d=a.GetComponent<DecisionRequester>();
                if(b==null||d==null||d.DecisionPeriod!=2||d.TakeActionsBetweenDecisions)
                    throw new ArgumentException("Decision period must be 2; actions between decisions must be off.");
                var spec=b.BrainParameters.ActionSpec;
                // Shooter may add the stage-3 side branch (one branch of size 2); Goalie stays purely continuous.
                bool discreteOk=spec.NumDiscreteActions==0 ||
                    (a==shooter && spec.NumDiscreteActions==1 && spec.BranchSizes[0]==PenaltyKick.Bots.ShooterSide.BranchSize);
                if(!discreteOk || spec.NumContinuousActions!=(a==shooter?5:4))
                    throw new ArgumentException("Actions: Shooter 5 continuous (+ optional side branch of size 2), Goalie 4 continuous, no other branches.");
                if(b.BehaviorType!=(target?BehaviorType.InferenceOnly:BehaviorType.HeuristicOnly) ||
                    (target && (b.Model!=(mode==EvaluationMode.ModelVsModel && a==goalie?goalieModel:model) || b.InferenceDevice!=InferenceDevice.Burst || b.DeterministicInference)))
                    throw new ArgumentException("Apply A6 configuration before Play (CPU stochastic inference / heuristic opponent).");
                if(b.BehaviorName!=(a==shooter?"Shooter":"Goalie")||b.TeamId!=(a==shooter?0:1))
                    throw new ArgumentException("Behavior name/team does not match the team contract.");
            }
        }
        void RecordKeeperPosition() => keeperZAtKick=env.ToGoal(goalie.transform.position).z;

        void Ended(KickResult result,Vector3 hit,float elapsed)
        {
            if(finished || CompletedEpisodes>=episodes) return;
            try
            {
                if(result==KickResult.Goal)goals++;else if(result==KickResult.Save)saves++;else misses++;
                csv.Write(new EpisodeRecord {Checkpoint=checkpoint,Role=role,Opponent=opponent,Episode=CompletedEpisodes+1,
                    ShotY=env.Kicked?(float?)shooter.LockedShotY:null,ShotZ=env.Kicked?(float?)shooter.LockedShotZ:null,
                    DiveY=goalie.HasDived?(float?)goalie.DiveTarget.y:null,DiveZ=goalie.HasDived?(float?)goalie.DiveTarget.z:null,
                    DiveStartTime=goalie.HasDived&&env.Kicked?(float?)(goalie.DiveTime-env.KickTime):null,
                    KeeperZAtKick=env.Kicked?keeperZAtKick:null,
                    HitY=env.GoalLineHit?.y,HitZ=env.GoalLineHit?.z,
                    KeeperTouched=env.KeeperTouched,
                    ActualShotY=env.Kicked?(float?)shooter.LastActualShotY:null,
                    ActualShotZ=env.Kicked?(float?)shooter.LastActualShotZ:null,
                    GroundTouched=env.Kicked?(bool?)env.GroundTouchedAfterKick:null,
                    FrameTouched=env.Kicked?(bool?)env.FrameTouchedAfterKick:null,
                    Result=(EpisodeOutcome)Enum.Parse(typeof(EpisodeOutcome),result.ToString())});
                keeperZAtKick=null;
                CompletedEpisodes++; lastProgress=Time.realtimeSinceStartup;
                if(CompletedEpisodes==episodes) {Completed=true; StopAgents();}
            }
            catch(Exception e) {Failure=e.Message;StopAgents();}
        }
        void Logged(string message,string stack,LogType type)
        { if(type==LogType.Exception||type==LogType.Error) Failure=message; }
        void Update()
        {
            if(finished)return;
            if(Time.realtimeSinceStartup-lastProgress>60) Failure="No episode completed for 60 real seconds.";
            if(Completed||Failure!=null) Finish();
        }
        void StopAgents()
        {
            if(shooter!=null) {shooter.enabled=false;var d=shooter.GetComponent<DecisionRequester>();if(d!=null)d.enabled=false;}
            if(goalie!=null) {goalie.enabled=false;var d=goalie.GetComponent<DecisionRequester>();if(d!=null)d.enabled=false;}
        }
        void Finish()
        {
            if(finished)return;finished=true;StopAgents();csv?.Dispose();csv=null;resetAudit?.Dispose();resetAudit=null;
            if(Completed && (shooterResets!=episodes||goalieResets!=episodes))Failure="Fixed reset count mismatch.";
            if(OutputDirectory!=null)
            {
                float rate=CompletedEpisodes>0?(role==EpisodeRole.Shooter?goals:saves+misses)/(float)CompletedEpisodes:0;
                if(Completed && Failure==null)
                    File.WriteAllText(Path.Combine(OutputDirectory,"evaluation.csv"),"checkpoint,role,opponent,episodes,goals,saves,misses,rate\n"+
                        $"{Quote(checkpoint)},{role},{Quote(opponent)},{CompletedEpisodes},{goals},{saves},{misses},{rate.ToString("R",CultureInfo.InvariantCulture)}\n");
                File.WriteAllText(Path.Combine(OutputDirectory,"status.txt"),$"{(Completed&&Failure==null?"COMPLETE":"FAILED")}\n{Failure}\nEpisodes={CompletedEpisodes}\nGoal={goals} Save={saves} Miss={misses}\n");
            }
            Debug.Log($"A6_RESULT: {(Completed&&Failure==null?"COMPLETE":"FAILED")} episodes={CompletedEpisodes} Goal={goals} Save={saves} Miss={misses} path={OutputDirectory} error={Failure}");
            Time.timeScale=0;
#if UNITY_EDITOR
            if(Application.isBatchMode) UnityEditor.EditorApplication.Exit(Completed&&Failure==null?0:1);
#endif
        }
        static string Quote(string s)=>"\""+s.Replace("\"","\"\"")+"\"";
        void OnDestroy()
        {
            if(env!=null) { env.BallLaunched-=RecordKeeperPosition; env.EpisodeEnded-=Ended; } Application.logMessageReceived-=Logged;
            csv?.Dispose();resetAudit?.Dispose(); Time.timeScale=previousScale;
        }
        void OnGUI()=>GUI.Box(new Rect(12,12,740,64),$"A6 {mode}: {CompletedEpisodes}/{episodes} | Goal {goals} Save {saves} Miss {misses}\n"+(Failure??(Completed?"Complete: "+OutputDirectory:"Running fixed starts")));
        [Serializable] sealed class Settings
        {
            public string checkpoint,mode,role,unity,sourceRevision,startData,modelName,timing;
            public int seed,episodes,startSeed; public float diveDistance;
        }
    }
}
