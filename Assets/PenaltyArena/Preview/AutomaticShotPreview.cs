using System.Collections;
using UnityEngine;
using PenaltyKickRL.Runtime;

namespace PenaltyKickRL.Preview
{
    // Deterministic physics preview only. Optional stationary Keeper collider; no Agent or learning.
    public sealed class AutomaticShotPreview : MonoBehaviour
    {
        public PenaltyEnv env;
        public BallLauncher launcher;
        public LineRenderer trajectory;
        public int episodeLimit = 100;
        public float pauseSeconds = .5f;
        public float shotSpeed = 25f;
        public int Episodes { get; private set; }
        public int Goals { get; private set; }
        public int Misses { get; private set; }
        public int Saves { get; private set; }
        public bool Completed { get; private set; }
        public string Failure { get; private set; }
        public Vector2 CurrentTarget { get; private set; }
        public KickResult LastResult { get; private set; }
        bool waiting;
        // (height, side), metres. Includes clear misses away from post/crossbar contacts.
        static readonly Vector2[] Targets = {
            new Vector2(1.2f,0), new Vector2(1.2f,-2.8f), new Vector2(1.2f,2.8f),
            new Vector2(1.8f,-2.8f), new Vector2(1.8f,2.8f),
            new Vector2(1.2f,-4.3f), new Vector2(1.2f,4.3f), new Vector2(2.8f,0)
        };

        void OnEnable() { if(env != null) env.EpisodeEnded += OnEnded; }
        void OnDisable() { if(env != null) env.EpisodeEnded -= OnEnded; }
        IEnumerator Start()
        {
            if(env == null || launcher == null) { Failure="Assign env and launcher."; yield break; }
            while(episodeLimit <= 0 || Episodes < episodeLimit)
            {
                CurrentTarget=Targets[Episodes % Targets.Length];
                env.ball.isKinematic=false;
                env.ResetEpisode();
                env.ball.WakeUp();
                if(trajectory != null) trajectory.positionCount=0;
                waiting=true;
                if(!launcher.Launch(CurrentTarget.x,CurrentTarget.y,shotSpeed))
                { Failure=launcher.LastFailure; waiting=false; yield break; }
                env.NotifyKick();
                yield return new WaitUntil(()=>!waiting);
                yield return new WaitForSeconds(Mathf.Max(0,pauseSeconds));
            }
            Completed=true;
        }
        void FixedUpdate()
        {
            if(!waiting || trajectory == null) return;
            int index=trajectory.positionCount;
            trajectory.positionCount=index+1;
            trajectory.SetPosition(index,env.ball.position);
        }
        void OnEnded(KickResult result,Vector3 hit,float elapsed)
        {
            if(!waiting) return;
            Episodes++;
            LastResult=result;
            if(result==KickResult.Goal) Goals++;
            else if(result==KickResult.Save) Saves++;
            else Misses++;
            waiting=false;
            // Hold the final position so the result/trajectory can be inspected before reset.
            env.ball.linearVelocity=Vector3.zero;
            env.ball.angularVelocity=Vector3.zero;
            env.ball.isKinematic=true;
            Debug.Log($"A2 PREVIEW #{Episodes}: {result}, actual hit(y,z)=({hit.y:F3},{hit.z:F3}), episode seconds={elapsed:F3}");
        }
        void OnGUI()
        {
            GUI.Box(new Rect(12,72,650,68),
                $"A2 physics preview | Episodes {Episodes}/{episodeLimit} | Goals {Goals} | Saves {Saves} | Misses {Misses}\n"+
                $"Target y={CurrentTarget.x:F2}, z={CurrentTarget.y:F2}m | speed={shotSpeed:F1}m/s | Last={LastResult}\n"+
                (Failure ?? (Completed ? "Completed. Stop and restart Play to repeat." : "Automatic shots. Optional stationary contact target; no dive AI.")));
        }
    }
}
