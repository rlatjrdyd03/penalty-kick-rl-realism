using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using PenaltyKick.Bots;
using PenaltyKick.Bots.UnityBridge;
using PenaltyKickRL.Runtime;

namespace PenaltyKickRL.EditorTools
{
    public static class BallLaunchValidation
    {
        [MenuItem("Penalty/A2/Validate ShotLaunch Adapter")]
        public static void Validate()
        {
            var goal = new GameObject("TemporaryGoalForValidation") {hideFlags=HideFlags.HideAndDontSave};
            var ball = new GameObject("TemporaryBallForValidation") {hideFlags=HideFlags.HideAndDontSave};
            int count=0;
            try
            {
                var body=ball.AddComponent<Rigidbody>();
                body.linearDamping=BotSpec.BallLinearDamping;
                var launcher=ball.AddComponent<BallLauncher>(); launcher.goalCenter=goal.transform;
                foreach(float speed in new[]{20f,25f,27f})
                foreach(float height in new[]{0f,.5f,3f})
                foreach(float side in new[]{-4.5f,0,4.5f})
                foreach(bool transformed in new[]{false,true})
                {
                    goal.transform.SetPositionAndRotation(transformed?new Vector3(30,0,-20):Vector3.zero,
                        transformed?Quaternion.Euler(0,37,0):Quaternion.identity);
                    body.position=goal.transform.TransformPoint(new Vector3(-11,BotSpec.BallRadius,0));
                    Require(launcher.Launch(height,side,speed),"Valid launch: "+launcher.LastFailure);
                    Require(launcher.LastReachable,"Reachable target");
                    Require(Mathf.Abs(launcher.LastLaunchVelocity.magnitude-speed)<.0001f && launcher.LastLaunchVelocity.magnitude<=27.0001f,"Total speed cap");
                    var localVelocity=goal.transform.InverseTransformDirection(launcher.LastLaunchVelocity).ToVec3();
                    Require(ShotLaunch.CrossGoalLine(new Vec3(-11,BotSpec.BallRadius,0),localVelocity,BotSpec.BallLinearDamping,BotSpec.PhysicsDt,out var hy,out var hz,out _),"Crossing");
                    Require(Mathf.Abs(hy-Mathf.Max(height,BotSpec.BallRadius))<.01f && Mathf.Abs(hz-side)<.01f,"Discrete target after coordinate transform");
                    Require(Mathf.Abs(launcher.LastTargetLocal.y-Mathf.Max(height,BotSpec.BallRadius))<.0001f,"Recorded target clamp");
                    Require(launcher.LastLaunchTime.HasValue,"Launch timestamp captured");
                    count++;
                }
                foreach(float badSpeed in new[]{-1f,28f,float.NaN,float.PositiveInfinity})
                    Require(!launcher.Launch(1.5f,0,badSpeed),"Reject invalid speed");
                Require(launcher.Launch(1.5f,0,0) && !launcher.LastReachable && launcher.LastLaunchVelocity==Vector3.zero,"Zero-speed contract");
                Require(launcher.Launch(1.5f,0,1) && !launcher.LastReachable && Mathf.Abs(launcher.LastLaunchVelocity.magnitude-1)<.0001f,"Unreachable fallback keeps requested speed");
                Require(!launcher.Launch(float.NaN,0,25),"Reject NaN target");
                goal.transform.localScale=Vector3.one*2;
                Require(!launcher.Launch(1.5f,0,25),"Reject scaled arena");
                goal.transform.localScale=Vector3.one;
                body.isKinematic=true;
                Require(!launcher.Launch(1.5f,0,25),"Reject kinematic ball");
                Directory.CreateDirectory("LocalVerification");
                File.WriteAllText("LocalVerification/A2-shotlaunch-adapter.txt", "PASS: "+count+" target/speed/transform cases; total initial speed <=27m/s; target clamp; world/local conversion; launch timestamp; zero/unreachable fallback; invalid input rejected. Unity "+Application.unityVersion);
                Debug.Log("A2_SHOTLAUNCH_ADAPTER_PASS: "+count+" cases");
            }
            finally { UnityEngine.Object.DestroyImmediate(ball); UnityEngine.Object.DestroyImmediate(goal); }
        }
        static void Require(bool value,string message)
        {if(!value) throw new InvalidOperationException("A2 adapter validation failed: "+message);}
    }
}
