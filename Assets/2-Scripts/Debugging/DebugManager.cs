using Unity.Collections;
using UnityEngine;

public class DebugManager : MonoBehaviour
{
    public SimulationManager SimulationManager;

    [Header("Weathercock References")]
    [ReadOnly] public float angleOfAttack;
    [ReadOnly] public Vector3 velocity;
    [ReadOnly] public float speed;
    [ReadOnly] public Vector3 travelDir;
    [ReadOnly] public Vector3 noseDir;
    [ReadOnly] public Vector3 relativeAir;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        SimulationManager = SimulationManager.Instance;
    }

    // Update is called once per frame
    void Update()
    {
        if (SimulationManager == null || SimulationManager.rocketManager == null ||
            SimulationManager.rocketManager.weathercock == null)
        {
            return;
        }

        Weathercock weathercock = SimulationManager.rocketManager.weathercock;
        angleOfAttack = weathercock.angleOfAttack;
        velocity = weathercock.velocity;
        speed = weathercock.speed;
        travelDir = weathercock.travelDir;
        noseDir = weathercock.noseDir;
        relativeAir = weathercock.relativeAir;

        Debug.Log($"Angle of Attack: {angleOfAttack:F2}°, Velocity: {velocity}, Speed: {speed:F2}, " +
            $"Travel Direction: {travelDir}, Nose Direction: {noseDir}, Relative Air: {relativeAir}");
    }
}
