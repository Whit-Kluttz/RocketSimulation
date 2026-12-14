using System;
using UnityEngine;

public class RocketManager : MonoBehaviour
{
    [Header("Rocket Script References")]
    public Weathercock weathercock;
    public Propulsion propulsion;

    /// <summary>Raised after ResetRocket, so other rocket scripts (e.g. Destruction) can clear their own state.</summary>
    public event Action RocketReset;

    Rigidbody rocketRigidbody;
    Vector3 originalPosition;
    Quaternion originalRotation;
    bool originalIsKinematic;
    bool originalEnabled;

    void Awake()
    {
        rocketRigidbody = GetComponent<Rigidbody>();
        if (rocketRigidbody == null)
        {
            Debug.LogError("RocketManager needs a Rigidbody on the same object to reset the rocket.", this);
            return;
        }

        originalPosition = rocketRigidbody.position;
        originalRotation = rocketRigidbody.rotation;
        originalIsKinematic = rocketRigidbody.isKinematic;
        originalEnabled = enabled;
    }

    public void FixedUpdate()
    {
        weathercock.HandleWeatherCocking();
        propulsion.ActivatePropulsion();
    }

    /// <summary>
    /// Reset the rocket to its original position, rotation, and state.
    /// Used by Destruction after a crash and by DebugManager's reset key.
    /// </summary>
    public void ResetRocket()
    {
        if (rocketRigidbody == null) return;

        rocketRigidbody.position = originalPosition;
        rocketRigidbody.rotation = originalRotation;
        rocketRigidbody.linearVelocity = Vector3.zero;
        rocketRigidbody.angularVelocity = Vector3.zero;
        rocketRigidbody.isKinematic = originalIsKinematic;
        enabled = originalEnabled;
        RocketReset?.Invoke();
    }
}
