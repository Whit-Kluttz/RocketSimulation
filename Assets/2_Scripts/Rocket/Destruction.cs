using UnityEngine;
using UnityEngine.InputSystem;

public class Destruction : MonoBehaviour
{
    [Min(0f)] public float destructionSpeedThreshold = 10f;

    RocketManager rocketManager;
    Rigidbody rocketRigidbody;
    bool isDestroyed;
    GUIStyle messageStyle;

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
    }

    void OnEnable()
    {
        if (rocketManager != null) rocketManager.RocketReset += OnRocketReset;
    }

    void OnDisable()
    {
        if (rocketManager != null) rocketManager.RocketReset -= OnRocketReset;
    }

    void Update()
    {
        if (isDestroyed && !PauseMenu.BlocksInput && Keyboard.current != null &&
            Keyboard.current[Key.Enter].wasPressedThisFrame)
        {
            rocketManager.ResetRocket();
        }
    }

    /// <summary>
    /// Set game over if the rocket is moving too fast
    /// </summary>
    void OnCollisionEnter(Collision collision)
    {
        if (isDestroyed || collision.relativeVelocity.magnitude < destructionSpeedThreshold)
        {
            return;
        }

        isDestroyed = true;
        rocketManager.enabled = false;
        rocketRigidbody.isKinematic = true;
    }

    /// <summary>
    /// GUI that holds reference to the Reset screen on rocket crash
    /// </summary>
    void OnGUI()
    {
        if (!isDestroyed || PauseMenu.IsPaused)
        {
            return;
        }

        Color previousColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previousColor;

        if (messageStyle == null)
        {
            messageStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.Clamp(Screen.height / 18, 24, 64),
                fontStyle = FontStyle.Bold
            };
            messageStyle.normal.textColor = Color.white;
        }

        GUI.Label(
            new Rect(0f, 0f, Screen.width, Screen.height),
            "ROCKET DESTROYED\nPress ENTER to reset",
            messageStyle);
    }

    /// <summary>
    /// Clears the crash screen whenever the rocket is reset (ENTER here, or DebugManager's R key).
    /// </summary>
    void OnRocketReset()
    {
        isDestroyed = false;
    }
}
