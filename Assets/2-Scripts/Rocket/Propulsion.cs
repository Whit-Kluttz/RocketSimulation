using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Rocket engine. Attach to a child GameObject at the bottom of the rocket body;
/// the parent must have a Rigidbody. Hold Z to burn.
/// Thrust = massFlowRate * exhaustVelocity (F = mdot * ve), applied at the engine's
/// position along its up axis, so off-center/tilted engines create torque.
/// Burned fuel is removed from the Rigidbody's mass (rocket equation behaviour).
/// </summary>
public class Propulsion : MonoBehaviour
{

    [Header("Fuel")]
    [Tooltip("Fuel mass in kg. Must be included in (not added to) the Rigidbody's starting mass.")]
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
    }

    void Start()
    {
        // Fuel is part of the rocket's total mass; keep the dry mass positive.
        if (rb != null && fuelAmount >= rb.mass)
            Debug.LogWarning($"Fuel ({fuelAmount} kg) >= Rigidbody mass ({rb.mass} kg). Raise the Rigidbody mass to include fuel + dry mass.", this);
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
        rb.mass = Mathf.Max(rb.mass - burned, 0.001f);
        IsBurning = true;
    }


    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawRay(transform.position, transform.up * 1.5f);
    }
}
