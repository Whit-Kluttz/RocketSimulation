using UnityEngine;
using UnityEngine.InputSystem;

// -- Dev note: Very AI script. Not properly reviewed like the others --
public class MainCamera : MonoBehaviour
{
    [Min(0f)] public float zoomStartSpeed = 50f;
    [Min(0f)] public float fieldOfViewPerSpeed = 0.2f;
    [Min(1f)] public float maximumFieldOfView = 100f;
    [Min(0f)] public float zoomResponsiveness = 5f;

    [Header("Free look")]
    [Tooltip("Degrees of rotation per pixel of mouse drag.")]
    [Min(0f)] public float lookSensitivity = 0.2f;

    Camera mainCamera;
    Quaternion originalRotation;
    bool freeLook;
    float yaw;
    float pitch;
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
        originalRotation = transform.rotation;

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

        UpdateFreeLook();
    }

    // 3 = free look (hold the left mouse button and drag to rotate). 1 or 2 = back to the original rotation.
    void UpdateFreeLook()
    {
        if (Keyboard.current.digit3Key.wasPressedThisFrame && !freeLook)
        {
            freeLook = true;
            Vector3 euler = transform.eulerAngles;
            yaw = euler.y;
            pitch = euler.x > 180f ? euler.x - 360f : euler.x;
        }
        else if (Keyboard.current.digit1Key.wasPressedThisFrame || Keyboard.current.digit2Key.wasPressedThisFrame)
        {
            freeLook = false;
            transform.rotation = originalRotation;
        }

        if (!freeLook || Mouse.current == null || !Mouse.current.leftButton.isPressed)
        {
            return;
        }

        Vector2 drag = Mouse.current.delta.ReadValue();
        yaw += drag.x * lookSensitivity;
        pitch = Mathf.Clamp(pitch - drag.y * lookSensitivity, -89f, 89f);
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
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
