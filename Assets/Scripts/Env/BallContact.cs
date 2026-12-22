using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class BallContact : MonoBehaviour
{
    public PenaltyEnv env;

    void OnCollisionEnter(Collision c)
    {
        env.RecordBallContact(c.collider.name);
        if (c.collider.CompareTag("Keeper")) env.NotifyKeeperTouch();
    }
    void OnCollisionStay(Collision c)
    {
        env.RecordBallContact(c.collider.name);
    }
}