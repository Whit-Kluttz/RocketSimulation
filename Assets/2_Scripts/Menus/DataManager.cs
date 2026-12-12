using System;
using System.Collections.Generic;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Rocket settings picked in the main menu. Same meaning and units as the fields on Propulsion.</summary>
[Serializable]
public class RocketData
{
    [Tooltip("Rocket mass in kg without any fuel.")]
    [Min(0.001f)] public float dryMass = 100f;
    [Tooltip("Fuel mass in kg.")]
    [Min(0f)] public float fuelAmount = 500f;
    [Tooltip("Fuel burned per second in kg/s.")]
    [Min(0f)] public float fuelConsumption = 5f;
    [Tooltip("Exhaust velocity in m/s.")]
    [Min(0f)] public float exhaustVelocity = 3000f;
}

/// <summary>Wind settings picked in the main menu. Same meaning and units as the fields on WindField.</summary>
[Serializable]
public class WindData
{
    [Tooltip("Wind speed in m/s at the reference height. 0 = no wind.")]
    [Min(0f)] public float referenceSpeed = 0f;
    [Tooltip("Direction the wind blows TOWARD, as a yaw in degrees. 0 = toward +Z, 90 = toward +X.")]
    public float directionDegrees = 0f;
    [Tooltip("Adds gusts on top of the mean wind.")]
    public bool enableTurbulence = false;
    [Tooltip("Multiplies every turbulence intensity. 1 = as computed.")]
    [Min(0f)] public float intensityScale = 1f;
}

/// <summary>Environment settings picked in the main menu. Only wind for now.</summary>
[Serializable]
public class EnvironmentData
{
    public WindData wind = new WindData();
}

/// <summary>
/// Holds the rocket and environment settings chosen in the main menu and carries them into the simulation scene.
/// After a scene is picked, MainMenuManager calls Open(), which shows the data screen under dataRoot: a ROCKET panel and
/// an ENVIRONMENT // WIND panel side by side, a help line for the selected setting, and LAUNCH / BACK. The main menu's
/// own label, accent bar and controls footer are swapped for the data screen's while it is open.
/// Up/Down moves, Left/Right changes a value (hold Shift for 10x), Enter jumps to LAUNCH (or presses it), Escape goes back.
/// With the mouse: hover to select, left click to increase or press, right click to decrease.
///
/// Right-click this component > Rebuild Data UI (in edit mode) to create the screen's objects in the scene, then arrange
/// and restyle them and save the scene. Everything is found by object name (DryMass, WindSpeed, RocketSummary...),
/// so objects can be moved and restyled freely; anything missing at runtime is created in its default spot.
///
/// This object survives the scene load (DontDestroyOnLoad). When the new scene loads, it hands itself to
/// SimulationManager.Instance.dataManager. The data is only stored and read here; nothing applies it to the rocket or wind yet.
/// </summary>
public partial class DataManager : MonoBehaviour
{
    [AutoStaticsCleanup] public static DataManager Instance { get; private set; }

    [Header("Data")]
    public RocketData rocket = new RocketData();
    public EnvironmentData environment = new EnvironmentData();

    [Header("UI")]
    [Tooltip("The UI parent for the data screen (the 'Data' object under the canvas). Hidden until a scene is picked.")]
    public RectTransform dataRoot;
    [Tooltip("Optional. Text whose font is used for new data screen text. Empty = the main menu's first option line.")]
    public TMP_Text fontTemplate;
    [Tooltip("Main menu objects hidden while the data screen is open. Build Data UI fills in MenuLabel, MenuAccent and FooterRight.")]
    public GameObject[] hideWhileOpen;

    [Header("Style (matches the main menu)")]
    public Color brightColor = new Color(0.82f, 0.96f, 1f, 1f);
    public Color secondaryColor = new Color(0.55f, 0.75f, 0.80f, 1f);
    public Color selectedColor = Color.white;
    public Color accentColor = new Color(1f, 0.70f, 0.10f, 1f);

    const string Indent = "  ";
    const string NoCursor = "  ";   // same width as "> " (the font is monospaced)
    const string ControlsText = "[UP/DN] SELECT   [LT/RT] ADJUST   [SHIFT] x10   [ENTER] CONFIRM   [ESC] BACK";

    enum RowKind { Value, Toggle, Action }

    class Row
    {
        public string key;      // name of the row's text object in the scene; its highlight is key + "_Highlight"
        public int group;       // 0 = rocket panel, 1 = environment panel, 2 = action buttons
        public int slot;        // default line in its panel, or position in the button row
        public RowKind kind;
        public string label;
        public Func<string> help;
        public Func<string> value;
        public Action<int> adjust;   // direction: +1 / -1, already multiplied by 10 when Shift is held
        public Action press;
        public TMP_Text text;
        public Graphic highlight;
    }

    readonly List<Row> rows = new List<Row>();
    TMP_Text sceneLabel, helpLine, rocketSummary, windSummary;
    MainMenuManager menu;
    Func<bool> launch;
    Action back;
    string pendingScene;
    bool isOpen;
    bool cursorVisible = true;
    int selected;
    int openedFrame = -1;
    Vector2 lastMousePosition;

    public bool IsOpen => isOpen;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Back in the main menu with a DataManager kept from an earlier visit: keep its settings, but use this one,
            // since this one's UI references belong to the scene that is loaded now.
            rocket = Instance.rocket;
            environment = Instance.environment;
            Destroy(Instance.gameObject);
        }
        Instance = this;

        if (transform.parent != null)
        {
            Debug.LogWarning("DataManager must be on a root object to survive scene loads; moving it to the root.", this);
            transform.SetParent(null);
        }
        DontDestroyOnLoad(gameObject);
    }

    void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    void Start()
    {
        if (dataRoot != null) dataRoot.gameObject.SetActive(false);
    }

    /// <summary>
    /// Shows the data screen for this scene. launch is called on LAUNCH and returns false if the scene couldn't load;
    /// back is called on BACK / Escape. Returns false if there is no UI to show (dataRoot not set).
    /// </summary>
    public bool Open(MainMenuManager owner, string sceneName, Func<bool> onLaunch, Action onBack)
    {
        if (dataRoot == null)
        {
            Debug.LogWarning("DataManager has no Data Root assigned, so the data screen can't be shown. Loading with the current data.", this);
            return false;
        }

        menu = owner;
        launch = onLaunch;
        back = onBack;
        pendingScene = sceneName;

        if (rows.Count == 0)
        {
            rows.AddRange(DefineRows());
            if (!BuildLayout(out List<string> created))
            {
                rows.Clear();
                return false;
            }
            if (created.Count > 0)
                Debug.LogWarning($"DataManager: created data screen objects that weren't in the scene: {string.Join(", ", created)}. " +
                                 "Use Rebuild Data UI on DataManager to add them to the scene.", this);
        }

        SetMenuDecorationsVisible(false);
        dataRoot.gameObject.SetActive(true);
        isOpen = true;
        selected = 0;
        cursorVisible = true;
        openedFrame = Time.frameCount;   // the key or click that opened this screen must not also act on it
        Refresh();
        return true;
    }

    public void Close()
    {
        isOpen = false;
        if (dataRoot != null) dataRoot.gameObject.SetActive(false);
        SetMenuDecorationsVisible(true);
    }

    void SetMenuDecorationsVisible(bool visible)
    {
        if (hideWhileOpen == null) return;
        foreach (GameObject decoration in hideWhileOpen)
            if (decoration != null) decoration.SetActive(visible);
    }

    /// <summary>Everything this holds, as readable text (for the console).</summary>
    public string Describe()
    {
        WindData wind = environment.wind;
        return "ROCKET\n" +
               $"  dry mass         {rocket.dryMass} kg\n" +
               $"  fuel             {rocket.fuelAmount} kg\n" +
               $"  burn rate        {rocket.fuelConsumption} kg/s\n" +
               $"  exhaust velocity {rocket.exhaustVelocity} m/s\n" +
               "ENVIRONMENT // WIND\n" +
               $"  speed            {wind.referenceSpeed} m/s\n" +
               $"  direction        {wind.directionDegrees} deg\n" +
               $"  turbulence       {(wind.enableTurbulence ? "on" : "off")}\n" +
               $"  gust scale       {wind.intensityScale}x";
    }

    // Runs after the new scene's Awake/OnEnable and before its Start, so scripts can read the data from Start on.
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (pendingScene == null || scene.name != pendingScene) return;
        pendingScene = null;
        isOpen = false;
        rows.Clear();   // the screen was part of the menu scene and is gone now
        sceneLabel = helpLine = rocketSummary = windSummary = null;

        SimulationManager sim = SimulationManager.Instance;
        if (sim == null)
        {
            Debug.LogWarning($"DataManager: scene '{scene.name}' has no SimulationManager, so the menu data was not passed in.", this);
            return;
        }

        sim.dataManager = this;
        Debug.Log($"DataManager: passed menu data to SimulationManager in '{scene.name}'.\n{Describe()}", this);
    }

    // ---------------- Rows ----------------

    // Every setting on the data screen. To add one: add a field to RocketData / WindData and a row here, then use
    // Build Data UI (add missing) to give it a text object.
    List<Row> DefineRows()
    {
        var list = new List<Row>();
        int r = 0, e = 0;   // next free line in each panel

        // Steps are per press; Shift multiplies them by 10.
        list.Add(Value("DryMass", 0, r++, "Dry mass", "Rocket mass without fuel.",
                       () => $"{rocket.dryMass:0} kg",
                       d => rocket.dryMass = Step(rocket.dryMass, d, 10f, 0.001f, 1e7f)));
        list.Add(Value("Fuel", 0, r++, "Fuel", "Fuel mass at launch. It burns off during the flight.",
                       () => $"{rocket.fuelAmount:0} kg",
                       d => rocket.fuelAmount = Step(rocket.fuelAmount, d, 50f, 0f, 1e7f)));
        list.Add(Value("BurnRate", 0, r++, "Burn rate", "Fuel burned per second. Thrust = burn rate x exhaust velocity.",
                       () => $"{rocket.fuelConsumption:0.0} kg/s",
                       d => rocket.fuelConsumption = Step(rocket.fuelConsumption, d, 0.5f, 0f, 1e5f)));
        list.Add(Value("ExhaustVelocity", 0, r++, "Exhaust vel", "Exhaust gas speed. About 2500-3500 m/s for chemical rockets.",
                       () => $"{rocket.exhaustVelocity:0} m/s",
                       d => rocket.exhaustVelocity = Step(rocket.exhaustVelocity, d, 100f, 0f, 1e5f)));

        list.Add(Value("WindSpeed", 1, e++, "Speed", "Mean wind speed at the reference height near the ground. 0 = calm.",
                       () => $"{environment.wind.referenceSpeed:0.0} m/s",
                       d => environment.wind.referenceSpeed = Step(environment.wind.referenceSpeed, d, 1f, 0f, 200f)));
        list.Add(Value("WindDirection", 1, e++, "Direction", "Direction the wind blows toward. 0 = +Z (N), 90 = +X (E).",
                       () => $"{environment.wind.directionDegrees:0} deg",
                       d => environment.wind.directionDegrees = Mathf.Repeat(Mathf.Round(environment.wind.directionDegrees + d * 15f), 360f)));
        list.Add(new Row
        {
            key = "Turbulence", group = 1, slot = e++, kind = RowKind.Toggle, label = "Turbulence",
            help = () => "Random gusts on top of the mean wind.",
            value = () => environment.wind.enableTurbulence ? "ON" : "OFF",
            adjust = _ => environment.wind.enableTurbulence = !environment.wind.enableTurbulence,
        });
        list.Add(Value("GustScale", 1, e++, "Gust scale", "Multiplies gust strength. Only used with turbulence on.",
                       () => $"{environment.wind.intensityScale:0.0}x",
                       d => environment.wind.intensityScale = Step(environment.wind.intensityScale, d, 0.1f, 0f, 100f)));

        list.Add(new Row
        {
            key = "Launch", group = 2, slot = 0, kind = RowKind.Action, label = "LAUNCH", press = Launch,
            help = () => string.IsNullOrEmpty(pendingScene) ? "Load the scene with these settings." : $"Load {pendingScene} with these settings.",
        });
        list.Add(new Row
        {
            key = "Back", group = 2, slot = 1, kind = RowKind.Action, label = "BACK", press = Back,
            help = () => "Return to scene select. Your settings are kept.",
        });
        return list;
    }

    static Row Value(string key, int group, int slot, string label, string help, Func<string> value, Action<int> adjust)
        => new Row { key = key, group = group, slot = slot, kind = RowKind.Value, label = label, help = () => help, value = value, adjust = adjust };

    // Moves value by direction * step, snapped to the step so repeated presses don't drift.
    static float Step(float value, int direction, float step, float min, float max)
        => Mathf.Clamp(Mathf.Round((value + direction * step) / step) * step, min, max);

    string RocketSummaryText()
    {
        float thrust = rocket.fuelConsumption * rocket.exhaustVelocity;                       // N
        float weight = (rocket.dryMass + rocket.fuelAmount) * 9.81f;                           // N at liftoff
        float thrustToWeight = weight > 0f ? thrust / weight : 0f;
        string burnTime = rocket.fuelConsumption > 0f ? $"{rocket.fuelAmount / rocket.fuelConsumption:0} s" : "--";
        string tw = $"T/W {thrustToWeight:0.00}";
        if (thrustToWeight < 1f) tw = $"<color=#{Hex(accentColor)}>{tw}  NO LIFTOFF</color>";
        return $"THRUST {thrust / 1000f:0.0} kN  //  BURN {burnTime}  //  {tw}";
    }

    string WindSummaryText()
    {
        WindData wind = environment.wind;
        string mean = wind.referenceSpeed <= 0f
            ? "CALM"
            : $"TOWARD {Compass(wind.directionDegrees)} AT {wind.referenceSpeed:0.0} m/s";
        string gusts = wind.enableTurbulence ? $"GUSTS x{wind.intensityScale:0.0}" : "NO GUSTS";
        return $"{mean}  //  {gusts}";
    }

    static string Compass(float degrees)
    {
        string[] points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        return points[Mathf.RoundToInt(Mathf.Repeat(degrees, 360f) / 45f) % 8];
    }

    static string Hex(Color color) => ColorUtility.ToHtmlStringRGBA(color);

    // ---------------- Layout ----------------
    // Canvas units from the screen centre (1920x1080 reference), lined up with the main menu: its text starts at
    // x = -877, its amber accent bar is at x = -917, and the header/footer rules sit at y = +/-378.

    const float ContentLeft = -877f, ContentRight = 877f, AccentX = -917f, AccentHeight = 600f;
    const float SceneLabelY = 262f;
    const float PanelTop = 215f, PanelHeight = 400f, PanelGap = 40f, PanelPad = 28f, BracketLength = 18f;
    const float RowStartY = -110f, RowSpacing = 56f, RowHeight = 48f, RowFontSize = 28f;
    const float HelpY = -228f;
    const float ActionY = -292f, ActionSpacing = 300f, ActionWidth = 260f, ActionFontSize = 30f;
    static readonly Vector2 HintPosition = new Vector2(961f, -426f);   // where the menu's FooterRight sits

    static readonly Vector2 Centre = new Vector2(0.5f, 0.5f);
    static readonly Vector2 TopLeft = new Vector2(0f, 1f);
    static readonly Vector2 MiddleLeft = new Vector2(0f, 0.5f);
    static readonly Vector2 MiddleRight = new Vector2(1f, 0.5f);

    Dictionary<string, Transform> named;
    List<string> createdNames;
    TMP_Text fontSource;
    bool layoutFailed;

    // Finds or creates every object of the data screen under dataRoot, then binds the rows to them.
    // Objects that already exist (matched by name anywhere under dataRoot) are left exactly as they are.
    bool BuildLayout(out List<string> created)
    {
        named = new Dictionary<string, Transform>();
        foreach (Transform child in dataRoot.GetComponentsInChildren<Transform>(true))
            if (child != dataRoot && !named.ContainsKey(child.name)) named[child.name] = child;
        created = createdNames = new List<string>();
        fontSource = null;
        layoutFailed = false;

        float contentWidth = ContentRight - ContentLeft;
        float panelWidth = (contentWidth - PanelGap) * 0.5f;

        Bar("DataAccent", dataRoot, Centre, MiddleLeft, new Vector2(AccentX, 0f), new Vector2(3f, AccentHeight), Fade(accentColor, 0.85f));
        sceneLabel = Label("SceneLabel", dataRoot, Centre, MiddleLeft, new Vector2(ContentLeft, SceneLabelY),
                           new Vector2(contentWidth, 32f), 22f, accentColor, TextAlignmentOptions.Left, "// CONFIGURE MISSION");

        RectTransform rocketPanel = Panel("Rocket", ContentLeft, panelWidth, "ROCKET", "// MASS + PROPULSION");
        RectTransform windPanel = Panel("Environment", ContentLeft + panelWidth + PanelGap, panelWidth, "ENVIRONMENT", "// WIND");

        Vector2 summarySize = new Vector2(panelWidth - 2f * PanelPad, 28f);
        rocketSummary = Label("RocketSummary", rocketPanel, TopLeft, MiddleLeft, new Vector2(PanelPad, -(PanelHeight - 36f)),
                              summarySize, 18f, secondaryColor, TextAlignmentOptions.Left, "");
        windSummary = Label("WindSummary", windPanel, TopLeft, MiddleLeft, new Vector2(PanelPad, -(PanelHeight - 36f)),
                            summarySize, 18f, secondaryColor, TextAlignmentOptions.Left, "");

        helpLine = Label("HelpLine", dataRoot, Centre, MiddleLeft, new Vector2(ContentLeft, HelpY), new Vector2(contentWidth, 30f),
                         20f, secondaryColor, TextAlignmentOptions.Left, "");
        Label("ControlsHint", dataRoot, Centre, new Vector2(1f, 0f), HintPosition, new Vector2(1400f, 32f),
              20f, secondaryColor, TextAlignmentOptions.Right, ControlsText);

        foreach (Row row in rows)
        {
            Transform parent;
            Vector2 anchor, position, size;
            float fontSize;
            if (row.group == 2)
            {
                parent = dataRoot;
                anchor = Centre;
                position = new Vector2(ContentLeft + row.slot * ActionSpacing, ActionY);
                size = new Vector2(ActionWidth, RowHeight);
                fontSize = ActionFontSize;
            }
            else
            {
                parent = row.group == 0 ? rocketPanel : windPanel;
                anchor = TopLeft;
                position = new Vector2(PanelPad, RowStartY - row.slot * RowSpacing);
                size = new Vector2(panelWidth - 2f * PanelPad, RowHeight);
                fontSize = RowFontSize;
            }

            // The highlight is created first so it draws behind the text.
            row.highlight = Bar(row.key + "_Highlight", parent, anchor, MiddleLeft, position + new Vector2(-12f, 0f),
                                size + new Vector2(24f, 0f), Fade(accentColor, 0.08f));
            row.text = Label(row.key, parent, anchor, MiddleLeft, position, size, fontSize, brightColor, TextAlignmentOptions.Left, "");
        }

        named = null;
        return !layoutFailed;
    }

    RectTransform Panel(string prefix, float x, float width, string title, string subtitle)
    {
        RectTransform panel = Box(prefix + "Panel", dataRoot, Centre, TopLeft, new Vector2(x, PanelTop), new Vector2(width, PanelHeight));
        if (panel == null) return null;

        Fill(prefix + "_Background", panel, Fade(brightColor, 0.03f));
        Bracket(prefix + "_CornerTL", panel, new Vector2(0f, 1f));
        Bracket(prefix + "_CornerTR", panel, new Vector2(1f, 1f));
        Bracket(prefix + "_CornerBL", panel, new Vector2(0f, 0f));
        Bracket(prefix + "_CornerBR", panel, new Vector2(1f, 0f));
        Bar(prefix + "_Tab", panel, TopLeft, TopLeft, new Vector2(PanelPad, 0f), new Vector2(56f, 3f), accentColor);

        float inner = width - 2f * PanelPad;
        Label(prefix + "_Title", panel, TopLeft, MiddleLeft, new Vector2(PanelPad, -38f), new Vector2(inner, 40f),
              30f, brightColor, TextAlignmentOptions.Left, title);
        Label(prefix + "_Subtitle", panel, TopLeft, MiddleRight, new Vector2(width - PanelPad, -38f), new Vector2(inner, 30f),
              18f, secondaryColor, TextAlignmentOptions.Right, subtitle);
        Bar(prefix + "_Divider", panel, TopLeft, TopLeft, new Vector2(PanelPad, -70f), new Vector2(inner, 1f), Fade(brightColor, 0.15f));
        Bar(prefix + "_SummaryDivider", panel, TopLeft, TopLeft, new Vector2(PanelPad, -(PanelHeight - 66f)), new Vector2(inner, 1f),
            Fade(brightColor, 0.15f));
        return panel;
    }

    // An L-shaped corner mark like the main frame's, at one corner of the panel.
    void Bracket(string name, RectTransform panel, Vector2 corner)
    {
        Color color = Fade(brightColor, 0.35f);
        Bar(name + "_H", panel, corner, corner, Vector2.zero, new Vector2(BracketLength, 2f), color);
        Bar(name + "_V", panel, corner, corner, Vector2.zero, new Vector2(2f, BracketLength), color);
    }

    RectTransform Box(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        if (named.TryGetValue(name, out Transform found)) return found as RectTransform;
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Place(rect, anchor, pivot, position, size);
        Created(rect.gameObject);
        return rect;
    }

    Image Bar(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color color)
    {
        if (named.TryGetValue(name, out Transform found)) return found.GetComponent<Image>();
        if (parent == null) { layoutFailed = true; return null; }
        var image = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        Place(image.rectTransform, anchor, pivot, position, size);
        image.color = color;
        image.raycastTarget = false;
        Created(image.gameObject);
        return image;
    }

    // An image that fills its parent.
    void Fill(string name, RectTransform parent, Color color)
    {
        Image image = Bar(name, parent, Vector2.zero, Centre, Vector2.zero, Vector2.zero, color);
        if (image == null || !createdNames.Contains(name)) return;
        image.rectTransform.anchorMin = Vector2.zero;
        image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
    }

    TMP_Text Label(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size,
                   float fontSize, Color color, TextAlignmentOptions alignment, string text)
    {
        if (named.TryGetValue(name, out Transform found)) return found.GetComponent<TMP_Text>();
        if (parent == null || !ResolveFont()) { layoutFailed = true; return null; }

        TMP_Text label = Instantiate(fontSource, parent);   // copies the menu's font and material
        label.name = name;
        label.gameObject.SetActive(true);
        Place(label.rectTransform, anchor, pivot, position, size);
        label.enableAutoSizing = false;
        label.fontSize = fontSize;
        label.color = color;
        label.alignment = alignment;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.raycastTarget = false;
        label.text = text;
        Created(label.gameObject);
        return label;
    }

    static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    static Color Fade(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

    void Created(GameObject created)
    {
        createdNames.Add(created.name);
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(created, "Build Data UI");
#endif
    }

    bool ResolveFont()
    {
        if (fontSource != null) return true;
        if (fontTemplate != null) { fontSource = fontTemplate; return true; }

        MainMenuManager source = menu != null ? menu : FindMenu();
        if (source != null && source.optionLines != null && source.optionLines.Length > 0) fontSource = source.optionLines[0];
        if (fontSource != null) return true;

        Debug.LogWarning("DataManager needs a Font Template (or a main menu option line) to copy for the data screen text.", this);
        return false;
    }

    // The main menu whose option line provides the font. GameManager.Instance only exists in play mode.
    static MainMenuManager FindMenu()
    {
        GameManager manager = GameManager.Instance != null ? GameManager.Instance : FindAnyObjectByType<GameManager>();
        if (manager != null && manager.mainMenuManager != null) return manager.mainMenuManager;

        foreach (MainMenuManager candidate in FindObjectsByType<MainMenuManager>(FindObjectsInactive.Include))
            if (candidate.optionLines != null && candidate.optionLines.Length > 0) return candidate;
        return null;
    }

    // ---------------- Input ----------------

    // Rows are stored rocket first, then environment, then actions, which is also the Up/Down order.
    void Update()
    {
        if (!isOpen || Time.frameCount == openedFrame) return;
        UpdateBlink();
        HandleKeyboard();
        if (isOpen) HandleMouse();
    }

    void UpdateBlink()
    {
        float period = menu != null ? menu.blinkPeriod : 1f;
        bool visible = period <= 0f || Mathf.Repeat(Time.unscaledTime, period) < period * 0.7f;
        if (visible == cursorVisible) return;
        cursorVisible = visible;
        Refresh();
    }

    void HandleKeyboard()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        int big = keyboard.shiftKey.isPressed ? 10 : 1;
        if (keyboard.upArrowKey.wasPressedThisFrame) Move(-1);
        else if (keyboard.downArrowKey.wasPressedThisFrame) Move(1);
        else if (keyboard.rightArrowKey.wasPressedThisFrame) Adjust(selected, big);
        else if (keyboard.leftArrowKey.wasPressedThisFrame) Adjust(selected, -big);
        else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame
              || keyboard.spaceKey.wasPressedThisFrame) Press(selected);
        else if (keyboard.escapeKey.wasPressedThisFrame) Back();
    }

    void HandleMouse()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        Vector2 position = mouse.position.ReadValue();
        // Hover only selects when the mouse moves, so a pointer resting over a row doesn't undo Up/Down presses.
        bool moved = position != lastMousePosition;
        lastMousePosition = position;
        bool click = mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame;

        float scroll = mouse.scroll.ReadValue().y;
        if (scroll != 0f) Move(scroll > 0f ? -1 : 1);

        for (int i = 0; i < rows.Count; i++)
        {
            TMP_Text line = rows[i].text;
            if (line == null || !RectTransformUtility.RectangleContainsScreenPoint(line.rectTransform, position, null)) continue;

            if (selected != i && (moved || click)) Select(i);
            if (mouse.leftButton.wasPressedThisFrame) { if (rows[i].kind == RowKind.Action) Press(i); else Adjust(i, 1); }
            else if (mouse.rightButton.wasPressedThisFrame) Adjust(i, -1);
            return;
        }
    }

    void Select(int index)
    {
        selected = index;
        cursorVisible = true;
        Refresh();
    }

    void Move(int direction) => Select((selected + direction + rows.Count) % rows.Count);

    void Adjust(int index, int direction)
    {
        Row row = rows[index];
        if (row.kind == RowKind.Action)
        {
            Move(Math.Sign(direction));   // Left/Right steps between LAUNCH and BACK
            return;
        }
        row.adjust(direction);
        Select(index);
    }

    // Enter: presses a button, flips a toggle, or on a value jumps to LAUNCH.
    void Press(int index)
    {
        Row row = rows[index];
        if (row.kind == RowKind.Action) row.press();
        else if (row.kind == RowKind.Toggle) Adjust(index, 1);
        else Select(rows.FindIndex(r => r.key == "Launch"));
    }

    void Launch()
    {
        string sceneName = pendingScene;
        isOpen = false;   // stop reading input while the scene loads
        if (launch == null || !launch())
        {
            isOpen = true;   // the load failed (the menu logged why); stay on this screen
            pendingScene = sceneName;
            Refresh();
        }
    }

    void Back()
    {
        pendingScene = null;
        Close();
        back?.Invoke();
    }

    // ---------------- Drawing ----------------

    // Redraws every row, the summaries and the help line from the current data and selection.
    void Refresh()
    {
        string accent = Hex(accentColor);
        string secondary = Hex(secondaryColor);
        string bracketOpen = $"<color=#{accent}><noparse><</noparse></color>";
        string bracketClose = $"<color=#{accent}><noparse>></noparse></color>";

        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            bool isSelected = i == selected;
            if (row.highlight != null) row.highlight.enabled = isSelected;
            if (row.text == null) continue;

            string cursor = isSelected && cursorVisible ? $"<color=#{accent}>></color> " : NoCursor;
            string body;
            if (row.kind == RowKind.Action)
            {
                body = row.key == "Launch" ? $"<color=#{accent}>{row.label}</color>" : row.label;
            }
            else
            {
                string label = isSelected ? row.label : $"<color=#{secondary}>{row.label}</color>";
                string value = isSelected ? $"{bracketOpen} {row.value()} {bracketClose}" : $"  {row.value()}";
                body = $"{label}<pos=55%>{value}";
            }

            row.text.text = Indent + cursor + body;
            row.text.color = isSelected ? selectedColor : brightColor;
        }

        if (sceneLabel != null)
            sceneLabel.text = string.IsNullOrEmpty(pendingScene)
                ? "// CONFIGURE MISSION"
                : $"// CONFIGURE MISSION  //  {pendingScene.ToUpperInvariant()}";
        if (rocketSummary != null) rocketSummary.text = RocketSummaryText();
        if (windSummary != null) windSummary.text = WindSummaryText();
        if (helpLine != null)
            helpLine.text = selected >= 0 && selected < rows.Count && rows[selected].help != null ? rows[selected].help() : string.Empty;
    }

    // ---------------- Editor ----------------

#if UNITY_EDITOR
    [ContextMenu("Rebuild Data UI (replace all)")]
    void RebuildDataUI() => BuildInEditor(true);

    [ContextMenu("Build Data UI (add missing)")]
    void BuildDataUI() => BuildInEditor(false);

    void BuildInEditor(bool replace)
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("Build Data UI only works in edit mode; stop playing first.", this);
            return;
        }
        if (dataRoot == null)
        {
            Debug.LogWarning("Assign Data Root (the 'Data' object under the canvas) before building the data UI.", this);
            return;
        }

        if (replace && dataRoot.childCount > 0)
        {
            if (!UnityEditor.EditorUtility.DisplayDialog("Rebuild Data UI",
                    $"Delete the {dataRoot.childCount} objects under '{dataRoot.name}' and build the data screen again?",
                    "Rebuild", "Cancel"))
                return;
            for (int i = dataRoot.childCount - 1; i >= 0; i--)
                UnityEditor.Undo.DestroyObjectImmediate(dataRoot.GetChild(i).gameObject);
        }

        menu = FindMenu();
        rows.AddRange(DefineRows());
        try
        {
            if (!BuildLayout(out List<string> created)) return;

            if (hideWhileOpen == null || hideWhileOpen.Length == 0)
            {
                UnityEditor.Undo.RecordObject(this, "Build Data UI");
                hideWhileOpen = FindMenuDecorations();
                UnityEditor.EditorUtility.SetDirty(this);
            }

            // Fill in the text as it looks with nothing selected, so the layout can be judged in the editor.
            var drawn = new List<UnityEngine.Object> { sceneLabel, helpLine, rocketSummary, windSummary };
            foreach (Row row in rows) { drawn.Add(row.text); drawn.Add(row.highlight); }
            drawn.RemoveAll(o => o == null);
            UnityEditor.Undo.RecordObjects(drawn.ToArray(), "Build Data UI");
            selected = -1;
            cursorVisible = false;
            Refresh();
            foreach (UnityEngine.Object o in drawn) UnityEditor.EditorUtility.SetDirty(o);

            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(dataRoot.gameObject.scene);
            Debug.Log(created.Count > 0
                ? $"Build Data UI: added {created.Count} objects under '{dataRoot.name}'. Arrange them as you like and save the scene."
                : "Build Data UI: everything already exists; nothing added. Use Rebuild Data UI to start over.", this);
        }
        finally
        {
            rows.Clear();   // the runtime list is rebuilt when the screen opens
            menu = null;
            sceneLabel = helpLine = rocketSummary = windSummary = null;
            fontSource = null;
        }
    }

    // The main menu's own label, accent bar and controls footer, which the data screen replaces while it is open.
    GameObject[] FindMenuDecorations()
    {
        Canvas canvas = dataRoot.GetComponentInParent<Canvas>(true);
        if (canvas == null) return new GameObject[0];

        var names = new HashSet<string> { "MenuLabel", "MenuAccent", "FooterRight" };
        var found = new List<GameObject>();
        foreach (Transform child in canvas.rootCanvas.GetComponentsInChildren<Transform>(true))
            if (names.Contains(child.name) && !child.IsChildOf(dataRoot)) found.Add(child.gameObject);
        return found.ToArray();
    }
#endif
}
