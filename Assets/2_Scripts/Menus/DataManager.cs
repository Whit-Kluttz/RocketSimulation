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
    [Tooltip("Wind table by altitude. Empty = no profile: Speed and Direction below are used instead (power-law wind).")]
    public WindProfile profile;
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
/// This object survives the scene load (DontDestroyOnLoad) and only stores the data. In the simulation scene,
/// SimulationManager.LoadMenuData (called from its Awake) reads it through DataManager.Instance and applies it.
/// </summary>
public partial class DataManager : MonoBehaviour
{
    [AutoStaticsCleanup] public static DataManager Instance { get; private set; }

    [Header("Data")]
    public RocketData rocket = new RocketData();
    public EnvironmentData environment = new EnvironmentData();

    [Header("Wind")]
    [Tooltip("Wind profiles the menu can pick from, in order. Right-click DataManager > Find Wind Profiles to fill this with every WindProfile in the project.")]
    public WindProfile[] windProfiles = new WindProfile[0];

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
    TMP_Text sceneLabel, helpLine, rocketSummary, windSummary, windTable;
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
        FitToScreen();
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
               $"  profile          {(wind.profile != null ? wind.profile.name : "none (speed + direction)")}\n" +
               $"  speed            {wind.referenceSpeed} m/s\n" +
               $"  direction        {wind.directionDegrees} deg\n" +
               $"  turbulence       {(wind.enableTurbulence ? "on" : "off")}\n" +
               $"  gust scale       {wind.intensityScale}x";
    }

    // Runs after the new scene's Awake/OnEnable: the screen is gone, and SimulationManager has already pulled the data.
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (pendingScene == null || scene.name != pendingScene) return;
        pendingScene = null;
        isOpen = false;
        rows.Clear();   // the screen was part of the menu scene and is gone now
        sceneLabel = helpLine = rocketSummary = windSummary = windTable = null;

        SimulationManager sim = SimulationManager.Instance;
        if (sim == null)
            Debug.LogWarning($"DataManager: scene '{scene.name}' has no SimulationManager, so the menu data was not used.", this);
        // Otherwise SimulationManager already loaded the data in its Awake (SimulationManager.LoadMenuData).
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

        list.Add(Value("WindProfile", 1, e++, "Profile", "Wind table by altitude: speed and direction come from its rows (shown below). CUSTOM = set them yourself.",
                       () => environment.wind.profile != null ? environment.wind.profile.name.ToUpperInvariant() : "CUSTOM",
                       d => environment.wind.profile = NextProfile(environment.wind.profile, Math.Sign(d))));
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
        list.Add(Value("WindSpeed", 1, e++, "Speed", "Mean wind speed at the reference height near the ground. 0 = calm.",
                       () => $"{environment.wind.referenceSpeed:0.0} m/s",
                       d => environment.wind.referenceSpeed = Step(environment.wind.referenceSpeed, d, 1f, 0f, 200f)));
        list.Add(Value("WindDirection", 1, e++, "Direction", "Direction the wind blows toward. 0 = +Z (N), 90 = +X (E).",
                       () => $"{environment.wind.directionDegrees:0} deg",
                       d => environment.wind.directionDegrees = Mathf.Repeat(Mathf.Round(environment.wind.directionDegrees + d * 15f), 360f)));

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

    // Steps through CUSTOM (no profile) and then each entry of windProfiles, wrapping around.
    WindProfile NextProfile(WindProfile current, int direction)
    {
        int count = windProfiles != null ? windProfiles.Length : 0;
        if (count == 0 || direction == 0) return current;
        int index = Array.IndexOf(windProfiles, current);           // -1 = CUSTOM
        int next = (index + 1 + direction + count + 1) % (count + 1) - 1;
        return next < 0 ? null : windProfiles[next];
    }

    // Speed and Direction only apply without a profile. With one picked they are hidden (and skipped by Up/Down),
    // and the profile's own table is shown in their place.
    bool IsShown(Row row)
        => environment.wind.profile == null || (row.key != "WindSpeed" && row.key != "WindDirection");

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
        string mean = wind.profile != null ? ProfileSummary(wind.profile)
            : wind.referenceSpeed <= 0f ? "CALM"
            : $"TOWARD {Compass(wind.directionDegrees)} AT {wind.referenceSpeed:0.0} m/s";
        string gusts = wind.enableTurbulence ? $"GUSTS x{wind.intensityScale:0.0}" : "NO GUSTS";
        return $"{mean}  //  {gusts}";
    }

    static string ProfileSummary(WindProfile profile)
    {
        if (profile.rows == null || profile.rows.Count == 0) return $"PROFILE {profile.name.ToUpperInvariant()} (EMPTY)";
        float min = float.MaxValue, max = float.MinValue;
        foreach (WindProfile.Row row in profile.rows) { min = Mathf.Min(min, row.speed); max = Mathf.Max(max, row.speed); }
        return $"PROFILE {profile.name.ToUpperInvariant()}  //  {min:0.0}-{max:0.0} m/s";
    }

    // The picked profile's rows, lowest altitude first, read-only. Empty when no profile is picked.
    string WindTableText()
    {
        WindProfile profile = environment.wind.profile;
        if (profile == null) return string.Empty;

        string secondary = Hex(secondaryColor);
        var sorted = profile.rows != null ? new List<WindProfile.Row>(profile.rows) : new List<WindProfile.Row>();
        sorted.Sort((a, b) => a.altitude.CompareTo(b.altitude));

        var text = new System.Text.StringBuilder();
        text.Append($"<color=#{secondary}>ALTITUDE<pos=34%>SPEED<pos=64%>DIRECTION</color>");
        if (sorted.Count == 0) text.Append($"\n<color=#{secondary}>NO ROWS IN THIS PROFILE</color>");
        for (int i = 0; i < sorted.Count && i < TableRows; i++)
        {
            WindProfile.Row row = sorted[i];
            text.Append($"\n{row.altitude:0} m<pos=34%>{row.speed:0.0} m/s<pos=64%>{row.directionDegrees:0} deg {Compass(row.directionDegrees)}");
        }
        if (sorted.Count > TableRows) text.Append($"\n<color=#{secondary}>+{sorted.Count - TableRows} MORE (BLENDED BY ALTITUDE)</color>");
        return text.ToString();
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

    const float ContentLeft = -877f, ContentRight = 877f, AccentX = -917f, AccentY = -25f, AccentHeight = 680f;
    const float SceneLabelY = 290f;
    const float PanelTop = 245f, PanelHeight = 475f, PanelGap = 96f, PanelPad = 28f, BracketLength = 18f;
    const float RowStartY = -110f, RowSpacing = 50f, RowHeight = 44f, RowFontSize = 28f;
    const float HelpY = -262f;
    const float TableIndent = 60f, TableTopY = -238f, TableFontSize = 20f;   // wind profile table, in the WIND panel
    const int TableRows = 5;
    // Centre divider between the panels: a sun icon 15% of the screen height (1080) above centre, with a line above and
    // below it that stops short of the icon. The line runs the full height of the panels.
    const float SunY = 0.15f * 1080f, SunSize = 56f, SunGap = 12f, CentreLineWidth = 2f;
    const string SunSpritePath = "Assets/4_Visuals/UI/DataSun.png";
    const float ActionY = -322f, ActionSpacing = 300f, ActionWidth = 260f, ActionFontSize = 30f;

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

        Bar("DataAccent", dataRoot, Centre, MiddleLeft, new Vector2(AccentX, AccentY), new Vector2(3f, AccentHeight), Fade(accentColor, 0.85f));
        sceneLabel = Label("SceneLabel", dataRoot, Centre, MiddleLeft, new Vector2(ContentLeft, SceneLabelY),
                           new Vector2(contentWidth, 32f), 22f, accentColor, TextAlignmentOptions.Left, "// CONFIGURE MISSION");

        RectTransform rocketPanel = Panel("Rocket", ContentLeft, panelWidth, "ROCKET", "// MASS + PROPULSION");
        RectTransform windPanel = Panel("Environment", ContentLeft + panelWidth + PanelGap, panelWidth, "ENVIRONMENT", "// WIND");
        CentreDivider(ContentLeft + panelWidth + PanelGap * 0.5f);

        Vector2 summarySize = new Vector2(panelWidth - 2f * PanelPad, 28f);
        rocketSummary = Label("RocketSummary", rocketPanel, TopLeft, MiddleLeft, new Vector2(PanelPad, -(PanelHeight - 36f)),
                              summarySize, 18f, secondaryColor, TextAlignmentOptions.Left, "");
        windSummary = Label("WindSummary", windPanel, TopLeft, MiddleLeft, new Vector2(PanelPad, -(PanelHeight - 36f)),
                            summarySize, 18f, secondaryColor, TextAlignmentOptions.Left, "");

        windTable = Label("WindTable", windPanel, TopLeft, TopLeft, new Vector2(PanelPad + TableIndent, TableTopY),
                          new Vector2(panelWidth - 2f * PanelPad - TableIndent, 180f), TableFontSize, brightColor,
                          TextAlignmentOptions.TopLeft, "");

        helpLine = Label("HelpLine", dataRoot, Centre, MiddleLeft, new Vector2(ContentLeft, HelpY), new Vector2(contentWidth, 30f),
                         20f, secondaryColor, TextAlignmentOptions.Left, "");
        // Pinned to the screen's bottom-right corner, in the menu's FooterRight spot (see PinBorderToScreenEdges).
        Label("ControlsHint", dataRoot, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-BorderTextInsetX, BorderTextInsetY),
              new Vector2(1400f, 32f),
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

    void CentreDivider(float x)
    {
        float lineTop = PanelTop, lineBottom = PanelTop - PanelHeight;
        float aboveSun = SunY + SunSize * 0.5f + SunGap, belowSun = SunY - SunSize * 0.5f - SunGap;
        Color line = Fade(brightColor, 0.35f);
        Vector2 topCentre = new Vector2(0.5f, 1f);

        Bar("CentreLine_Top", dataRoot, Centre, topCentre, new Vector2(x, lineTop), new Vector2(CentreLineWidth, lineTop - aboveSun), line);
        Bar("CentreLine_Bottom", dataRoot, Centre, topCentre, new Vector2(x, belowSun), new Vector2(CentreLineWidth, belowSun - lineBottom), line);

        Image sun = Bar("CentreSun", dataRoot, Centre, Centre, new Vector2(x, SunY), new Vector2(SunSize, SunSize), Fade(brightColor, 0.85f));
        if (sun != null && sun.sprite == null)
        {
            sun.sprite = SunSprite();
            sun.preserveAspect = true;
        }
    }

    // The sun icon: a ring with eight rays, in white so the Image color tints it. In the editor it is saved as a PNG
    // (so the scene can reference it); at runtime, if that's missing, it is drawn in memory instead.
    [AutoStaticsCleanup] static Sprite runtimeSun;

    Sprite SunSprite()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            var saved = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(SunSpritePath);
            if (saved != null) return saved;

            string folder = System.IO.Path.GetDirectoryName(SunSpritePath);
            System.IO.Directory.CreateDirectory(folder);
            Texture2D drawn = DrawSun(128);
            System.IO.File.WriteAllBytes(SunSpritePath, drawn.EncodeToPNG());
            DestroyImmediate(drawn);
            UnityEditor.AssetDatabase.ImportAsset(SunSpritePath);

            var importer = (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(SunSpritePath);
            importer.textureType = UnityEditor.TextureImporterType.Sprite;
            importer.spriteImportMode = UnityEditor.SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(SunSpritePath);
        }
#endif
        if (runtimeSun == null)
        {
            Texture2D texture = DrawSun(128);
            runtimeSun = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
        }
        return runtimeSun;
    }

    static Texture2D DrawSun(int size)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "DataSun", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
        };
        var pixels = new Color32[size * size];
        float half = size * 0.5f, edge = 1.5f / half;   // anti-aliasing width, in the -1..1 space below
        const float ringRadius = 0.32f, ringHalfWidth = 0.055f;
        const float rayStart = 0.52f, rayEnd = 0.92f, rayHalfWidth = 0.05f, rayStep = Mathf.PI / 4f;

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + 0.5f - half) / half, v = (y + 0.5f - half) / half;   // -1..1
            float radius = Mathf.Sqrt(u * u + v * v);
            float ring = Mathf.Clamp01(0.5f - (Mathf.Abs(radius - ringRadius) - ringHalfWidth) / edge);

            float angle = Mathf.Atan2(v, u);
            float offset = angle - Mathf.Round(angle / rayStep) * rayStep;   // angle to the nearest of the 8 rays
            float across = radius * Mathf.Abs(Mathf.Sin(offset)), along = radius * Mathf.Cos(offset);
            float ray = Mathf.Clamp01(0.5f - (across - rayHalfWidth) / edge)
                      * Mathf.Clamp01(0.5f - (rayStart - along) / edge)
                      * Mathf.Clamp01(0.5f - (along - rayEnd) / edge);

            byte alpha = (byte)Mathf.RoundToInt(Mathf.Max(ring, ray) * 255f);
            pixels[y * size + x] = new Color32(255, 255, 255, alpha);
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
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
            if (line == null || !IsShown(rows[i]) || !Utils.IsPointerOver(line, position)) continue;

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

    void Move(int direction)
    {
        int next = selected;
        for (int n = 0; n < rows.Count; n++)
        {
            next = (next + direction + rows.Count) % rows.Count;
            if (IsShown(rows[next])) break;
        }
        Select(next);
    }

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
            bool shown = IsShown(row);
            bool isSelected = i == selected && shown;
            if (row.highlight != null) row.highlight.enabled = isSelected;
            if (row.text == null) continue;
            if (!shown)
            {
                row.text.text = string.Empty;   // the wind profile table is drawn in this space instead
                continue;
            }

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
        if (windTable != null) windTable.text = WindTableText();
        if (helpLine != null)
            helpLine.text = selected >= 0 && selected < rows.Count && rows[selected].help != null ? rows[selected].help() : string.Empty;
    }

    // ---------------- Screen fit ----------------

    const string FrameName = "UIFrame";
    const string BackgroundName = "Background";
    static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

    // Distance of the border pieces from the screen edges, in canvas units (1080 = screen height at 16:9).
    const float BorderCornerInset = 32f;                           // corner brackets
    const float BorderTextInsetX = 64f, BorderTextInsetY = 56f;    // header / footer text and the data screen's hint
    const float BorderRuleInsetX = 64f, BorderRuleInsetY = 104f;   // header / footer rule lines

    /// <summary>
    /// Makes the main menu fill the window at any size and shape:
    /// - the Canvas Scaler scales with screen size from 1920x1080 (Expand), so at 16:9 the menu is exactly as designed
    ///   and on other shapes the canvas gets wider or taller rather than cutting anything off;
    /// - UIFrame fills the whole canvas, and Background fills it too (FillBackground);
    /// - the border (corner brackets, header / footer text and rules) is pinned to the screen edges (PinBorderToScreenEdges);
    /// - the menu content (scene list, data screen) stays centred and full size.
    /// Safe to call again. Works with the canvas in Screen Space - Overlay or Screen Space - Camera.
    /// </summary>
    void FitToScreen()
    {
        Canvas canvas = dataRoot != null ? dataRoot.GetComponentInParent<Canvas>(true) : null;
        if (canvas == null) return;
        Transform root = canvas.rootCanvas.transform;
        bool undo = !Application.isPlaying;

        if (canvas.rootCanvas.TryGetComponent(out CanvasScaler scaler))
        {
            if (undo) RecordUndo(scaler);
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }

        var frame = root.Find(FrameName) as RectTransform;
        if (frame == null)
        {
            frame = new GameObject(FrameName, typeof(RectTransform)).GetComponent<RectTransform>();
            frame.SetParent(root, false);
#if UNITY_EDITOR
            if (undo) UnityEditor.Undo.RegisterCreatedObjectUndo(frame.gameObject, "Fit Menu To Screen");
#endif
        }
        else if (undo) RecordUndo(frame);
        Stretch(frame);
        frame.SetAsFirstSibling();
        RectTransform background = FillBackground(root);

        var children = new List<Transform>();
        foreach (Transform child in root) if (child != frame && child != background) children.Add(child);
        foreach (Transform child in children)   // in order, so the draw order is kept
        {
#if UNITY_EDITOR
            if (undo) { UnityEditor.Undo.SetTransformParent(child, frame, false, "Fit Menu To Screen"); continue; }
#endif
            child.SetParent(frame, false);
        }

        PinBorderToScreenEdges(frame);
    }

    /// <summary>
    /// Pins the main menu's border to the screen edges: Decoration (and its Corners group) is stretched over the whole
    /// screen, the corner brackets go to the screen corners, the header and footer text to the top and bottom corners,
    /// and the rule lines span the screen width, each BorderXInset in from the edge. The data screen's ControlsHint takes
    /// the FooterRight spot. Other pieces (MenuLabel, MenuAccent and the data screen) keep their place on the centred grid.
    /// </summary>
    void PinBorderToScreenEdges(RectTransform frame)
    {
        if (dataRoot != null && dataRoot.IsChildOf(frame))
        {
            StretchKeepingChildren(dataRoot);
            Pin(dataRoot.Find("ControlsHint"), new Vector2(1f, 0f), new Vector2(-BorderTextInsetX, BorderTextInsetY));
        }

        var decoration = frame.Find("Decoration") as RectTransform;
        if (decoration == null) return;
        StretchKeepingChildren(decoration);

        Pin(decoration.Find("HeaderLeft"), new Vector2(0f, 1f), new Vector2(BorderTextInsetX, -BorderTextInsetY));
        Pin(decoration.Find("StatusLine"), new Vector2(1f, 1f), new Vector2(-BorderTextInsetX, -BorderTextInsetY));
        Pin(decoration.Find("FooterLeft"), new Vector2(0f, 0f), new Vector2(BorderTextInsetX, BorderTextInsetY));
        Pin(decoration.Find("FooterRight"), new Vector2(1f, 0f), new Vector2(-BorderTextInsetX, BorderTextInsetY));
        PinRule(decoration.Find("HeaderRule"), 1f, -BorderRuleInsetY);
        PinRule(decoration.Find("FooterRule"), 0f, BorderRuleInsetY);

        var corners = decoration.Find("Corners") as RectTransform;
        if (corners == null) return;
        StretchKeepingChildren(corners);
        foreach (RectTransform bracket in corners)
        {
            // CornerTL_H, CornerBR_V, ...: the two letters after "Corner" say which screen corner it belongs to.
            int at = bracket.name.IndexOf("Corner", StringComparison.Ordinal);
            if (at < 0 || bracket.name.Length < at + 8) continue;
            string corner = bracket.name.Substring(at + 6, 2);
            var anchor = new Vector2(corner[1] == 'R' ? 1f : 0f, corner[0] == 'B' ? 0f : 1f);
            var inward = new Vector2(anchor.x > 0.5f ? -1f : 1f, anchor.y > 0.5f ? -1f : 1f);
            Pin(bracket, anchor, inward * BorderCornerInset);
        }
    }

    // Anchors a piece to a point of its (screen-filling) parent, e.g. (0,1) = top-left, with the pivot on the same
    // point, so position is the inset from that corner. Size is kept.
    static void Pin(Transform piece, Vector2 anchor, Vector2 position)
    {
        if (!(piece is RectTransform rect)) return;
        if (!Application.isPlaying) RecordUndo(rect);
        Vector2 size = rect.rect.size;
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }

    // A one-unit-high line across the screen width, BorderRuleInsetX in from each side, y from the top (1) or bottom (0).
    static void PinRule(Transform piece, float edge, float y)
    {
        if (!(piece is RectTransform rect)) return;
        if (!Application.isPlaying) RecordUndo(rect);
        float height = rect.rect.height;
        rect.anchorMin = new Vector2(0f, edge);
        rect.anchorMax = new Vector2(1f, edge);
        rect.pivot = new Vector2(0.5f, edge);
        rect.sizeDelta = new Vector2(-BorderRuleInsetX * 2f, height);
        rect.anchoredPosition = new Vector2(0f, y);
    }

    // Stretches a group over its parent without moving what's in it: children pinned to a point of the group (e.g. the
    // left edge of the old 100x100 box) are first re-anchored to its centre at the same spot. Stretched children and ones
    // already anchored to the centre are left alone. Running it again changes nothing.
    static void StretchKeepingChildren(RectTransform group)
    {
        if (!Application.isPlaying) RecordUndo(group);
        Vector2 groupSize = group.rect.size;
        Vector2 centre = new Vector2(0.5f, 0.5f);
        foreach (RectTransform child in group)
        {
            if (child.anchorMin != child.anchorMax || child.anchorMin == centre) continue;
            if (!Application.isPlaying) RecordUndo(child);
            Vector2 offsetFromCentre = Vector2.Scale(child.anchorMin - centre, groupSize);
            child.anchorMin = child.anchorMax = centre;
            child.anchoredPosition += offsetFromCentre;
        }
        Stretch(group);
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    /// <summary>
    /// Finds the menu's Background image (by name, anywhere under the canvas except the data screen) and makes it cover
    /// the whole canvas: moved directly under the canvas, drawn first, stretched to all four edges. So it fills the window
    /// at any shape, while the menu itself stays in the 16:9 UIFrame. Returns it, or null if there is none.
    /// </summary>
    RectTransform FillBackground(Transform canvasRoot)
    {
        RectTransform background = null;
        foreach (RectTransform rect in canvasRoot.GetComponentsInChildren<RectTransform>(true))
            if (rect.name == BackgroundName && (dataRoot == null || !rect.IsChildOf(dataRoot))) { background = rect; break; }
        if (background == null) return null;

        bool undo = !Application.isPlaying;
        if (background.parent != canvasRoot)
        {
#if UNITY_EDITOR
            if (undo) UnityEditor.Undo.SetTransformParent(background, canvasRoot, false, "Fit Menu To Screen");
            else
#endif
            background.SetParent(canvasRoot, false);
        }
        if (undo) RecordUndo(background);
        background.anchorMin = Vector2.zero;
        background.anchorMax = Vector2.one;
        background.pivot = new Vector2(0.5f, 0.5f);
        background.offsetMin = background.offsetMax = Vector2.zero;
        background.localScale = Vector3.one;
        background.SetAsFirstSibling();   // behind UIFrame
        return background;
    }

    static void RecordUndo(UnityEngine.Object target)
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(target, "Fit Menu To Screen");
#endif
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

        FitToScreen();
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
            var drawn = new List<UnityEngine.Object> { sceneLabel, helpLine, rocketSummary, windSummary, windTable };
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
            sceneLabel = helpLine = rocketSummary = windSummary = windTable = null;
            fontSource = null;
        }
    }

    [ContextMenu("Fit Menu To Screen")]
    void FitMenuToScreen()
    {
        FitToScreen();
        if (dataRoot != null) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(dataRoot.gameObject.scene);
    }

    [ContextMenu("Find Wind Profiles")]
    void FindWindProfiles()
    {
        var found = new List<WindProfile>();
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:WindProfile"))
        {
            var profile = UnityEditor.AssetDatabase.LoadAssetAtPath<WindProfile>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if (profile != null) found.Add(profile);
        }
        found.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

        UnityEditor.Undo.RecordObject(this, "Find Wind Profiles");
        windProfiles = found.ToArray();
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"DataManager: found {found.Count} wind profiles: {string.Join(", ", found.ConvertAll(p => p.name))}.", this);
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
