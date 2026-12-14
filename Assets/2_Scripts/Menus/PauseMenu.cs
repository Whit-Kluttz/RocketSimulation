using System.Text.RegularExpressions;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// In-flight pause menu and controls bar. The left side follows the main menu (label, title, options with the '>'
/// selector, accent bar, footer hints); the right side holds the MISSION HOLD panel, centred at 75% of the screen width,
/// with the mission clock (T+) and a flight snapshot taken when the game paused. Status and accents use a red-orange
/// "hold" color.
/// ESC pauses (time stops) and shows RESUME / RESTART / EXIT TO MENU: Up/Down, the mouse or the scroll wheel picks,
/// Enter/Space/click confirms, ESC again resumes. The controls bar at the bottom of the screen lists the flight keys and
/// is always shown. The UI is built under this object (PauseCanvas): "Build Pause UI" creates it in the editor so it can
/// be arranged, and anything missing is created when the scene starts. Elements are found by name.
/// </summary>
public partial class PauseMenu : MonoBehaviour
{
    [AutoStaticsCleanup] public static bool IsPaused { get; private set; }
    [AutoStaticsCleanup] static int resumedFrame = -1;

    /// <summary>
    /// True while paused, and on the frame the menu closed, so the key that closed it (Enter / ESC) isn't also used by
    /// other scripts' input in the same frame.
    /// </summary>
    public static bool BlocksInput => IsPaused || Time.frameCount == resumedFrame;

    [Header("Scenes")]
    [Tooltip("Scene loaded by EXIT TO MENU (must be in Build Settings).")]
    public string menuSceneName = "MainMenu";

    [Header("Text")]
    [Tooltip("Shown at the bottom of the screen during flight. Anything in [brackets] is drawn in the bright color.")]
    [TextArea] public string controlsText =
        "[Z] HOLD TO IGNITE   [R] RESET ROCKET   [L] DEBUG LINES   [1/2] DEFAULT VIEW   [3] FREE LOOK + DRAG   [ESC] PAUSE";

    [Header("Style (main menu palette, plus the hold color)")]
    public TMP_FontAsset font;
    public Color brightColor = new Color(0.82f, 0.96f, 1f, 1f);
    public Color secondaryColor = new Color(0.55f, 0.75f, 0.80f, 1f);
    public Color dimColor = new Color(0.24f, 0.30f, 0.32f, 1f);
    public Color selectedColor = Color.white;
    public Color accentColor = new Color(1f, 0.70f, 0.10f, 1f);
    [Tooltip("The pause menu's own color: status, panel tab and title marker. A launch 'hold' red-orange.")]
    public Color holdColor = new Color(1f, 0.42f, 0.30f, 1f);
    [Tooltip("Lighter and bluer than the main menu's background, so the frozen flight shows through.")]
    public Color overlayColor = new Color(0.02f, 0.05f, 0.08f, 0.72f);
    [Tooltip("Seconds for one blink of the '>' selector. 0 = no blinking.")]
    [Min(0f)] public float blinkPeriod = 1f;

    static readonly string[] Options = { "RESUME", "RESTART", "EXIT TO MENU" };
    const string Indent = "  ";      // options sit this far right of the panel title, like the main menu
    const string NoCursor = "  ";    // same width as "> " (the font is monospaced)

    GameObject pauseScreen, pauseDim;
    TMP_Text titleLine, statusLine, controlsLine, snapshotLine;
    string snapshot = string.Empty;
    readonly TMP_Text[] optionLines = new TMP_Text[Options.Length];
    readonly Image[] optionHighlights = new Image[Options.Length];
    float pausedAt;
    int selected;
    bool cursorVisible = true;
    bool leaving;
    float timeScaleBeforePause = 1f;
    Vector2 lastMousePosition;

    void Awake()
    {
        IsPaused = false;
        BuildUI();
        ShowPauseScreen(false);
    }

    void OnDestroy()
    {
        // Scene unloaded while paused (e.g. stopping Play Mode): don't leave time frozen.
        if (IsPaused) Time.timeScale = timeScaleBeforePause;
        IsPaused = false;
    }

    void Update()
    {
        if (leaving) return;
        Keyboard keyboard = Keyboard.current;

        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            if (IsPaused) Resume(); else Pause();
            return;
        }
        if (!IsPaused) return;

        UpdateBlink();
        HandleKeyboard(keyboard);
        HandleMouse();
    }

    // ---------------- Pause / actions ----------------

    public void Pause()
    {
        if (IsPaused) return;
        timeScaleBeforePause = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        IsPaused = true;
        selected = 0;
        cursorVisible = true;
        pausedAt = Time.timeSinceLevelLoad;
        snapshot = TakeSnapshot();
        lastMousePosition = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        SetStatus("STATUS // HOLD");
        ShowPauseScreen(true);
        Refresh();
    }

    public void Resume()
    {
        if (!IsPaused) return;
        Time.timeScale = timeScaleBeforePause;
        IsPaused = false;
        resumedFrame = Time.frameCount;
        ShowPauseScreen(false);
    }

    /// <summary>Reloads this scene. The menu's data (DataManager) is applied again, so fuel and position start fresh.</summary>
    public void Restart() => LoadScene(SceneManager.GetActiveScene().name);

    public void ExitToMenu() => LoadScene(menuSceneName);

    void Select(int index)
    {
        switch (index)
        {
            case 0: Resume(); break;
            case 1: Restart(); break;
            case 2: ExitToMenu(); break;
        }
    }

    void LoadScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogWarning($"PauseMenu: scene '{sceneName}' can't be loaded; add it to Build Settings.", this);
            SetStatus("ERROR // SCENE UNAVAILABLE");
            return;
        }

        leaving = true;
        Time.timeScale = timeScaleBeforePause;
        IsPaused = false;
        SetStatus($"LOADING // {sceneName.ToUpperInvariant()}");
        SceneManager.LoadScene(sceneName);
    }

    // ---------------- Input ----------------

    void HandleKeyboard(Keyboard keyboard)
    {
        if (keyboard == null) return;

        if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame) Move(-1);
        else if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame) Move(1);
        else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame ||
                 keyboard.spaceKey.wasPressedThisFrame) Select(selected);
    }

    void HandleMouse()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        Vector2 position = mouse.position.ReadValue();
        bool click = mouse.leftButton.wasPressedThisFrame;
        // Hover only selects when the mouse moves, so a resting pointer doesn't undo Up/Down presses.
        bool moved = position != lastMousePosition;
        lastMousePosition = position;

        float scroll = mouse.scroll.ReadValue().y;
        if (scroll != 0f) Move(scroll > 0f ? -1 : 1);

        for (int i = 0; i < optionLines.Length; i++)
        {
            TMP_Text line = optionLines[i];
            if (line == null || !RectTransformUtility.RectangleContainsScreenPoint(line.rectTransform, position, null)) continue;

            if (selected != i && (moved || click))
            {
                selected = i;
                cursorVisible = true;
                Refresh();
            }
            if (click) Select(i);
            return;
        }
    }

    void Move(int direction)
    {
        selected = (selected + direction + Options.Length) % Options.Length;
        cursorVisible = true;
        Refresh();
    }

    void UpdateBlink()
    {
        bool visible = blinkPeriod <= 0f || Mathf.Repeat(Time.unscaledTime, blinkPeriod) < blinkPeriod * 0.7f;
        if (visible == cursorVisible) return;
        cursorVisible = visible;
        Refresh();
    }

    // ---------------- Drawing ----------------

    void ShowPauseScreen(bool show)
    {
        if (pauseScreen != null) pauseScreen.SetActive(show);
        if (pauseDim != null) pauseDim.SetActive(show);
    }

    void SetStatus(string text)
    {
        if (statusLine != null) statusLine.text = text;
    }

    void Refresh()
    {
        if (titleLine != null) titleLine.text = SceneManager.GetActiveScene().name;
        if (snapshotLine != null) snapshotLine.text = snapshot;

        // Like the main menu: "  > RESUME" with a blinking amber cursor, the selected line white over a faint amber bar.
        string cursor = cursorVisible ? $"<color=#{Hex(accentColor)}>></color> " : NoCursor;
        for (int i = 0; i < optionLines.Length; i++)
        {
            bool isSelected = i == selected;
            if (optionLines[i] != null)
            {
                optionLines[i].text = Indent + (isSelected ? cursor : NoCursor) + Options[i];
                optionLines[i].color = isSelected ? selectedColor : Color.Lerp(brightColor, dimColor, 0.25f);
            }
            if (optionHighlights[i] != null) optionHighlights[i].enabled = isSelected;
        }

        // The HOLD status pulses with the cursor.
        if (statusLine != null) statusLine.alpha = cursorVisible ? 1f : 0.45f;
        if (controlsLine != null) controlsLine.text = KeyRichText(controlsText);
    }

    // The MISSION HOLD panel's readout: label in the secondary color, value in the bright color, one row each.
    string TakeSnapshot()
    {
        int tenths = Mathf.FloorToInt(pausedAt * 10f);
        var rows = new System.Collections.Generic.List<(string, string)>
        {
            ("Scene", SceneManager.GetActiveScene().name.ToUpperInvariant()),
            ("Clock", $"T+ {tenths / 600:00}:{tenths / 10 % 60:00}.{tenths % 10}"),
        };

        SimulationManager sim = SimulationManager.Instance;
        RocketManager rocket = sim != null ? sim.rocketManager : null;
        if (rocket != null && rocket.weathercock != null)
        {
            rows.Add(("Altitude", $"{rocket.weathercock.transform.position.y:F1} m"));
            rows.Add(("Speed", $"{rocket.weathercock.speed:F1} m/s"));
        }
        if (rocket != null && rocket.propulsion != null) rows.Add(("Fuel", $"{rocket.propulsion.fuelAmount:F0} kg"));
        if (sim != null && sim.windfield != null) rows.Add(("Wind", $"{sim.windfield.currSpeed:F1} m/s"));

        var text = new System.Text.StringBuilder();
        foreach ((string label, string value) in rows)
            text.Append($"<color=#{Hex(secondaryColor)}>{label}</color><pos=42%><color=#{Hex(brightColor)}>{value}</color>\n");
        return text.ToString().TrimEnd('\n');
    }

    // "[Z] HOLD TO IGNITE" -> the key in the bright color, the description in the secondary color.
    string KeyRichText(string text) =>
        Regex.Replace(text ?? string.Empty, @"\[[^\]]*\]", m => $"<color=#{Hex(brightColor)}>{m.Value}</color>");

    static string Hex(Color color) => ColorUtility.ToHtmlStringRGBA(color);
    static Color Fade(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

    // ---------------- Building ----------------

    // Layout in 1920x1080 units from the screen centre, on the main menu's grid. The left column is the main menu's
    // (label, title, options, accent bar); the MISSION HOLD panel is centred at 75% of the screen width (x = +480).
    const float EdgeX = 911f, HeaderY = 376f, RuleY = 328f, RuleWidth = 1822f;
    const float TextX = -827f, AccentX = -867f;
    const float OptionStartY = -10f, OptionSpacing = 70f, OptionFontSize = 38f;
    const float PanelCentreX = 0.75f * 1920f - 960f, PanelCentreY = 0f;
    const float PanelWidth = 640f, PanelHeight = 400f, PanelPad = 28f, ContentInset = 40f, BracketLength = 22f;
    const float ControlsRuleY = -496f, ControlsY = -530f;

    /// <summary>
    /// Finds or creates every UI element under this object. Existing elements are kept as they are (so they can be
    /// rearranged in the editor); only missing ones are added. Use Rebuild Pause UI to apply layout changes made here.
    /// </summary>
    public void BuildUI()
    {
#if UNITY_EDITOR
        if (font == null)
            font = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/4_Visuals/Fonts/B612Mono-Regular SDF.asset");
#endif
        // Canvas: Expand keeps a whole 1920x1080 area on screen at any window shape (like the main menu's UIFrame).
        RectTransform canvasRect = Part<RectTransform>("PauseCanvas", transform, out bool newCanvas);
        if (newCanvas)
        {
            var canvas = canvasRect.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = canvasRect.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }

        Image dim = Stretch<Image>("PauseDim", canvasRect, out bool newDim);
        if (newDim) { dim.color = overlayColor; dim.raycastTarget = false; }
        pauseDim = dim.gameObject;

        RectTransform frame = Rect("UIFrame", canvasRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920f, 1080f));
        RectTransform screen = Stretch<RectTransform>("PauseScreen", frame, out _);
        pauseScreen = screen.gameObject;
        Color line = Fade(brightColor, 0.15f);

        // Header and footer rows, on the main menu's grid. The status is the hold color instead of amber.
        Text("HeaderLeft", screen, new Vector2(0f, 1f), new Vector2(-EdgeX, HeaderY), new Vector2(900f, 36f), 22f, secondaryColor,
            TextAlignmentOptions.TopLeft, "FLIGHT CONTROL  //  IN-FLIGHT CONSOLE");
        statusLine = Text("StatusLine", screen, new Vector2(1f, 1f), new Vector2(EdgeX, HeaderY), new Vector2(700f, 36f), 22f,
            holdColor, TextAlignmentOptions.TopRight, "STATUS // HOLD");
        Bar("HeaderRule", screen, new Vector2(0.5f, 1f), new Vector2(0f, RuleY), new Vector2(RuleWidth, 1f), line);
        Bar("FooterRule", screen, new Vector2(0.5f, 0f), new Vector2(0f, -RuleY), new Vector2(RuleWidth, 1f), line);
        Text("FooterLeft", screen, new Vector2(0f, 0f), new Vector2(-EdgeX, -HeaderY), new Vector2(900f, 32f), 20f, secondaryColor,
            TextAlignmentOptions.BottomLeft, "ROCKET FLIGHT SIMULATION SUITE  //  BUILD 0.1");
        Text("FooterRight", screen, new Vector2(1f, 0f), new Vector2(EdgeX, -HeaderY), new Vector2(900f, 32f), 20f, secondaryColor,
            TextAlignmentOptions.BottomRight, KeyRichText("[UP/DN] NAVIGATE   [ENTER] SELECT   [ESC] RESUME"));

        // Left column, as on the main menu: accent bar, label, title (the scene), options with the '>' selector.
        Bar("MenuAccent", screen, new Vector2(0f, 0.5f), new Vector2(AccentX, 0f), new Vector2(3f, 360f), Fade(holdColor, 0.85f));
        Text("MenuLabel", screen, new Vector2(0f, 0.5f), new Vector2(TextX, 150f), new Vector2(700f, 32f), 22f, accentColor,
            TextAlignmentOptions.Left, "// SIMULATION PAUSED");
        titleLine = Text("TitleLine", screen, new Vector2(0f, 0.5f), new Vector2(TextX, 70f), new Vector2(900f, 64f), 44f,
            brightColor, TextAlignmentOptions.Left, "Scene");
        for (int i = 0; i < Options.Length; i++)
        {
            Vector2 at = new Vector2(TextX, OptionStartY - OptionSpacing * i);
            Image highlight = Part<Image>($"Option{i + 1}_Highlight", screen, out bool newHighlight);
            if (newHighlight)
            {
                Place(highlight.rectTransform, new Vector2(0f, 0.5f), at - new Vector2(12f, 0f), new Vector2(560f, 58f));
                highlight.color = Fade(accentColor, 0.08f);
                highlight.raycastTarget = false;
            }
            optionHighlights[i] = highlight;
            optionLines[i] = Text($"Option{i + 1}", screen, new Vector2(0f, 0.5f), at, new Vector2(900f, 64f), OptionFontSize,
                brightColor, TextAlignmentOptions.Left, Indent + NoCursor + Options[i]);
        }

        // MISSION HOLD panel, right side: faint fill, corner brackets, hold-colored tab, title, subtitle, flight snapshot.
        float top = PanelCentreY + PanelHeight * 0.5f, bottom = PanelCentreY - PanelHeight * 0.5f;
        float left = PanelCentreX - PanelWidth * 0.5f, right = PanelCentreX + PanelWidth * 0.5f;
        float contentX = left + ContentInset, contentWidth = right - PanelPad - contentX;
        Bar("Panel_Background", screen, new Vector2(0.5f, 0.5f), new Vector2(PanelCentreX, PanelCentreY),
            new Vector2(PanelWidth, PanelHeight), Fade(brightColor, 0.035f));
        Corners(screen, left, right, top, bottom, Fade(brightColor, 0.4f));
        Bar("Panel_Tab", screen, new Vector2(0f, 1f), new Vector2(contentX, top), new Vector2(140f, 4f), holdColor);
        Text("Panel_Title", screen, new Vector2(0f, 1f), new Vector2(contentX, top - 22f), new Vector2(contentWidth, 40f), 30f,
            brightColor, TextAlignmentOptions.TopLeft, "MISSION HOLD");
        Text("Panel_Subtitle", screen, new Vector2(1f, 1f), new Vector2(right - PanelPad, top - 28f), new Vector2(contentWidth, 30f),
            18f, secondaryColor, TextAlignmentOptions.TopRight, "// FLIGHT SNAPSHOT");
        Bar("Panel_Divider", screen, new Vector2(0f, 1f), new Vector2(contentX, top - 76f), new Vector2(contentWidth, 1f), line);
        snapshotLine = Text("Panel_Snapshot", screen, new Vector2(0f, 1f), new Vector2(contentX, top - 100f),
            new Vector2(contentWidth, top - 100f - bottom - PanelPad), 24f, brightColor, TextAlignmentOptions.TopLeft,
            "Scene<pos=42%>-");
        snapshotLine.lineSpacing = 18f;

        // Controls bar: always shown, drawn after the pause screen so it stays readable while paused.
        RectTransform bar = Stretch<RectTransform>("ControlsBar", frame, out _);
        bar.SetAsLastSibling();
        Bar("ControlsRule", bar, new Vector2(0.5f, 0f), new Vector2(0f, ControlsRuleY), new Vector2(RuleWidth, 1f), line);
        controlsLine = Text("ControlsText", bar, new Vector2(0.5f, 0f), new Vector2(0f, ControlsY), new Vector2(RuleWidth, 32f),
            20f, secondaryColor, TextAlignmentOptions.Bottom, string.Empty);

        Refresh();
    }

    // L-shaped brackets on the panel's four corners, like the data screen's panels.
    void Corners(Transform parent, float left, float right, float top, float bottom, Color color)
    {
        const float t = 2f;
        Bar("Panel_CornerTL_H", parent, new Vector2(0f, 1f), new Vector2(left, top), new Vector2(BracketLength, t), color);
        Bar("Panel_CornerTL_V", parent, new Vector2(0f, 1f), new Vector2(left, top), new Vector2(t, BracketLength), color);
        Bar("Panel_CornerTR_H", parent, new Vector2(1f, 1f), new Vector2(right, top), new Vector2(BracketLength, t), color);
        Bar("Panel_CornerTR_V", parent, new Vector2(1f, 1f), new Vector2(right, top), new Vector2(t, BracketLength), color);
        Bar("Panel_CornerBL_H", parent, new Vector2(0f, 0f), new Vector2(left, bottom), new Vector2(BracketLength, t), color);
        Bar("Panel_CornerBL_V", parent, new Vector2(0f, 0f), new Vector2(left, bottom), new Vector2(t, BracketLength), color);
        Bar("Panel_CornerBR_H", parent, new Vector2(1f, 0f), new Vector2(right, bottom), new Vector2(BracketLength, t), color);
        Bar("Panel_CornerBR_V", parent, new Vector2(1f, 0f), new Vector2(right, bottom), new Vector2(t, BracketLength), color);
    }

    // A child by name, or a new one with this component (RectTransform included).
    T Part<T>(string partName, Transform parent, out bool created) where T : Component
    {
        Transform found = parent.Find(partName);
        created = found == null;
        if (!created)
        {
            T existing = found.GetComponent<T>();
            return existing != null ? existing : found.gameObject.AddComponent<T>();
        }

        var go = new GameObject(partName, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Build Pause UI");
#endif
        return typeof(T) == typeof(RectTransform) ? go.GetComponent<T>() : go.AddComponent<T>();
    }

    T Stretch<T>(string partName, Transform parent, out bool created) where T : Component
    {
        T part = Part<T>(partName, parent, out created);
        if (created)
        {
            var rect = (RectTransform)part.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        return part;
    }

    RectTransform Rect(string partName, Transform parent, Vector2 pivot, Vector2 position, Vector2 size)
    {
        RectTransform rect = Part<RectTransform>(partName, parent, out bool created);
        if (created) Place(rect, pivot, position, size);
        return rect;
    }

    static void Place(RectTransform rect, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    void Bar(string partName, Transform parent, Vector2 pivot, Vector2 position, Vector2 size, Color color)
    {
        Image image = Part<Image>(partName, parent, out bool created);
        if (!created) return;
        Place(image.rectTransform, pivot, position, size);
        image.color = color;
        image.raycastTarget = false;
    }

    TMP_Text Text(string partName, Transform parent, Vector2 pivot, Vector2 position, Vector2 size, float fontSize, Color color,
        TextAlignmentOptions alignment, string text)
    {
        TextMeshProUGUI label = Part<TextMeshProUGUI>(partName, parent, out bool created);
        if (!created) return label;
        Place(label.rectTransform, pivot, position, size);
        if (font != null) label.font = font;
        label.fontSize = fontSize;
        label.characterSpacing = 4f;
        label.color = color;
        label.alignment = alignment;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.raycastTarget = false;
        label.text = text;
        return label;
    }

#if UNITY_EDITOR
    [ContextMenu("Build Pause UI (add missing)")]
    void BuildInEditor()
    {
        if (Application.isPlaying) { Debug.LogWarning("Build Pause UI only works in edit mode.", this); return; }
        UnityEditor.Undo.RecordObject(this, "Build Pause UI");
        BuildUI();
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }

    [ContextMenu("Rebuild Pause UI (replace all)")]
    void RebuildInEditor()
    {
        if (Application.isPlaying) { Debug.LogWarning("Rebuild Pause UI only works in edit mode.", this); return; }
        Transform old = transform.Find("PauseCanvas");
        if (old != null) UnityEditor.Undo.DestroyObjectImmediate(old.gameObject);
        BuildInEditor();
    }
#endif
}
