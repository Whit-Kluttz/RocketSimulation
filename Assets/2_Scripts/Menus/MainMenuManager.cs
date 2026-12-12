using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Text-style main menu. "> Pick a Scene" opens a list of scenes; the '>' selector moves into the list and the
/// options light up. Down/Right/Enter/Space opens the list, Up/Down moves the selector, Enter/Space (or a click) loads
/// the scene, Escape/Left closes the list. The entries come from sceneNames: each one is the text shown in the menu, the
/// name in the LOADING readout and the scene that gets loaded. Loading goes through GameManager.Instance.sceneLoader.
/// Picking a scene opens the data screen (GameManager.Instance.dataManager) to set rocket and wind values; LAUNCH there loads
/// the scene, BACK returns here. Without a DataManager, picking a scene loads it straight away.
/// Mouse hover and clicks are handled here directly (no EventSystem needed).
/// </summary>
public class MainMenuManager : MonoBehaviour
{
    [Header("Scenes")]
    [Tooltip("One entry per menu option, top to bottom. Each is shown in the menu and is the exact name of the scene to load " +
             "(the file name without .unity, listed in Build Settings).")]
    public string[] sceneNames = { "BasicLaunch", "CityLaunch", "MountainLaunch" };

    [Header("Text")]
    [Tooltip("The '> Pick a Scene' line.")]
    public TMP_Text titleLine;
    [Tooltip("One line per scene, in the same order as sceneNames. Lines without a scene name are left blank.")]
    public TMP_Text[] optionLines;
    [Tooltip("Optional status readout, e.g. STANDBY / LOADING.")]
    public TMP_Text statusLine;
    [Tooltip("Parent of the title and option lines (Selection_Scene). Hidden while the data screen is open. " +
             "Empty = the title line's parent.")]
    public GameObject selectionRoot;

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
    DataManager dataManager;
    bool open;
    bool loading;
    bool configuring;          // the data screen is open and has the input
    int ignoreInputFrame = -1; // the frame we came back from the data screen; its key press was meant for that screen
    bool cursorVisible = true;
    int selected;
    Vector2 lastMousePosition;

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
        dataManager = manager.dataManager;
        if (dataManager == null)
            Debug.LogWarning("GameManager has no DataManager reference; picking a scene will load it without the data screen.", this);
        if (selectionRoot == null && titleLine != null && titleLine.transform.parent != null
            && titleLine.transform.parent.GetComponent<Canvas>() == null)
            selectionRoot = titleLine.transform.parent.gameObject;
        if (optionLines == null) optionLines = new TMP_Text[0];
        if (sceneNames == null) sceneNames = new string[0];
        if (optionLines.Length < sceneNames.Length)
            Debug.LogWarning($"MainMenuManager has {sceneNames.Length} scene names but only {optionLines.Length} option lines; " +
                             "the extra names are not shown.", this);

        Refresh();
    }

    void Update()
    {
        if (loading || configuring || Time.frameCount == ignoreInputFrame) return;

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
            if (confirm || keyboard.rightArrowKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame) Open();
            return;
        }

        if (keyboard.upArrowKey.wasPressedThisFrame) Move(-1);
        else if (keyboard.downArrowKey.wasPressedThisFrame) Move(1);
        else if (confirm) Select(selected);
        else if (keyboard.escapeKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame) Close();
    }

    void HandleMouse()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        Vector2 position = mouse.position.ReadValue();
        bool click = mouse.leftButton.wasPressedThisFrame;
        // Hover only selects when the mouse moves, so a pointer resting over a line doesn't undo Up/Down presses.
        bool moved = position != lastMousePosition;
        lastMousePosition = position;

        if (click && IsOver(titleLine, position))
        {
            if (open) Close(); else Open();
            return;
        }

        if (!open) return;

        float scroll = mouse.scroll.ReadValue().y;
        if (scroll != 0f) Move(scroll > 0f ? -1 : 1);

        for (int i = 0; i < Count; i++)
        {
            if (!IsOver(optionLines[i], position)) continue;

            if (selected != i && (moved || click))
            {
                selected = i;
                Refresh();
            }
            if (click) Select(i);
            return;
        }
    }

    static bool IsOver(TMP_Text line, Vector2 screenPosition)
    {
        // Canvas is Screen Space - Overlay, so no camera is needed.
        return line != null && RectTransformUtility.RectangleContainsScreenPoint(line.rectTransform, screenPosition, null);
    }

    // Options that can be picked: a scene name and a line to show it on.
    int Count => Mathf.Min(sceneNames.Length, optionLines.Length);

    string SceneName(int index) => index >= 0 && index < sceneNames.Length && sceneNames[index] != null ? sceneNames[index].Trim() : string.Empty;

    void Open()
    {
        if (Count == 0) return;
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
        int count = Count;
        if (count == 0) return;
        selected = (selected + direction + count) % count;
        cursorVisible = true;
        Refresh();
    }

    // A scene was picked: open the data screen for it, or load it right away if there is no data screen.
    void Select(int index)
    {
        string sceneName = SceneName(index);
        if (dataManager != null && dataManager.Open(this, sceneName, () => Load(sceneName), ReturnFromData))
        {
            configuring = true;
            if (selectionRoot != null) selectionRoot.SetActive(false);
            SetStatus($"CONFIGURE // {sceneName.ToUpperInvariant()}");
            return;
        }
        Load(sceneName);
    }

    // Called by the data screen's BACK / Escape.
    void ReturnFromData()
    {
        configuring = false;
        ignoreInputFrame = Time.frameCount;
        if (selectionRoot != null) selectionRoot.SetActive(true);
        SetStatus("STATUS // STANDBY");
        Refresh();
    }

    // Returns false if the scene couldn't be loaded (SceneLoader logs a warning saying why).
    bool Load(string sceneName)
    {
        loading = true;
        SetStatus($"LOADING // {sceneName.ToUpperInvariant()}");
        if (sceneLoader.LoadScene(sceneName)) return true;

        loading = false;
        SetStatus("ERROR // SCENE UNAVAILABLE");
        return false;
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

            if (i >= sceneNames.Length)
            {
                optionLines[i].text = string.Empty;
                continue;
            }

            bool isSelected = open && i == selected;
            optionLines[i].text = Indent + (isSelected ? Cursor() : NoCursor) + SceneName(i);
            optionLines[i].color = !open ? dimColor : (isSelected ? selectedColor : brightColor);
        }
    }
}
