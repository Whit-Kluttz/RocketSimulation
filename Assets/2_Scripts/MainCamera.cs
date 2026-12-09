using UnityEngine;
using UnityEngine.InputSystem;

// -- Dev note: Very AI script. Not properly reviewed like the others --
public class MainCamera : MonoBehaviour
{
    [Min(0f)] public float zoomStartSpeed = 50f;
    [Min(0f)] public float fieldOfViewPerSpeed = 0.2f;
    [Min(1f)] public float maximumFieldOfView = 100f;
    [Min(0f)] public float zoomResponsiveness = 5f;

    Camera mainCamera;
    RocketManager rocketManager;
    Rigidbody rocketRigidbody;
    float originalFieldOfView;
    bool speedZoomEnabled = true;

    void Start()
    {
        mainCamera = GetComponent<Camera>();
        if (mainCamera == null)
        {
            Debug.LogError("MainCamera requires a Camera component on the same GameObject.", this);
            enabled = false;
            return;
        }

        originalFieldOfView = mainCamera.fieldOfView;

        SimulationManager simulationManager = SimulationManager.Instance;
        if (simulationManager == null || simulationManager.rocketManager == null)
        {
            Debug.LogError("MainCamera requires a SimulationManager with a RocketManager reference.", this);
            enabled = false;
            return;
        }

        rocketManager = simulationManager.rocketManager;
        rocketRigidbody = rocketManager.GetComponent<Rigidbody>();
        if (rocketRigidbody == null)
        {
            Debug.LogError("The RocketManager object must have a Rigidbody for speed-based camera zoom.", this);
            enabled = false;
        }
    }

    void Update()
    {
        if (Keyboard.current == null)
        {
            return;
        }

        if (Keyboard.current.leftArrowKey.wasPressedThisFrame)
        {
            speedZoomEnabled = false;
        }
        else if (Keyboard.current.rightArrowKey.wasPressedThisFrame)
        {
            speedZoomEnabled = true;
        }
    }

    void LateUpdate()
    {
        UpdateZoom();
    }

    void UpdateZoom()
    {
        if (!speedZoomEnabled || !rocketManager.enabled)
        {
            mainCamera.fieldOfView = originalFieldOfView;
            return;
        }

        float speed = rocketRigidbody.linearVelocity.magnitude;
        float speedAboveThreshold = Mathf.Max(0f, speed - zoomStartSpeed);
        float targetFieldOfView = Mathf.Min(
            originalFieldOfView + speedAboveThreshold * fieldOfViewPerSpeed,
            Mathf.Max(originalFieldOfView, maximumFieldOfView));
        float blend = 1f - Mathf.Exp(-zoomResponsiveness * Time.deltaTime);

        mainCamera.fieldOfView = Mathf.Lerp(mainCamera.fieldOfView, targetFieldOfView, blend);
    }
}
