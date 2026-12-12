using UnityEngine;

/// <summary>
/// Provides an additive wind-velocity contribution at a world position and time.
/// </summary>
public interface IWindZone
{
    bool IsActive { get; }

    Vector3 GetWindContribution(Vector3 worldPosition, float time);
}
