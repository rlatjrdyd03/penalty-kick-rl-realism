using System;
using System.IO;
using System.Reflection;
using System.Collections;
using UnityEngine;
using PenaltyKick.Mechanics;
using PenaltyKickRL.Evaluation;
using PenaltyKick.Bots;

namespace PenaltyKickRL.Preview
{
    // Subscribe before Agents: their result handlers reset the episode synchronously.
    [DefaultExecutionOrder(-10000)]
    public sealed class AgentIntegrationMonitor : MonoBehaviour
    {
        public PenaltyEnv env;
        public ShooterAgent shooter;
        public GoalieAgent keeper;
        public int episodeLimit = 100;
        public int seed = 20261120;
        public int Episodes { get; private set; }
        int goals,saves,misses,launches,locks,delayed;
        string failure;
        bool completed,wasKicked,wasSeen;
        float lockTime=-1, firstSeen=-1, deadline;
        float launchSampleTime;
        float? keeperZAtKick;
        bool timeoutCase;
        float minKickDelay=99,maxKickDelay,maxSpeed,maxDiveSpeed,minObservedDelay=99,maxObservedDelay;
        EpisodeCsvWriter csv;
        string directory;
        string opponent;
        readonly FieldInfo kickField=typeof(ShooterAgent).GetField("kick",BindingFlags.Instance|BindingFlags.NonPublic);
        readonly FieldInfo seenField=typeof(GoalieAgent).GetField("seen",BindingFlags.Instance|BindingFlags.NonPublic);
        void Awake()
        {
            UnityEngine.Random.InitState(seed);
            directory=System.IO.Path.Combine("LocalVerification","Integration",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            csv=new EpisodeCsvWriter(System.IO.Path.Combine(directory,"episodes.csv"));
            opponent=PenaltyKick.Bots.Setup.BotFactory.CreateGoalie(keeper.heuristicBot,keeper.botSeed).Name;
            env.BallLaunched+=RecordKeeperPosition;
            env.EpisodeEnded+=Ended;
            Application.logMessageReceived+=Log;
            deadline=Time.realtimeSinceStartup+90;
            if(Application.isBatchMode) Time.timeScale=20;
        }
        void Log(string condition,string stack,LogType type)
        {
            if(type==LogType.Exception || type==LogType.Error) failure=condition;
        }
        void Check(bool ok,string reason) { if(!ok && failure==null) failure=reason; }
        IEnumerator Start()
        {
            timeoutCase=Array.IndexOf(Environment.GetCommandLineArgs(),"-timeoutCase")>=0;
            if(timeoutCase) typeof(ShooterAgent).GetField("bot",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(shooter,new NoApproachBot());
            while(!completed) {yield return new WaitForFixedUpdate(); SampleAfterPhysics();}
        }
        void SampleAfterPhysics()
        {
            if(completed) return;
            var kick=(KickController)kickField.GetValue(shooter);
            if(!env.Kicked && wasKicked) ResetSamples();
            if(kick.Phase==KickPhase.Locked && lockTime<0) {lockTime=Time.fixedTime;locks++;}
            if(env.Kicked && !wasKicked)
            {
                launches++;
                launchSampleTime=Time.fixedTime;
                float dt=Time.fixedTime-lockTime;
                if(lockTime>=0) {minKickDelay=Mathf.Min(minKickDelay,dt);maxKickDelay=Mathf.Max(maxKickDelay,dt);Check(Mathf.Abs(dt-.12f)<.021f,"Kick delay is not 0.12s: "+dt);}
                else Check(false,"Launch without observed lock");
                maxSpeed=Mathf.Max(maxSpeed,env.ball.linearVelocity.magnitude);
                Check(env.ball.linearVelocity.magnitude<=27.01f,"Initial speed above 27");
            }
            object seen=seenField.GetValue(keeper);
            bool seenKick=(bool)seen.GetType().GetField("kicked").GetValue(seen);
            if(seenKick && !wasSeen && env.Kicked)
            {
                firstSeen=Time.fixedTime-launchSampleTime;delayed++;
                minObservedDelay=Mathf.Min(minObservedDelay,firstSeen);maxObservedDelay=Mathf.Max(maxObservedDelay,firstSeen);
                // Capture precedes actions: a launch just after capture appears on the next decision.
                Check(Mathf.Abs(firstSeen-.28f)<=.021f,"Observed kick delay outside agreed 0.28s decision-phase bounds: "+firstSeen);
            }
            if(keeper.HasDived) {maxDiveSpeed=Mathf.Max(maxDiveSpeed,keeper.VelLocal.magnitude);Check(keeper.VelLocal.magnitude<=6.71f,"Dive speed above 6.7");}
            Check(shooter.VelLocal.magnitude<=5.01f,"Shooter speed above 5");
            wasKicked=env.Kicked;wasSeen=seenKick;
        }
        void ResetSamples() {wasKicked=false;wasSeen=false;lockTime=-1;firstSeen=-1;}
        void RecordKeeperPosition() => keeperZAtKick=env.ToGoal(keeper.transform.position).z;

        void Ended(KickResult result,Vector3 hit,float elapsed)
        {
            if(completed) return;
            Episodes++;
            if(result==KickResult.Goal)goals++;else if(result==KickResult.Save)saves++;else misses++;
            Check(elapsed>0 && elapsed<5.1f,"Invalid episode time");
            var kick=(KickController)kickField.GetValue(shooter);
            if(timeoutCase) Check(result==KickResult.Miss && !env.Kicked && kick.Phase==KickPhase.TimedOut && elapsed>=1.55f && elapsed<=1.63f,"Kick timeout contract failed");
            csv.Write(new EpisodeRecord {
                Checkpoint="INTEGRATION-only",Role=EpisodeRole.Shooter,Opponent=opponent,Episode=Episodes,
                ShotY=env.Kicked?(float?)kick.LockedAimHeight:null,ShotZ=env.Kicked?(float?)kick.LockedAimSide:null,
                DiveY=keeper.HasDived?(float?)keeper.DiveTarget.y:null,DiveZ=keeper.HasDived?(float?)keeper.DiveTarget.z:null,
                DiveStartTime=keeper.HasDived && env.Kicked?(float?)(keeper.DiveTime-env.KickTime):null,
                KeeperZAtKick=env.Kicked?keeperZAtKick:null,
                HitY=env.GoalLineHit?.y,HitZ=env.GoalLineHit?.z,
                    KeeperTouched=env.KeeperTouched,
                    ActualShotY=env.Kicked?(float?)shooter.LastActualShotY:null,
                    ActualShotZ=env.Kicked?(float?)shooter.LastActualShotZ:null,
                GroundTouched=env.Kicked?(bool?)env.GroundTouchedAfterKick:null,
                FrameTouched=env.Kicked?(bool?)env.FrameTouchedAfterKick:null,
                Result=(EpisodeOutcome)Enum.Parse(typeof(EpisodeOutcome),result.ToString())
            });
            keeperZAtKick=null;
            ResetSamples();
            if(Episodes>=episodeLimit) completed=true;
        }
        void Update()
        {
            if(!completed && failure==null && Time.realtimeSinceStartup<deadline) return;
            if(!completed && failure==null) failure="90s watchdog expired";
            if(csv==null) return;
            csv.Dispose();csv=null;
            string report=$"{(failure==null?"PASS":"FAIL: "+failure)}\nEpisodes={Episodes} Goal={goals} Save={saves} Miss={misses}\nLaunches={launches} Locks={locks} DelayedKickSamples={delayed}\nKickDelayRange={minKickDelay}..{maxKickDelay}\nObservedKickDelayRange={minObservedDelay}..{maxObservedDelay} (6 queued decisions plus capture/action phase; not an exact 0.24s guarantee)\nMaxLaunchSampleSpeed={maxSpeed} MaxDiveSpeed={maxDiveSpeed}\nSeed={seed} Unity={Application.unityVersion}\n";
            File.WriteAllText(System.IO.Path.Combine(directory,"report.txt"),report);
            Debug.Log("INTEGRATION_RESULT: "+report);
            Time.timeScale=0;
#if UNITY_EDITOR
            if(Application.isBatchMode) UnityEditor.EditorApplication.Exit(failure==null?0:1);
#endif
        }
        void OnDestroy() {if(env!=null) { env.BallLaunched-=RecordKeeperPosition; env.EpisodeEnded-=Ended; }Application.logMessageReceived-=Log;csv?.Dispose();}
        void OnGUI() {GUI.Box(new Rect(12,12,700,64),$"Integration {Episodes}/{episodeLimit} | Goal {goals} Save {saves} Miss {misses}\n"+(failure??(completed?"Completed":"Running")));}
        sealed class NoApproachBot : IShooterBot
        {
            public string Name => "verification_no_approach";
            public void ResetEpisode() { }
            public void Decide(in ShooterView view,float[] actions) {Array.Clear(actions,0,actions.Length);}
        }
    }
}
