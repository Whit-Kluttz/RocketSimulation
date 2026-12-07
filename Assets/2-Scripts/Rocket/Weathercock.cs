using UnityEngine;

/// <summary>
/// Passive aerodynamic stability ("weathercocking"), after NASA Glenn's rocket stability page.
/// The rocket rotates about its center of gravity (cg), while the aerodynamic side force
/// acts at the center of pressure (cp). With the cp BELOW the cg (toward the engine), the
/// side force makes a restoring torque that turns the nose into the relative wind.
/// With the cp ABOVE the cg the torque flips and the rocket tumbles (unstable).
/// Attach to the object that has the rocket's Rigidbody.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Weathercock : MonoBehaviour
{
    [Header("Center of pressure")]
    [Tooltip("Distance the cp sits below the center of gravity, in meters, along the rocket's axis. Must be > 0 for stability (like adding fins).")]
    public float cpOffsetBelowCg = 1.5f;

    [Header("Aerodynamics")]
    [Tooltip("Lateral (side-on) reference area in m^2. Bigger fins/body = stronger restoring force.")]
    [Min(0f)] public float lateralArea = 2f;

    [Tooltip("Normal-force coefficient. Roughly 1-2 for a finned body.")]
    [Min(0f)] public float normalForceCoefficient = 1.5f;

    [Tooltip("Sea-level air density in kg/m^3.")]
    public float seaLevelDensity = 1.225f;

    [Tooltip("Density scale height in meters (density drops by 1/e every this many meters). ~8500 for Earth.")]
    [Min(1f)] public float scaleHeight = 8500f;

    [Tooltip("Height of world y = 0 above sea level. Altitude = transform y + this.")]
    public float baseAltitude = 0f;

    Rigidbody rb;

    void Awake() => rb = GetComponent<Rigidbody>();

    void FixedUpdate()
    {
        Vector3 cg = rb.worldCenterOfMass;
        Vector3 axis = transform.up;

        // Air velocity relative to the rocket.
        Vector3 relAir;
        if (WindField.Instance != null) { 
            relAir = WindField.Instance.GetWind(cg, Time.time) - rb.linearVelocity; }
        else { 
            Debug.LogError("!Cannot accept instance of wind field without wind field in scene!"); return; }

        // Component of the relative wind that is perpendicular to the rocket's axis.
        Vector3 lateral = relAir - axis * Vector3.Dot(relAir, axis);
        if (lateral.sqrMagnitude < 1e-6f) return;

        float altitude = Mathf.Max(0f, cg.y + baseAltitude);
        float rho = seaLevelDensity * Mathf.Exp(-altitude / scaleHeight);

        // Side force: F = 1/2 * rho * V * A * Cn * V_lateral
        // (= q * A * Cn * sin(alpha), directed along the lateral relative wind).
        float speed = relAir.magnitude;
        Vector3 force = 0.5f * rho * speed * lateralArea * normalForceCoefficient * lateral;

        // Applied at the cp (below the cg) so it torques the nose into the wind.
        Vector3 cp = cg - axis * cpOffsetBelowCg;
        rb.AddForceAtPosition(force, cp);
    }

    void OnDrawGizmosSelected()
    {
        var body = GetComponent<Rigidbody>();
        Vector3 cg = body != null ? body.worldCenterOfMass : transform.position;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(cg - transform.up * cpOffsetBelowCg, 0.2f);
    }
}
