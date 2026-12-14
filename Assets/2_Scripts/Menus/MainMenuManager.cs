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
/// "Exit Simulation" sits below the scene list on the same tier as "Pick a Scene" (same left edge and font size); it quits
/// the application (stops Play Mode in the editor). Up/Down walk the screen top to bottom: title, scenes (the list opens),
/// Exit, wrapping at the ends. Mouse hover and clicks are handled here directly (no EventSystem needed).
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
    [Tooltip("The 'Exit Simulation' line under the scene list, on the title's tier: it is given the title's left edge, width " +
             "and font size (its height is yours to set). Empty = one is made from the title line " +
             "(right-click this component > Add Exit Line to make it in the editor).")]
    public TMP_Text exitLine;
    public string exitLabel = "Exit Simulation";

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
    const string ExitLineName = "ExitLine";
    const float ExitGap = 1.6f;      // the exit line sits this many option spacings below the last scene

    SceneLoader sceneLoader;
    DataManager dataManager;
    bool open;
    bool loading;
    bool configuring;          // the data screen is open and has the input
    int ignoreInputFrame = -1; // the frame we came back from the data screen; its key press was meant for that screen
    bool cursorVisible = true;
    int selected;
    bool onExit;               // the cursor is on Exit Simulation (the list is closed)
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
        EnsureExitLine();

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
            if (onExit && confirm) QuitSimulation();
            else if (!onExit && (confirm || keyboard.rightArrowKey.wasPressedThisFrame)) Open();
            else if (keyboard.downArrowKey.wasPressedThisFrame) Move(1);    // title -> first scene opens the list
            else if (keyboard.upArrowKey.wasPressedThisFrame) Move(-1);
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

        if (IsOver(exitLine, position))
        {
            if (!onExit && (moved || click))
            {
                open = false;
                onExit = true;
                cursorVisible = true;
                Refresh();
            }
            if (click) QuitSimulation();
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
        return line != null && Utils.IsPointerOver(line, screenPosition);
    }

    // Options that can be picked: a scene name and a line to show it on.
    int Count => Mathf.Min(sceneNames.Length, optionLines.Length);

    string SceneName(int index) => index >= 0 && index < sceneNames.Length && sceneNames[index] != null ? sceneNames[index].Trim() : string.Empty;

    void Open()
    {
        if (Count == 0) return;
        open = true;
        onExit = false;
        selected = 0;
        cursorVisible = true;
        Refresh();
    }

    void Close()
    {
        open = false;
        onExit = false;
        cursorVisible = true;
        Refresh();
    }

    // Steps through everything on screen, top to bottom: 0 = the title, 1..Count = the scenes (list open), then Exit.
    // Wraps at both ends.
    void Move(int direction)
    {
        int stops = 1 + Count + (exitLine != null ? 1 : 0);
        int at = onExit ? Count + 1 : open ? selected + 1 : 0;
        at = (at + direction + stops) % stops;

        open = at >= 1 && at <= Count;
        onExit = at == Count + 1;
        if (open) selected = at - 1;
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

    /// <summary>Quits the application. In the editor (where Application.Quit does nothing) it stops Play Mode instead.</summary>
    public void QuitSimulation()
    {
        loading = true;   // ignore further input while shutting down
        SetStatus("EXIT // SHUTTING DOWN");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    /// <summary>
    /// Makes sure there is an exit line (the assigned one, a child named ExitLine next to the title, or a new copy of the
    /// title placed ExitGap option spacings below the last scene) and puts it on the title's tier: the title's left edge,
    /// width and font size. Returns true if it created one.
    /// </summary>
    bool EnsureExitLine()
    {
        if (titleLine == null) return false;
        bool created = false;

        if (exitLine == null)
        {
            Transform existing = titleLine.transform.parent.Find(ExitLineName);
            if (existing != null) existing.TryGetComponent(out exitLine);
        }
        if (exitLine == null)
        {
            exitLine = Instantiate(titleLine, titleLine.transform.parent);   // same font, size, color and alignment as the title
            exitLine.name = ExitLineName;
            exitLine.rectTransform.anchoredPosition = new Vector2(0f, DefaultExitY());
            created = true;
        }

        // Same tier as the title: line up its left edge and match its size; keep the exit line's own height on screen.
        RectTransform title = titleLine.rectTransform, exit = exitLine.rectTransform;
        exit.anchorMin = title.anchorMin;
        exit.anchorMax = title.anchorMax;
        exit.pivot = title.pivot;
        exit.sizeDelta = title.sizeDelta;
        exit.anchoredPosition = new Vector2(title.anchoredPosition.x, exit.anchoredPosition.y);
        exitLine.fontSize = titleLine.fontSize;
        exitLine.alignment = titleLine.alignment;
        exitLine.text = NoCursor + exitLabel;
        return created;
    }

    // ExitGap option spacings below the last scene line (in the title's anchor space; they share a parent).
    float DefaultExitY()
    {
        TMP_Text last = null, beforeLast = null;
        for (int i = optionLines != null ? optionLines.Length - 1 : -1; i >= 0; i--)
        {
            if (optionLines[i] == null) continue;
            if (last == null) last = optionLines[i];
            else { beforeLast = optionLines[i]; break; }
        }
        if (last == null) return titleLine.rectTransform.anchoredPosition.y - titleLine.rectTransform.rect.height * 2f;

        float step = beforeLast != null
            ? last.rectTransform.anchoredPosition.y - beforeLast.rectTransform.anchoredPosition.y
            : -last.rectTransform.rect.height;
        return last.rectTransform.anchoredPosition.y + step * ExitGap;
    }

#if UNITY_EDITOR
    [ContextMenu("Add Exit Line")]
    void AddExitLineInEditor()
    {
        if (Application.isPlaying) { Debug.LogWarning("Add Exit Line only works in edit mode.", this); return; }
        UnityEditor.Undo.RecordObject(this, "Add Exit Line");
        if (exitLine != null) UnityEditor.Undo.RecordObjects(new Object[] { exitLine, exitLine.rectTransform }, "Add Exit Line");
        if (EnsureExitLine()) UnityEditor.Undo.RegisterCreatedObjectUndo(exitLine.gameObject, "Add Exit Line");
        else if (exitLine == null) { Debug.LogWarning("Add Exit Line needs the title line assigned.", this); return; }
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        Debug.Log($"Exit line ready: '{exitLine.name}' under '{exitLine.transform.parent.name}'. Move it as you like and save the scene.", exitLine);
    }
#endif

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
            titleLine.text = (open || onExit ? NoCursor : Cursor()) + Title;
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

        // Exit sits on the title's tier and looks like it: bright with the '>' when picked, dimmed while the list is open.
        if (exitLine != null)
        {
            exitLine.text = (onExit ? Cursor() : NoCursor) + exitLabel;
            exitLine.color = open ? Color.Lerp(brightColor, dimColor, 0.35f) : brightColor;
        }
    }
}
