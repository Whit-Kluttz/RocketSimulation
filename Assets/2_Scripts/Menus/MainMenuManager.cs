using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Text-style main menu. "> Pick a Scene" opens a list of scenes; the '>' selector moves into the list and the
/// options light up. Up/Down moves the selector, Enter/Space (or a click) loads the scene, Escape/Left closes the list.
/// Talks to the rest of the game through GameManager.Instance (scene names and loading come from SceneLoader).
/// Mouse hover and clicks are handled here directly (no EventSystem needed).
/// </summary>
public class MainMenuManager : MonoBehaviour
{
    [Header("Text")]
    [Tooltip("The '> Pick a Scene' line.")]
    public TMP_Text titleLine;
    [Tooltip("One line per scene, in the same order as SceneLoader.scenes.")]
    public TMP_Text[] optionLines;
    [Tooltip("Optional status readout, e.g. STANDBY / LOADING.")]
    public TMP_Text statusLine;

    [Header("Colors")]
    public Color brightColor = new Color(0.82f, 0.96f, 1f, 1f);
    public Color dimColor = new Color(0.24f, 0.30f, 0.32f, 1f);
    public Color selectedColor = Color.white;
    public Color cursorColor = new Color(1f, 0.70f, 0.10f, 1f);
    [Tooltip("Seconds for one blink of the '>' selector. 0 = no blinking.")]
    [Min(0f)] public float blinkPeriod = 1f;

    const string Title = "Pick a Scene";
    const string Indent = "  ";      // options sit this far to the right of the title
    const string NoCursor = "  ";    // same width as "> ", keeps the text aligned (the font is monospaced)

    SceneLoader sceneLoader;
    bool open;
    bool loading;
    bool cursorVisible = true;
    int selected;

    void Start()
    {
        GameManager manager = GameManager.Instance;
        if (manager == null || manager.sceneLoader == null)
        {
            Debug.LogError("MainMenuManager requires a GameManager with a SceneLoader reference.", this);
            enabled = false;
            return;
        }

        sceneLoader = manager.sceneLoader;
        if (optionLines == null) optionLines = new TMP_Text[0];
        if (optionLines.Length < sceneLoader.Count)
            Debug.LogWarning("MainMenuManager has fewer option lines than SceneLoader has scenes.", this);

        Refresh();
    }

    void Update()
    {
        if (loading) return;

        UpdateBlink();
        HandleKeyboard();
        HandleMouse();
    }

    void UpdateBlink()
    {
        bool visible = blinkPeriod <= 0f || Mathf.Repeat(Time.unscaledTime, blinkPeriod) < blinkPeriod * 0.7f;
        if (visible == cursorVisible) return;
        cursorVisible = visible;
        Refresh();
    }

    void HandleKeyboard()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        bool confirm = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame
                    || keyboard.spaceKey.wasPressedThisFrame;

        if (!open)
        {
            if (confirm || keyboard.rightArrowKey.wasPressedThisFrame) Open();
            return;
        }

        if (keyboard.upArrowKey.wasPressedThisFrame) Move(-1);
        else if (keyboard.downArrowKey.wasPressedThisFrame) Move(1);
        else if (confirm) Load(selected);
        else if (keyboard.escapeKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame) Close();
    }

    void HandleMouse()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        Vector2 position = mouse.position.ReadValue();
        bool click = mouse.leftButton.wasPressedThisFrame;

        if (click && IsOver(titleLine, position))
        {
            if (open) Close(); else Open();
            return;
        }

        if (!open) return;

        for (int i = 0; i < sceneLoader.Count && i < optionLines.Length; i++)
        {
            if (!IsOver(optionLines[i], position)) continue;

            if (selected != i)
            {
                selected = i;
                Refresh();
            }
            if (click) Load(i);
            return;
        }
    }

    static bool IsOver(TMP_Text line, Vector2 screenPosition)
    {
        // Canvas is Screen Space - Overlay, so no camera is needed.
        return line != null && RectTransformUtility.RectangleContainsScreenPoint(line.rectTransform, screenPosition, null);
    }

    void Open()
    {
        open = true;
        selected = 0;
        cursorVisible = true;
        Refresh();
    }

    void Close()
    {
        open = false;
        cursorVisible = true;
        Refresh();
    }

    void Move(int direction)
    {
        int count = sceneLoader.Count;
        if (count == 0) return;
        selected = (selected + direction + count) % count;
        cursorVisible = true;
        Refresh();
    }

    void Load(int index)
    {
        loading = true;
        SetStatus($"LOADING // {sceneLoader.GetSceneName(index).ToUpperInvariant()}");
        if (!sceneLoader.LoadScene(index))
        {
            loading = false;
            SetStatus("ERROR // SCENE UNAVAILABLE");
        }
    }

    void SetStatus(string text)
    {
        if (statusLine != null) statusLine.text = text;
    }

    string Cursor()
    {
        string hex = ColorUtility.ToHtmlStringRGBA(cursorColor);
        return cursorVisible ? $"<color=#{hex}>></color> " : NoCursor;
    }

    // Redraws every line from the current state. Closed: the cursor is on the title and the options are grayed out.
    // Open: the cursor is on the selected option and the options light up.
    void Refresh()
    {
        if (titleLine != null)
        {
            titleLine.text = (open ? NoCursor : Cursor()) + Title;
            titleLine.color = open ? Color.Lerp(brightColor, dimColor, 0.35f) : brightColor;
        }

        for (int i = 0; i < optionLines.Length; i++)
        {
            if (optionLines[i] == null) continue;

            bool isSelected = open && i == selected;
            optionLines[i].text = Indent + (isSelected ? Cursor() : NoCursor) + sceneLoader.GetLabel(i);
            optionLines[i].color = !open ? dimColor : (isSelected ? selectedColor : brightColor);
        }
    }
}
