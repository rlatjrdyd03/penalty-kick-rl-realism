using System;
using System.Linq;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;

namespace PenaltyKickRL.EditorTools
{
    // Reuse #22's Reach/Body hierarchy rather than adding a second hit shape.
    public static class KeeperSceneContract
    {
        public static void Apply(GoalieAgent keeper)
        {
            keeper.transform.localScale=Vector3.one;
            keeper.transform.position=keeper.env.FromGoal(new Vector3(-.2f,1,0));
            var reach=keeper.transform.Find("Reach");
            var sphere=reach!=null?reach.GetComponent<SphereCollider>():null;
            if(sphere==null)throw new InvalidOperationException("JudgeTest must contain the #22 Reach sphere.");
            reach.localPosition=Vector3.zero;reach.localScale=Vector3.one;reach.tag="Keeper";
            foreach(var c in keeper.GetComponentsInChildren<Collider>(true))c.enabled=c==sphere;
            sphere.radius=1;sphere.center=Vector3.zero;sphere.isTrigger=false;
            keeper.bodyHalfWidth=0;
            var rb=keeper.GetComponent<Rigidbody>();rb.isKinematic=true;rb.useGravity=false;
            rb.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
        }
        public static void SetActions(Agent agent,int continuous)
        {
            agent.GetComponent<BehaviorParameters>().BrainParameters.ActionSpec=ActionSpec.MakeContinuous(continuous);
        }
        public static void Validate(ShooterAgent shooter,GoalieAgent keeper)
        {
            var colliders=keeper.GetComponentsInChildren<Collider>(true).Where(c=>c.enabled&&c.gameObject.activeInHierarchy).ToArray();
            if(colliders.Length!=1 || !(colliders[0] is SphereCollider s) || s.radius!=1 || s.isTrigger || !s.CompareTag("Keeper") ||
                keeper.bodyHalfWidth!=0 || Vector3.Distance(keeper.transform.localScale,Vector3.one)>.0001f ||
                Vector3.Distance(s.transform.localPosition,Vector3.zero)>.0001f || Vector3.Distance(s.transform.localScale,Vector3.one)>.0001f)
                throw new InvalidOperationException("Keeper sphere/body contract mismatch.");
            foreach(var a in new Agent[]{shooter,keeper})
            {
                var spec=a.GetComponent<BehaviorParameters>().BrainParameters.ActionSpec;
                bool discreteOk=spec.NumDiscreteActions==0 ||
                    (a==shooter && spec.NumDiscreteActions==1 && spec.BranchSizes[0]==2);
                if(!discreteOk || spec.NumContinuousActions!=(a==shooter?5:4))
                    throw new InvalidOperationException("Expected pure continuous Shooter 5 / Goalie 4.");
            }
        }
    }
}
