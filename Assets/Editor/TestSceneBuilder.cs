using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor tools that fill CityLaunch and MountainLaunch with quick test geometry for wind testing:
/// Unity terrain plus plain cubes for buildings and walls. The launch pad is a flat clear area at the world origin (y = 0).
/// Tools > Rocket Sim > Build City Test Scene / Build Mountain Test Scene. Each one opens its scene, replaces the
/// "Generated_Environment" object (anything else in the scene is left alone) and saves. Safe to run again.
/// Generated assets (terrain data, layers, materials) go in Assets/0_Scenes/Generated.
/// Each build first makes the scene mirror BasicLaunch: everything else in the target scene is removed and every root object
/// of BasicLaunch is copied in (rocket, camera, light, atmosphere, SimulationManager, WindField, volume, Enviornment/Wall),
/// with their references to each other intact. BasicLaunch's ground Plane is left out, since the terrain replaces it.
/// BasicLaunch itself is not changed. If the copy has no rocket, a RocketBody prefab is stood on the pad instead.
/// </summary>
public static class TestSceneBuilder
{
    const string CityScene = "Assets/0_Scenes/CityLaunch.unity";
    const string MountainScene = "Assets/0_Scenes/MountainLaunch.unity";
    const string AssetFolder = "Assets/0_Scenes/Generated";
    const string RootName = "Generated_Environment";
    const string RocketPrefab = "Assets/1_Prefabs/RocketBody.prefab";
    const string BasicScene = "Assets/0_Scenes/BasicLaunch.unity";
    static readonly string[] SkipFromBasic = { "Plane" };   // BasicLaunch's ground; the terrain replaces it

    const float TerrainSize = 4000f;   // meters per side, centred on the launch pad
    const int HeightmapResolution = 513;
    const int AlphamapResolution = 512;
    const float PadRadius = 80f;       // flat, clear circle around the origin

    // ---------------- City ----------------

    [MenuItem("Tools/Rocket Sim/Build City Test Scene")]
    static void BuildCity()
    {
        if (!OpenScene(CityScene) || !MirrorBasicLaunch()) return;
        Transform root = NewRoot();

        // Flat ground through the city, gentle hills past it.
        TerrainLayer ground = Layer("City_Ground", new Color(0.33f, 0.34f, 0.33f), 0.06f);
        CreateTerrain(root, "City_Terrain", 150f, new[] { ground }, (x, z) =>
        {
            float d = Mathf.Sqrt(x * x + z * z);
            return Smooth(1300f, 1900f, d) * 90f * Fbm(x * 0.002f, z * 0.002f, 4);
        });

        Material building = MaterialAsset("City_Building", new Color(0.55f, 0.56f, 0.58f));
        Material tower = MaterialAsset("City_Tower", new Color(0.42f, 0.47f, 0.52f));
        Material wall = MaterialAsset("City_Wall", new Color(0.62f, 0.55f, 0.45f));

        // City blocks on a grid with streets between them. Tallest near the pad, lower toward the edge.
        Transform buildings = Group(root, "Buildings");
        var random = new System.Random(42);
        const float pitch = 84f, block = 60f;
        const int blocks = 8;   // blocks from the centre to the edge, in each direction
        for (int i = -blocks; i <= blocks; i++)
        for (int j = -blocks; j <= blocks; j++)
        {
            float cx = i * pitch, cz = j * pitch;
            float d = Mathf.Sqrt(cx * cx + cz * cz);
            if (d < PadRadius + block) continue;   // keep the area around the pad open

            float maxHeight = Mathf.Lerp(180f, 25f, Mathf.Clamp01(d / 700f));
            bool split = random.NextDouble() < 0.4;   // some blocks hold two buildings
            int count = split ? 2 : 1;
            for (int k = 0; k < count; k++)
            {
                float width = block * Range(random, 0.55f, 0.95f) / count;
                float depth = block * Range(random, 0.55f, 0.95f);
                float height = maxHeight * Range(random, 0.3f, 1f);
                float offset = split ? (k == 0 ? -block * 0.25f : block * 0.25f) : 0f;
                Material material = height > 90f ? tower : building;
                Cube(buildings, $"Building_{i}_{j}_{k}", new Vector3(cx + offset, height * 0.5f, cz),
                     new Vector3(width, height, depth), material);
            }
        }

        // Walls close to the pad, for short-range tests.
        Transform walls = Group(root, "Walls");
        Cube(walls, "Wall_North", new Vector3(0f, 10f, 70f), new Vector3(120f, 20f, 2f), wall);
        Cube(walls, "Wall_East", new Vector3(70f, 15f, 0f), new Vector3(2f, 30f, 80f), wall);
        Cube(walls, "Wall_SouthWest", new Vector3(-55f, 6f, -55f), new Vector3(60f, 12f, 2f), wall).transform.rotation =
            Quaternion.Euler(0f, 45f, 0f);

        Finish("City");
    }

    // ---------------- Mountain ----------------

    [MenuItem("Tools/Rocket Sim/Build Mountain Test Scene")]
    static void BuildMountain()
    {
        if (!OpenScene(MountainScene) || !MirrorBasicLaunch()) return;
        Transform root = NewRoot();

        // A valley floor around the pad, ridged mountains around it, and one big peak to the north-east.
        TerrainLayer grass = Layer("Mountain_Grass", new Color(0.30f, 0.38f, 0.22f), 0.08f);
        TerrainLayer rock = Layer("Mountain_Rock", new Color(0.45f, 0.43f, 0.41f), 0.12f);
        Terrain terrain = CreateTerrain(root, "Mountain_Terrain", 1800f, new[] { grass, rock }, (x, z) =>
        {
            float d = Mathf.Sqrt(x * x + z * z);
            float rise = Smooth(150f, 1000f, d);
            float ridged = 1f - Mathf.Abs(Fbm(x * 0.0012f + 3.1f, z * 0.0012f + 7.7f, 5) * 2f - 1f);
            float height = rise * (200f + 700f * ridged * ridged);
            height += 750f * Mathf.Exp(-((x - 900f) * (x - 900f) + (z - 700f) * (z - 700f)) / (2f * 380f * 380f));
            height += Smooth(PadRadius, 250f, d) * 10f * Fbm(x * 0.01f, z * 0.01f, 3);   // bumpy valley floor
            return height;
        });

        // Rock on steep slopes, grass on flatter ground.
        TerrainData data = terrain.terrainData;
        var alpha = new float[AlphamapResolution, AlphamapResolution, 2];
        for (int y = 0; y < AlphamapResolution; y++)
        for (int x = 0; x < AlphamapResolution; x++)
        {
            float steepness = data.GetSteepness((x + 0.5f) / AlphamapResolution, (y + 0.5f) / AlphamapResolution);
            float rockWeight = Smooth(22f, 38f, steepness);
            alpha[y, x, 0] = 1f - rockWeight;
            alpha[y, x, 1] = rockWeight;
        }
        data.SetAlphamaps(0, 0, alpha);
        EditorUtility.SetDirty(data);

        // A few walls on the valley floor, for short-range tests.
        Material wall = MaterialAsset("Mountain_Wall", new Color(0.6f, 0.55f, 0.48f));
        Transform walls = Group(root, "Walls");
        Cube(walls, "Wall_North", new Vector3(0f, 10f, 70f), new Vector3(120f, 20f, 2f), wall);
        Cube(walls, "Wall_East", new Vector3(70f, 15f, 0f), new Vector3(2f, 30f, 80f), wall);

        Finish("Mountain");
    }

    // ---------------- Helpers ----------------

    static bool OpenScene(string path)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        if (!AssetDatabase.IsValidFolder(AssetFolder)) AssetDatabase.CreateFolder("Assets/0_Scenes", "Generated");
        return true;
    }

    // Replaces everything in the open scene (except the generated environment) with BasicLaunch's root objects.
    // The objects are moved out of a copy of BasicLaunch loaded from disk, which is then closed without saving, so
    // BasicLaunch's file is untouched and references between the copied objects are kept.
    static bool MirrorBasicLaunch()
    {
        Scene target = SceneManager.GetActiveScene();
        Scene basic = EditorSceneManager.OpenScene(BasicScene, OpenSceneMode.Additive);
        if (!basic.IsValid())
        {
            Debug.LogError($"TestSceneBuilder: couldn't open {BasicScene}.");
            return false;
        }

        foreach (GameObject existing in target.GetRootGameObjects())
            if (existing.name != RootName) Object.DestroyImmediate(existing);

        foreach (GameObject source in basic.GetRootGameObjects())
            if (System.Array.IndexOf(SkipFromBasic, source.name) < 0) SceneManager.MoveGameObjectToScene(source, target);

        EditorSceneManager.CloseScene(basic, true);   // discards the emptied copy; the file on disk is unchanged
        SceneManager.SetActiveScene(target);
        return true;
    }

    static Transform NewRoot()
    {
        foreach (GameObject existing in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            if (existing.name == RootName) Object.DestroyImmediate(existing);
        return new GameObject(RootName).transform;
    }

    static void Finish(string label)
    {
        PlaceRocket();

        // Mountains and city edges are well past the default 1000 m far clip plane.
        Camera camera = Camera.main;
        if (camera != null && camera.farClipPlane < 6000f)
        {
            camera.farClipPlane = 6000f;
            EditorUtility.SetDirty(camera);
        }

        Scene scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log($"TestSceneBuilder: built the {label} test environment in '{scene.name}' and saved it.");
    }

    // Stands the rocket prefab upright at the centre of the pad with its lowest point on the ground (y = 0).
    static void PlaceRocket()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RocketPrefab);
        if (prefab == null)
        {
            Debug.LogWarning($"TestSceneBuilder: no prefab at {RocketPrefab}, so no rocket was placed.");
            return;
        }

        foreach (GameObject existing in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            if (PrefabUtility.GetCorrespondingObjectFromSource(existing) == prefab) return;

        var rocket = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        rocket.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        Renderer[] renderers = rocket.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
            rocket.transform.position = new Vector3(0f, -bounds.min.y, 0f);
        }
    }

    // worldHeight(x, z) gives the ground height in meters (>= 0) at a world position; the pad circle is forced to 0.
    static Terrain CreateTerrain(Transform root, string name, float maxHeight, TerrainLayer[] layers, System.Func<float, float, float> worldHeight)
    {
        var data = new TerrainData { heightmapResolution = HeightmapResolution };
        data.size = new Vector3(TerrainSize, maxHeight, TerrainSize);

        var heights = new float[HeightmapResolution, HeightmapResolution];
        for (int iz = 0; iz < HeightmapResolution; iz++)
        for (int ix = 0; ix < HeightmapResolution; ix++)
        {
            float x = -TerrainSize * 0.5f + ix / (HeightmapResolution - 1f) * TerrainSize;
            float z = -TerrainSize * 0.5f + iz / (HeightmapResolution - 1f) * TerrainSize;
            float height = Mathf.Sqrt(x * x + z * z) < PadRadius ? 0f : worldHeight(x, z);
            heights[iz, ix] = Mathf.Clamp01(height / maxHeight);
        }
        data.SetHeights(0, 0, heights);
        data.alphamapResolution = AlphamapResolution;
        data.terrainLayers = layers;

        SaveAsset(data, $"{AssetFolder}/{name}_Data.asset");

        GameObject go = Terrain.CreateTerrainGameObject(data);
        go.name = name;
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(-TerrainSize * 0.5f, 0f, -TerrainSize * 0.5f);
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
        return go.GetComponent<Terrain>();
    }

    // A terrain layer with a small noisy texture of one color, so the ground isn't perfectly flat-shaded.
    static TerrainLayer Layer(string name, Color color, float noise)
    {
        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name + "_Texture", wrapMode = TextureWrapMode.Repeat };
        var random = new System.Random(name.GetHashCode());
        var pixels = new Color[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            float shade = 1f + Range(random, -noise, noise);
            pixels[i] = new Color(color.r * shade, color.g * shade, color.b * shade, 1f);
        }
        texture.SetPixels(pixels);
        texture.Apply();
        SaveAsset(texture, $"{AssetFolder}/{name}_Texture.asset");

        var layer = new TerrainLayer { name = name, diffuseTexture = texture, tileSize = new Vector2(8f, 8f) };
        SaveAsset(layer, $"{AssetFolder}/{name}.terrainlayer");
        return layer;
    }

    static Material MaterialAsset(string name, Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        var material = new Material(shader) { name = name, color = color };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        SaveAsset(material, $"{AssetFolder}/{name}.mat");
        return material;
    }

    static void SaveAsset(Object asset, string path)
    {
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(asset, path);
    }

    static Transform Group(Transform parent, string name)
    {
        var group = new GameObject(name).transform;
        group.SetParent(parent, false);
        return group;
    }

    // A plain cube with its box collider, sitting where it's told.
    static GameObject Cube(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        cube.transform.SetParent(parent, false);
        cube.transform.position = position;
        cube.transform.localScale = size;
        if (material != null) cube.GetComponent<MeshRenderer>().sharedMaterial = material;
        GameObjectUtility.SetStaticEditorFlags(cube, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
        return cube;
    }

    static float Range(System.Random random, float min, float max) => min + (float)random.NextDouble() * (max - min);

    static float Smooth(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

    // Fractal Perlin noise, roughly 0..1.
    static float Fbm(float x, float z, int octaves)
    {
        float sum = 0f, amplitude = 0.5f, total = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += Mathf.PerlinNoise(x, z) * amplitude;
            total += amplitude;
            x *= 2.03f;
            z *= 2.03f;
            amplitude *= 0.5f;
        }
        return sum / total;
    }
}
