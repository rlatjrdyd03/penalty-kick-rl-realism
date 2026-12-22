using System;
using UnityEngine;
using PenaltyKick.Bots;
using PenaltyKick.Bots.UnityBridge;

namespace PenaltyKickRL.Runtime
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class BallLauncher : MonoBehaviour
    {
        public Transform goalCenter;
        public Vector3 LastLaunchVelocity { get; private set; }
        public Vector3 LastTargetLocal { get; private set; }
        public string LastFailure { get; private set; }
        public bool LastReachable { get; private set; }
        public float LastFlightTime { get; private set; }
        public double? LastLaunchTime { get; private set; }

        // Goal-local target coordinates (metres), TOTAL initial speed (m/s).
        // No reset or timing logic here: the caller/J4 decides when to launch.
        public bool Launch(float aimHeight, float aimSide, float speed)
        {
            var body = GetComponent<Rigidbody>();
            if (goalCenter == null) return Fail("Assign goalCenter.");
            if (!Finite(aimHeight) || !Finite(aimSide) || aimHeight < 0 || aimHeight > BotSpec.AimMaxHeight ||
                Mathf.Abs(aimSide) > BotSpec.AimHalfWidth) return Fail("Target outside the agreed Aim range.");
            if (!Finite(speed) || speed < 0 || speed > BotSpec.MaxShotSpeed)
                return Fail("Initial speed must be finite and between 0 and 27m/s.");
            if (body.isKinematic || !body.useGravity || Mathf.Abs(body.linearDamping-BotSpec.BallLinearDamping)>.00001f)
                return Fail("Use a dynamic body with gravity and BotSpec.BallLinearDamping.");
            if (Vector3.Distance(goalCenter.lossyScale, Vector3.one) > .0001f)
                return Fail("Arena scale must be one.");
            var localGravity=goalCenter.InverseTransformDirection(Physics.gravity);
            if(Vector3.Distance(localGravity,new Vector3(0,-BotSpec.Gravity,0))>.0001f ||
                Mathf.Abs(Time.fixedDeltaTime-BotSpec.PhysicsDt)>.00001f)
                return Fail("Arena must be upright; gravity and timestep must match BotSpec.");
            var localPosition=goalCenter.InverseTransformPoint(body.position);
            if(!Finite(localPosition) || localPosition.x>=BotSpec.GoalLineX-.001f)
                return Fail("Ball must start behind the goal line.");
            // ShotLaunch expects arena coordinates. Rotate its output back into world space.
            var shot=ShotLaunch.Solve(localPosition.ToVec3(),aimHeight,aimSide,speed);
            var velocity=goalCenter.TransformDirection(shot.Velocity.ToVector3());
            if(!Finite(velocity) || velocity.magnitude>BotSpec.MaxShotSpeed+.0001f)
                return Fail("Invalid result from ShotLaunch.");
            body.angularVelocity = Vector3.zero;
            body.linearVelocity = velocity;
            body.WakeUp();
            LastLaunchVelocity = velocity;
            LastTargetLocal = new Vector3(BotSpec.GoalLineX, shot.TargetY, shot.TargetZ);
            LastReachable=shot.Reachable;
            LastFlightTime=shot.FlightTime;
            LastLaunchTime=Time.fixedTimeAsDouble;
            LastFailure = null;
            return true;
        }

        bool Fail(string message)
        {
            LastFailure=message; LastReachable=false; LastFlightTime=float.NaN; LastLaunchTime=null;
            return false;
        }
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
    }
}
