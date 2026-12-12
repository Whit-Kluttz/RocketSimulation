using UnityEngine;

/// <summary>
/// Base component for authored wind effects that contribute velocity inside a zone.
/// </summary>
public abstract class WindEffectZone : MonoBehaviour, IWindZone
{
    [Tooltip("Enables this zone's wind contribution.")]
    public bool zoneEnabled = true;

    public bool IsActive => isActiveAndEnabled && zoneEnabled;

    public abstract Vector3 GetWindContribution(Vector3 worldPosition, float time);

    protected virtual void OnEnable()
    {
        WindField.Instance?.RegisterZone(this);
    }

    protected virtual void OnDisable()
    {
        WindField.Instance?.UnregisterZone(this);
    }
}
