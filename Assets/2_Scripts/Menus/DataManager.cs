using System;
using System.Collections.Generic;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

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
/// After a scene is picked, MainMenuManager calls Open(): this builds a text screen under dataRoot with two separate
/// groups, ROCKET and ENVIRONMENT // WIND, plus LAUNCH and BACK.
/// Up/Down moves, Left/Right changes a value (hold Shift for 10x), Enter on LAUNCH loads the scene, Escape goes back.
/// With the mouse: hover to select, left click to increase or press, right click to decrease.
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
    [Tooltip("Optional. Text copied for each value row. Empty = the main menu's first option line.")]
    public TMP_Text rowTemplate;
    [Tooltip("Optional. Text copied for each group heading. Empty = the main menu's title line.")]
    public TMP_Text headingTemplate;
    [Tooltip("Vertical distance between rows, in canvas units.")]
    public float lineSpacing = 70f;
    [Tooltip("Horizontal distance from the ROCKET group to the ENVIRONMENT group, in canvas units.")]
    public float columnSpacing = 900f;

    const string Indent = "  ";
    const string NoCursor = "  ";
    const int LabelWidth = 14;   // the font is monospaced, so padding the labels lines the values up

    enum RowKind { Value, Toggle, Action }

    class Row
    {
        public RowKind kind;
        public string label;
        public Func<string> value;
        public Action<int> adjust;   // direction: +1 / -1, already multiplied by 10 when Shift is held
        public Action press;
        public TMP_Text text;
    }

    readonly List<Row> rows = new List<Row>();
    MainMenuManager menu;
    TMP_Text rowSourceUsed;
    Func<bool> launch;
    Action back;
    string pendingScene;
    bool isOpen;
    bool cursorVisible = true;
    int selected;
    int openedFrame = -1;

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

        if (rows.Count == 0 && !BuildUI()) return false;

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
        rows.Clear();   // the rows were part of the menu scene and are gone now

        SimulationManager sim = SimulationManager.Instance;
        if (sim == null)
        {
            Debug.LogWarning($"DataManager: scene '{scene.name}' has no SimulationManager, so the menu data was not passed in.", this);
            return;
        }

        sim.dataManager = this;
        Debug.Log($"DataManager: passed menu data to SimulationManager in '{scene.name}'.\n{Describe()}", this);
    }

    // ---------------- UI ----------------

    bool BuildUI()
    {
        TMP_Text rowSource = rowTemplate != null ? rowTemplate
                           : menu != null && menu.optionLines != null && menu.optionLines.Length > 0 ? menu.optionLines[0] : null;
        TMP_Text headingSource = headingTemplate != null ? headingTemplate : menu != null ? menu.titleLine : null;
        if (rowSource == null) { Debug.LogWarning("DataManager needs a Row Template (or a main menu option line) to copy.", this); return false; }
        if (headingSource == null) headingSource = rowSource;
        rowSourceUsed = rowSource;

        RectTransform rocketGroup = CreateGroup("RocketGroup", 0f);
        RectTransform environmentGroup = CreateGroup("EnvironmentGroup", columnSpacing);
        Vector2 top = headingSource.rectTransform.anchoredPosition;
        Vector2 first = rowSource.rectTransform.anchoredPosition;

        CreateLine(headingSource, rocketGroup, "Heading", top).text = "// ROCKET";
        CreateLine(headingSource, environmentGroup, "Heading", top).text = "// ENVIRONMENT // WIND";

        // Steps are per press; Shift multiplies them by 10.
        int r = 0;
        AddValue(rocketGroup, first, r++, "Dry mass", () => $"{rocket.dryMass:0} kg",
                 d => rocket.dryMass = Step(rocket.dryMass, d, 10f, 0.001f, 1e7f));
        AddValue(rocketGroup, first, r++, "Fuel", () => $"{rocket.fuelAmount:0} kg",
                 d => rocket.fuelAmount = Step(rocket.fuelAmount, d, 50f, 0f, 1e7f));
        AddValue(rocketGroup, first, r++, "Burn rate", () => $"{rocket.fuelConsumption:0.0} kg/s",
                 d => rocket.fuelConsumption = Step(rocket.fuelConsumption, d, 0.5f, 0f, 1e5f));
        AddValue(rocketGroup, first, r++, "Exhaust vel", () => $"{rocket.exhaustVelocity:0} m/s",
                 d => rocket.exhaustVelocity = Step(rocket.exhaustVelocity, d, 100f, 0f, 1e5f));

        int e = 0;
        AddValue(environmentGroup, first, e++, "Speed", () => $"{environment.wind.referenceSpeed:0.0} m/s",
                 d => environment.wind.referenceSpeed = Step(environment.wind.referenceSpeed, d, 1f, 0f, 200f));
        AddValue(environmentGroup, first, e++, "Direction", () => $"{environment.wind.directionDegrees:0} deg",
                 d => environment.wind.directionDegrees = Mathf.Repeat(Mathf.Round(environment.wind.directionDegrees + d * 15f), 360f));
        AddRow(environmentGroup, first, e++, new Row
        {
            kind = RowKind.Toggle, label = "Turbulence",
            value = () => environment.wind.enableTurbulence ? "ON" : "OFF",
            adjust = _ => environment.wind.enableTurbulence = !environment.wind.enableTurbulence,
        });
        AddValue(environmentGroup, first, e++, "Gust scale", () => $"{environment.wind.intensityScale:0.0}x",
                 d => environment.wind.intensityScale = Step(environment.wind.intensityScale, d, 0.1f, 0f, 100f));

        int actionsAt = Mathf.Max(r, e) + 1;   // one empty line below the taller group
        AddRow(rocketGroup, first, actionsAt, new Row { kind = RowKind.Action, label = "LAUNCH", press = Launch });
        AddRow(rocketGroup, first, actionsAt + 1, new Row { kind = RowKind.Action, label = "BACK", press = Back });
        return true;
    }

    RectTransform CreateGroup(string groupName, float x)
    {
        Transform existing = dataRoot.Find(groupName);
        if (existing != null) Destroy(existing.gameObject);

        var group = new GameObject(groupName, typeof(RectTransform)).GetComponent<RectTransform>();
        group.SetParent(dataRoot, false);
        group.anchorMin = Vector2.zero;   // same rect as dataRoot, so the template positions carry over
        group.anchorMax = Vector2.one;
        group.offsetMin = group.offsetMax = Vector2.zero;
        group.anchoredPosition = new Vector2(x, 0f);
        return group;
    }

    TMP_Text CreateLine(TMP_Text template, RectTransform parent, string lineName, Vector2 position)
    {
        TMP_Text line = Instantiate(template, parent);
        line.name = lineName;
        line.gameObject.SetActive(true);
        line.rectTransform.anchoredPosition = position;
        return line;
    }

    void AddValue(RectTransform group, Vector2 first, int index, string label, Func<string> value, Action<int> adjust)
        => AddRow(group, first, index, new Row { kind = RowKind.Value, label = label, value = value, adjust = adjust });

    void AddRow(RectTransform group, Vector2 first, int index, Row row)
    {
        row.text = CreateLine(rowSourceUsed, group, row.label, first + new Vector2(0f, -index * lineSpacing));
        rows.Add(row);
    }

    // Moves value by direction * step, snapped to the step so repeated presses don't drift.
    static float Step(float value, int direction, float step, float min, float max)
        => Mathf.Clamp(Mathf.Round((value + direction * step) / step) * step, min, max);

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
        for (int i = 0; i < rows.Count; i++)
        {
            TMP_Text line = rows[i].text;
            if (line == null || !RectTransformUtility.RectangleContainsScreenPoint(line.rectTransform, position, null)) continue;

            if (selected != i)
            {
                selected = i;
                cursorVisible = true;
                Refresh();
            }
            if (mouse.leftButton.wasPressedThisFrame) { if (rows[i].kind == RowKind.Action) Press(i); else Adjust(i, 1); }
            else if (mouse.rightButton.wasPressedThisFrame) Adjust(i, -1);
            return;
        }
    }

    void Move(int direction)
    {
        selected = (selected + direction + rows.Count) % rows.Count;
        cursorVisible = true;
        Refresh();
    }

    void Adjust(int index, int direction)
    {
        Row row = rows[index];
        if (row.kind == RowKind.Action) return;
        row.adjust(direction);
        cursorVisible = true;
        Refresh();
    }

    void Press(int index)
    {
        Row row = rows[index];
        if (row.kind == RowKind.Action) row.press();
        else if (row.kind == RowKind.Toggle) Adjust(index, 1);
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

    void Refresh()
    {
        Color bright = menu != null ? menu.brightColor : Color.white;
        Color selectedColor = menu != null ? menu.selectedColor : Color.white;
        string cursorHex = ColorUtility.ToHtmlStringRGBA(menu != null ? menu.cursorColor : Color.yellow);

        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            if (row.text == null) continue;

            bool isSelected = i == selected;
            string cursor = isSelected && cursorVisible ? $"<color=#{cursorHex}>></color> " : NoCursor;
            string body = row.kind == RowKind.Action
                ? row.label
                : row.label.PadRight(LabelWidth) + (isSelected ? $"< {row.value()} >" : $"  {row.value()}  ");

            row.text.text = Indent + cursor + body;
            row.text.color = isSelected ? selectedColor : bright;
        }
    }
}
