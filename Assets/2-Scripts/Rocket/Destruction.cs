using UnityEngine;

public class Destruction : MonoBehaviour
{
    [Min(0f)] public float destructionSpeedThreshold = 10f;

    RocketManager rocketManager;
    Rigidbody rocketRigidbody;
    Vector3 originalPosition;
    Quaternion originalRotation;

    void Awake()
    {
        rocketManager = GetComponentInParent<RocketManager>();
        if (rocketManager == null)
        {
            Debug.LogError("Destruction requires a RocketManager on the rocket or a parent.", this);
            enabled = false;
            return;
        }

        rocketRigidbody = rocketManager.GetComponent<Rigidbody>();
        if (rocketRigidbody == null)
        {
            Debug.LogError("The RocketManager object must have a Rigidbody to respawn the rocket.", this);
            enabled = false;
            return;
        }

        originalPosition = rocketRigidbody.position;
        originalRotation = rocketRigidbody.rotation;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (collision.relativeVelocity.magnitude < destructionSpeedThreshold)
        {
            return;
        }

        rocketRigidbody.position = originalPosition;
        rocketRigidbody.rotation = originalRotation;
        rocketRigidbody.linearVelocity = Vector3.zero;
        rocketRigidbody.angularVelocity = Vector3.zero;
    }
}
