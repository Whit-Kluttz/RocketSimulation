using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Rocket engine. Attach to a child GameObject at the bottom of the rocket body;
/// the parent must have a Rigidbody. Hold Z to burn.
/// Thrust = massFlowRate * exhaustVelocity (F = mdot * ve), applied at the engine's
/// position along its up axis, so off-center/tilted engines create torque.
/// The Rigidbody's mass is always dryMass + fuelAmount: it updates when fuel burns and when you edit either value
/// (rocket equation behaviour).
/// </summary>
public class Propulsion : MonoBehaviour
{

    [Header("Mass")]
    [Tooltip("Rocket mass in kg without any fuel. The Rigidbody's mass is set to this + the fuel amount, so don't edit the Rigidbody's mass by hand.")]
    [Min(0.001f)] public float dryMass = 100f;

    [Header("Fuel")]
    [Tooltip("Fuel mass in kg. Added to the dry mass to get the Rigidbody's mass.")]
    [Min(0f)] public float fuelAmount = 500f;

    [Tooltip("Fuel burned per second in kg/s (mdot).")]
    [Min(0f)] public float fuelConsumption = 5f;

    [Tooltip("Exhaust velocity in m/s. Thrust (N) = fuelConsumption * exhaustVelocity. ~2500-3500 for chemical rockets.")]
    [Min(0f)] public float exhaustVelocity = 3000f;

    [Header("Controls")]
    public Key igniteKey = Key.Z;

    /// <summary>Current thrust in newtons while burning at full flow.</summary>
    public float Thrust => fuelConsumption * exhaustVelocity;
    public bool IsBurning { get; private set; }

    Rigidbody rb;
    bool keyHeld;

    void Awake()
    {
        rb = GetComponentInParent<Rigidbody>();
        if (rb == null)
            Debug.LogError("Propulsion needs a Rigidbody on a parent object (the rocket body).", this);
        SyncMass();
    }

    // Also runs when a value is edited in the Inspector (in or out of Play mode), so the mass follows right away.
    void OnValidate()
    {
        if (rb == null) rb = GetComponentInParent<Rigidbody>();
        SyncMass();
    }

    // Rigidbody mass = dry mass + remaining fuel.
    void SyncMass()
    {
        if (rb == null) return;
        float mass = Mathf.Max(dryMass + fuelAmount, 0.001f);
        if (!Mathf.Approximately(rb.mass, mass)) rb.mass = mass;
    }

    void Update()
    {
        // Read input every frame; apply physics in FixedUpdate.
        keyHeld = Keyboard.current != null && Keyboard.current[igniteKey].isPressed;
    }

    /// <summary>
    /// Burn our fuel and launch the rocket when a proper key is held
    /// Called in the fixed update of Rocket Manager
    /// </summary>
    public void ActivatePropulsion()
    {
        IsBurning = false;
        if (rb == null || !keyHeld || fuelAmount <= 0f || fuelConsumption <= 0f) return;


        float dt = Time.fixedDeltaTime;

        // If less fuel remains than this step needs, burn only the remainder (scaled thrust).
        float burned = Mathf.Min(fuelConsumption * dt, fuelAmount);
        float throttleScale = burned / (fuelConsumption * dt);

        // Thrust force from momentum flux of exhaust: F = (burned / dt) * ve
        Vector3 force = transform.up * (Thrust * throttleScale);
        rb.AddForceAtPosition(force, transform.position);

        fuelAmount -= burned;
        SyncMass();
        IsBurning = true;
    }


    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawRay(transform.position, transform.up * 1.5f);
    }
}
