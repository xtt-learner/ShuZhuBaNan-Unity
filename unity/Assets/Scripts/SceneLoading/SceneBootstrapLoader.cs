using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.UI;

public class SceneBootstrapLoader : MonoBehaviour
{
    public static SceneBootstrapLoader Instance { get; private set; }

    [Header("Scenes")]
    public string systemsSceneName = "TemplateSystems";
    public string defaultContentSceneName = "Room_Template_Content";
    public bool loadOnStart = true;
    public bool setContentSceneActive = true;
    public bool autoBindInteractionManagers = true;
    public bool enforceSingleEventSystem = true;
    public bool disableLegacyInputModules = true;
    public bool disableExtraInteractionManagers = true;

    [Header("Self-contained XR Content")]
    public string[] selfContainedXRContentSceneNames = { "PICOtemplate_wuzi" };
    public bool suspendSystemsForSelfContainedXRContent = true;

    [Header("Startup Transition Video")]
    public bool playDefaultContentTransitionVideo = true;
    public bool useVoiceRouteTransitionVideoOnStart = true;

    [Header("Startup Menu")]
    public bool showStartMenuAfterSystems = true;
    public string startMenuTitle = "Digital Twin";
    public string startMenuSubtitle = "Ready to enter the main scene";
    public string startMenuStartButtonText = "Start";
    public string startMenuExitButtonText = "Exit";
    public Texture2D startMenuBackgroundTexture;
    public Sprite startMenuBackgroundSprite;
    public Color startMenuBackgroundTint = new Color(1f, 1f, 1f, 0.96f);
    public float startMenuDistanceMeters = 2.2f;
    public float startMenuScale = 0.0015f;
    public bool startMenuFillCameraView = true;
    public float startMenuViewPadding = 1.08f;

    private string currentContentSceneName;
    private readonly Dictionary<GameObject, bool> suspendedSystemObjectStates = new Dictionary<GameObject, bool>();
    private bool selfContainedXRModeActive;
    private GameObject startupMenuRoot;
    private RectTransform startupMenuContentRoot;
    private bool startupMenuLoadingDefaultContent;

    public string CurrentContentSceneName => currentContentSceneName;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Duplicate SceneBootstrapLoader found. Disabling duplicate on " + name);
            enabled = false;
            return;
        }

        Instance = this;
    }

    private IEnumerator Start()
    {
        if (loadOnStart)
            yield return LoadStartupStack();
    }

    public IEnumerator LoadStartupStack()
    {
        Debug.Log("SceneBootstrapLoader loading startup stack. systems=" + systemsSceneName + ", showMenu=" + showStartMenuAfterSystems);

        yield return LoadSceneAdditiveIfNeeded(systemsSceneName);

        if (showStartMenuAfterSystems)
        {
            ShowStartupMenu();
            yield break;
        }

        yield return LoadDefaultContentStack();
    }

    public IEnumerator LoadDefaultStack()
    {
        Debug.Log("SceneBootstrapLoader loading stack. systems=" + systemsSceneName + ", content=" + defaultContentSceneName);

        yield return LoadSceneAdditiveIfNeeded(systemsSceneName);
        yield return LoadDefaultContentStack();
    }

    private IEnumerator LoadDefaultContentStack()
    {
        HideStartupMenu();

        if (playDefaultContentTransitionVideo &&
            TryGetDefaultContentTransitionVideoRoute(out VoiceCommandExecutor.SceneRoute route))
        {
            SceneTransitionVideoPlayer transitionVideoPlayer = SceneTransitionVideoPlayer.GetOrCreate();
            if (transitionVideoPlayer.HasVideoForScene(defaultContentSceneName, route.transitionVideoClip, route.transitionVideoUrl))
            {
                string spawnPointName = string.IsNullOrWhiteSpace(route.spawnPointName) ? "SpawnPoint" : route.spawnPointName.Trim();
                string spawnPointId = string.IsNullOrWhiteSpace(route.spawnPointId) ? string.Empty : route.spawnPointId.Trim();

                Debug.Log("SceneBootstrapLoader playing startup transition video for default content: " + defaultContentSceneName);
                yield return transitionVideoPlayer.PlayThenLoadSceneAndWait(
                    defaultContentSceneName,
                    spawnPointName,
                    spawnPointId,
                    defaultContentSceneName,
                    route.transitionVideoClip,
                    route.transitionVideoUrl);
                yield break;
            }
        }

        yield return LoadSceneAdditiveIfNeeded(defaultContentSceneName);
        currentContentSceneName = defaultContentSceneName;

        if (setContentSceneActive)
            SetActiveSceneIfLoaded(defaultContentSceneName);

        bool selfContainedContent = IsSelfContainedXRContentScene(defaultContentSceneName);
        ConfigureSelfContainedXRMode(selfContainedContent);

        if (!selfContainedContent)
        {
            EnforceRuntimeSceneArchitecture();
            BindInteractionManagersIfNeeded();
        }
    }

    public void StartDefaultContentFromMenu()
    {
        if (startupMenuLoadingDefaultContent)
            return;

        startupMenuLoadingDefaultContent = true;
        HideStartupMenu();
        StartCoroutine(StartDefaultContentFromMenuRoutine());
    }

    public void ExitApplicationFromMenu()
    {
        Debug.Log("SceneBootstrapLoader startup menu requested exit.");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private IEnumerator StartDefaultContentFromMenuRoutine()
    {
        yield return LoadDefaultContentStack();
        startupMenuLoadingDefaultContent = false;
    }

    private void ShowStartupMenu()
    {
        if (startupMenuRoot == null)
            CreateStartupMenu();

        if (startupMenuRoot == null)
            return;

        startupMenuRoot.SetActive(true);
        RepositionStartupMenu();
        EnforceRuntimeSceneArchitecture();
        BindInteractionManagersIfNeeded();
        Debug.Log("SceneBootstrapLoader showed startup menu after systems scene loaded.");
    }

    private void HideStartupMenu()
    {
        if (startupMenuRoot != null)
            startupMenuRoot.SetActive(false);
    }

    private void CreateStartupMenu()
    {
        startupMenuRoot = new GameObject("Startup Menu");

        Canvas canvas = startupMenuRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 1000;

        startupMenuRoot.AddComponent<GraphicRaycaster>();
        startupMenuRoot.AddComponent<TrackedDeviceGraphicRaycaster>();

        RectTransform menuRect = startupMenuRoot.GetComponent<RectTransform>();
        menuRect.sizeDelta = new Vector2(1920f, 1080f);

        if (startMenuBackgroundTexture != null)
        {
            RawImage background = startupMenuRoot.AddComponent<RawImage>();
            background.texture = startMenuBackgroundTexture;
            background.color = startMenuBackgroundTint;
        }
        else
        {
            Image background = startupMenuRoot.AddComponent<Image>();
            if (startMenuBackgroundSprite != null)
            {
                background.sprite = startMenuBackgroundSprite;
                background.preserveAspect = true;
                background.color = startMenuBackgroundTint;
            }
            else
            {
                background.color = new Color(0.04f, 0.05f, 0.06f, 0.92f);
            }
        }

        GameObject contentObject = new GameObject("Menu Content");
        contentObject.transform.SetParent(startupMenuRoot.transform, false);
        startupMenuContentRoot = contentObject.AddComponent<RectTransform>();
        startupMenuContentRoot.anchorMin = new Vector2(0.5f, 0.5f);
        startupMenuContentRoot.anchorMax = new Vector2(0.5f, 0.5f);
        startupMenuContentRoot.anchoredPosition = Vector2.zero;
        startupMenuContentRoot.sizeDelta = new Vector2(1248f, 702f);

        AddMenuText(
            "Title",
            startMenuTitle,
            112,
            FontStyle.Bold,
            TextAnchor.MiddleCenter,
            new Color(0.94f, 0.94f, 0.88f, 1f),
            new Vector2(0f, 250f),
            new Vector2(1180f, 170f));

        AddMenuText(
            "Subtitle",
            startMenuSubtitle,
            50,
            FontStyle.Normal,
            TextAnchor.MiddleCenter,
            new Color(0.74f, 0.78f, 0.78f, 1f),
            new Vector2(0f, 118f),
            new Vector2(1080f, 100f));

        Button startButton = AddMenuButton(
            "Start Button",
            startMenuStartButtonText,
            new Vector2(0f, -85f),
            new Vector2(820f, 150f),
            new Color(0.82f, 0.68f, 0.38f, 1f),
            Color.black);
        startButton.onClick.AddListener(StartDefaultContentFromMenu);
        AddMenuHitbox(startButton.gameObject, true);

        Button exitButton = AddMenuButton(
            "Exit Button",
            startMenuExitButtonText,
            new Vector2(0f, -280f),
            new Vector2(820f, 150f),
            new Color(0.17f, 0.19f, 0.20f, 1f),
            new Color(0.92f, 0.92f, 0.88f, 1f));
        exitButton.onClick.AddListener(ExitApplicationFromMenu);
        AddMenuHitbox(exitButton.gameObject, false);

        RepositionStartupMenu();
    }

    private Text AddMenuText(
        string objectName,
        string value,
        int fontSize,
        FontStyle fontStyle,
        TextAnchor alignment,
        Color color,
        Vector2 anchoredPosition,
        Vector2 size)
    {
        GameObject textObject = new GameObject(objectName);
        textObject.transform.SetParent(startupMenuContentRoot != null ? startupMenuContentRoot : startupMenuRoot.transform, false);

        RectTransform rectTransform = textObject.AddComponent<RectTransform>();
        rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = size;

        Text text = textObject.AddComponent<Text>();
        text.text = value;
        text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = fontSize;
        text.fontStyle = fontStyle;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 16;
        text.resizeTextMaxSize = fontSize;

        return text;
    }

    private Button AddMenuButton(
        string objectName,
        string label,
        Vector2 anchoredPosition,
        Vector2 size,
        Color normalColor,
        Color textColor)
    {
        GameObject buttonObject = new GameObject(objectName);
        buttonObject.transform.SetParent(startupMenuContentRoot != null ? startupMenuContentRoot : startupMenuRoot.transform, false);

        RectTransform rectTransform = buttonObject.AddComponent<RectTransform>();
        rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = size;

        Image image = buttonObject.AddComponent<Image>();
        image.color = normalColor;

        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = normalColor;
        colors.highlightedColor = Color.Lerp(normalColor, Color.white, 0.18f);
        colors.pressedColor = Color.Lerp(normalColor, Color.black, 0.2f);
        colors.selectedColor = colors.highlightedColor;
        button.colors = colors;

        AddMenuText(
            "Label",
            label,
            52,
            FontStyle.Bold,
            TextAnchor.MiddleCenter,
            textColor,
            Vector2.zero,
            size - new Vector2(34f, 18f)).transform.SetParent(buttonObject.transform, false);

        return button;
    }

    private void AddMenuHitbox(GameObject buttonObject, bool startsDefaultContent)
    {
        RectTransform rectTransform = buttonObject.GetComponent<RectTransform>();
        if (rectTransform == null)
            return;

        BoxCollider boxCollider = buttonObject.AddComponent<BoxCollider>();
        boxCollider.size = new Vector3(rectTransform.sizeDelta.x, rectTransform.sizeDelta.y, 24f);
        boxCollider.center = Vector3.zero;

        XRSimpleInteractable interactable = buttonObject.AddComponent<XRSimpleInteractable>();
        interactable.selectEntered.AddListener(_ =>
        {
            if (startsDefaultContent)
                StartDefaultContentFromMenu();
            else
                ExitApplicationFromMenu();
        });

        StartupMenuButtonHitbox hitbox = buttonObject.AddComponent<StartupMenuButtonHitbox>();
        hitbox.owner = this;
        hitbox.startsDefaultContent = startsDefaultContent;
    }

    private void RepositionStartupMenu()
    {
        if (startupMenuRoot == null)
            return;

        Camera mainCamera = Camera.main;
        if (mainCamera == null)
            return;

        startupMenuRoot.transform.SetParent(mainCamera.transform, false);
        startupMenuRoot.transform.localPosition = new Vector3(0f, 0f, Mathf.Max(0.5f, startMenuDistanceMeters));
        startupMenuRoot.transform.localRotation = Quaternion.identity;
        startupMenuRoot.transform.localScale = Vector3.one * Mathf.Max(0.0001f, startMenuScale);

        Canvas canvas = startupMenuRoot.GetComponent<Canvas>();
        if (canvas != null)
            canvas.worldCamera = mainCamera;

        if (startMenuFillCameraView)
            ResizeStartupMenuToCameraView(mainCamera);
    }

    private void ResizeStartupMenuToCameraView(Camera mainCamera)
    {
        RectTransform menuRect = startupMenuRoot.GetComponent<RectTransform>();
        if (menuRect == null || mainCamera == null)
            return;

        float distance = Mathf.Max(0.5f, startMenuDistanceMeters);
        float scale = Mathf.Max(0.0001f, startMenuScale);
        float viewHeightMeters = 2f * distance * Mathf.Tan(mainCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float aspect = mainCamera.aspect > 0.01f ? mainCamera.aspect : (float)Screen.width / Mathf.Max(1, Screen.height);
        float viewWidthMeters = viewHeightMeters * aspect;
        float padding = Mathf.Max(1f, startMenuViewPadding);

        menuRect.sizeDelta = new Vector2(
            viewWidthMeters * padding / scale,
            viewHeightMeters * padding / scale);

        if (startupMenuContentRoot != null)
        {
            float contentScale = Mathf.Min(menuRect.sizeDelta.x / 1920f, menuRect.sizeDelta.y / 1080f);
            startupMenuContentRoot.localScale = Vector3.one * Mathf.Max(0.1f, contentScale);
        }
    }

    private bool TryGetDefaultContentTransitionVideoRoute(out VoiceCommandExecutor.SceneRoute route)
    {
        route = null;
        if (!useVoiceRouteTransitionVideoOnStart || string.IsNullOrWhiteSpace(defaultContentSceneName))
            return false;

        VoiceCommandExecutor executor = FindObjectOfType<VoiceCommandExecutor>(true);
        return executor != null && executor.TryGetSceneRouteForSceneName(defaultContentSceneName, out route);
    }

    public void LoadContentScene(string sceneName, string spawnPointName, string spawnPointId, string requestedTargetName)
    {
        HideStartupMenu();
        StartCoroutine(LoadContentSceneRoutine(sceneName, spawnPointName, spawnPointId, requestedTargetName));
    }

    public IEnumerator LoadContentSceneAndWait(string sceneName, string spawnPointName, string spawnPointId, string requestedTargetName)
    {
        HideStartupMenu();
        yield return LoadContentSceneRoutine(sceneName, spawnPointName, spawnPointId, requestedTargetName);
    }

    public IEnumerator UnloadCurrentContentSceneAndWait(bool unloadUnusedAssets)
    {
        if (string.IsNullOrWhiteSpace(currentContentSceneName))
            yield break;

        Scene currentContentScene = SceneManager.GetSceneByName(currentContentSceneName);
        if (!currentContentScene.IsValid() || !currentContentScene.isLoaded)
        {
            currentContentSceneName = null;
            yield break;
        }

        string unloadedSceneName = currentContentSceneName;
        AsyncOperation unloadOperation = SceneManager.UnloadSceneAsync(currentContentScene);
        while (unloadOperation != null && !unloadOperation.isDone)
            yield return null;

        currentContentSceneName = null;
        Debug.Log("SceneBootstrapLoader pre-unloaded content scene before transition video: " + unloadedSceneName);

        if (IsSelfContainedXRContentScene(unloadedSceneName))
            ConfigureSelfContainedXRMode(false);

        if (unloadUnusedAssets)
        {
            AsyncOperation unloadAssetsOperation = Resources.UnloadUnusedAssets();
            while (unloadAssetsOperation != null && !unloadAssetsOperation.isDone)
                yield return null;

            System.GC.Collect();
        }
    }

    private IEnumerator LoadContentSceneRoutine(string sceneName, string spawnPointName, string spawnPointId, string requestedTargetName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
            yield break;

        if (!CanLoadScene(sceneName))
        {
            Debug.LogError("SceneBootstrapLoader refused to switch to a scene that is not in Build Settings: " + sceneName);
            yield break;
        }

        bool selfContainedContent = IsSelfContainedXRContentScene(sceneName);

        VoiceSceneNavigationState.SetPendingSceneTarget(sceneName, spawnPointName, spawnPointId, requestedTargetName);
        Debug.Log(
            "SceneBootstrapLoader switching content scene. scene=" + sceneName +
            ", spawnPointName=" + spawnPointName +
            ", spawnPointId=" + spawnPointId +
            ", requestedTarget=" + requestedTargetName);

        if (!string.IsNullOrWhiteSpace(currentContentSceneName) &&
            currentContentSceneName != sceneName)
        {
            Scene previousContentScene = SceneManager.GetSceneByName(currentContentSceneName);
            if (previousContentScene.IsValid() && previousContentScene.isLoaded)
            {
                AsyncOperation unloadOperation = SceneManager.UnloadSceneAsync(previousContentScene);
                while (unloadOperation != null && !unloadOperation.isDone)
                    yield return null;

                Debug.Log("SceneBootstrapLoader unloaded content scene: " + currentContentSceneName);
            }
        }

        ConfigureSelfContainedXRMode(selfContainedContent);

        yield return LoadSceneAdditiveIfNeeded(sceneName);
        currentContentSceneName = sceneName;

        if (setContentSceneActive)
            SetActiveSceneIfLoaded(sceneName);

        if (selfContainedContent)
        {
            AlignSelfContainedXRRootToSpawnPoint(sceneName, spawnPointName, spawnPointId);
            LogSceneVisibilityDiagnostics(sceneName);
            LogXRRuntimeOwnershipDiagnostics(sceneName);
            Debug.Log("SceneBootstrapLoader loaded self-contained XR content scene: " + sceneName);
            yield break;
        }

        EnforceRuntimeSceneArchitecture();
        BindInteractionManagersIfNeeded();
        AlignEyeToContentSpawnPoint();
    }

    private IEnumerator LoadSceneAdditiveIfNeeded(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
            yield break;

        if (!CanLoadScene(sceneName))
        {
            Debug.LogError("SceneBootstrapLoader could not load scene because it is not in Build Settings: " + sceneName);
            yield break;
        }

        Scene existing = SceneManager.GetSceneByName(sceneName);
        if (existing.IsValid() && existing.isLoaded)
            yield break;

        AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
        if (operation == null)
        {
            Debug.LogError("SceneBootstrapLoader could not load scene: " + sceneName);
            yield break;
        }

        while (!operation.isDone)
            yield return null;

        Debug.Log("SceneBootstrapLoader loaded scene: " + sceneName);

        if (!IsSelfContainedXRContentScene(sceneName))
        {
            EnforceRuntimeSceneArchitecture();
            BindInteractionManagersIfNeeded();
        }
    }

    private bool CanLoadScene(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
            return false;

        Scene existing = SceneManager.GetSceneByName(sceneName);
        if (existing.IsValid())
            return true;

        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (string.IsNullOrWhiteSpace(path))
                continue;

            string fileName = path;
            int slash = fileName.LastIndexOf('/');
            if (slash >= 0)
                fileName = fileName.Substring(slash + 1);

            int dot = fileName.LastIndexOf('.');
            string sceneNameFromPath = dot >= 0 ? fileName.Substring(0, dot) : fileName;
            if (string.Equals(sceneNameFromPath, sceneName, System.StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void SetActiveSceneIfLoaded(string sceneName)
    {
        Scene contentScene = SceneManager.GetSceneByName(sceneName);
        if (contentScene.IsValid() && contentScene.isLoaded)
        {
            SceneManager.SetActiveScene(contentScene);
            Debug.Log("SceneBootstrapLoader set active scene: " + sceneName);
        }
    }

    private void AlignEyeToContentSpawnPoint()
    {
        XREyeSpawnAligner aligner = FindObjectOfType<XREyeSpawnAligner>(true);
        if (aligner == null)
        {
            Debug.LogWarning("SceneBootstrapLoader could not find XREyeSpawnAligner after content scene switch.");
            return;
        }

        aligner.eyeSpawnPoint = null;
        aligner.RefreshSpawnPoint();
        aligner.BeginSceneSpawnAlignment();
    }

    private void AlignSelfContainedXRRootToSpawnPoint(string sceneName, string spawnPointName, string spawnPointId)
    {
        Scene scene = SceneManager.GetSceneByName(sceneName);
        if (!scene.IsValid() || !scene.isLoaded)
            return;

        Transform spawnPoint = ResolveSceneSpawnPoint(scene, spawnPointName, spawnPointId);
        Transform xrRoot = ResolveXRRoot(scene);
        if (spawnPoint == null || xrRoot == null)
        {
            Debug.LogWarning(
                "SceneBootstrapLoader could not align self-contained XR scene. scene=" + sceneName +
                ", spawnFound=" + (spawnPoint != null) +
                ", xrRootFound=" + (xrRoot != null));
            return;
        }

        CharacterController characterController = xrRoot.GetComponent<CharacterController>();
        bool characterControllerWasEnabled = characterController != null && characterController.enabled;
        if (characterController != null)
            characterController.enabled = false;

        xrRoot.SetPositionAndRotation(spawnPoint.position, spawnPoint.rotation);

        if (characterController != null)
            characterController.enabled = characterControllerWasEnabled;

        Debug.Log(
            "SceneBootstrapLoader aligned self-contained XR root. scene=" + sceneName +
            ", xrRoot=" + xrRoot.name +
            ", spawn=" + spawnPoint.name +
            ", position=" + spawnPoint.position +
            ", rotation=" + spawnPoint.eulerAngles);
    }

    private Transform ResolveSceneSpawnPoint(Scene scene, string spawnPointName, string spawnPointId)
    {
        SceneSpawnPoint[] spawnPoints = FindObjectsOfType<SceneSpawnPoint>(true);
        foreach (SceneSpawnPoint spawnPoint in spawnPoints)
        {
            if (spawnPoint == null || spawnPoint.gameObject.scene != scene)
                continue;

            if (!string.IsNullOrWhiteSpace(spawnPointId) && spawnPoint.MatchesSpawnId(spawnPointId))
                return spawnPoint.transform;

            if (!string.IsNullOrWhiteSpace(spawnPointName) &&
                string.Equals(spawnPoint.name, spawnPointName, System.StringComparison.OrdinalIgnoreCase))
                return spawnPoint.transform;
        }

        if (!string.IsNullOrWhiteSpace(spawnPointName))
        {
            GameObject[] roots = scene.GetRootGameObjects();
            foreach (GameObject root in roots)
            {
                Transform found = FindChildRecursive(root.transform, spawnPointName);
                if (found != null)
                    return found;
            }
        }

        return null;
    }

    private Transform ResolveXRRoot(Scene scene)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        foreach (GameObject root in roots)
        {
            if (root != null && root.name.Contains("XR Origin"))
                return root.transform;
        }

        foreach (GameObject root in roots)
        {
            Transform found = FindChildRecursive(root.transform, "XR Origin");
            if (found != null)
                return found;
        }

        return null;
    }

    private Transform FindChildRecursive(Transform root, string namePart)
    {
        if (root == null || string.IsNullOrWhiteSpace(namePart))
            return null;

        if (root.name.IndexOf(namePart, System.StringComparison.OrdinalIgnoreCase) >= 0)
            return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChildRecursive(root.GetChild(i), namePart);
            if (found != null)
                return found;
        }

        return null;
    }

    private void LogSceneVisibilityDiagnostics(string sceneName)
    {
        Scene scene = SceneManager.GetSceneByName(sceneName);
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogWarning("SceneBootstrapLoader diagnostics skipped because scene is not loaded: " + sceneName);
            return;
        }

        string rootSummary = "";
        GameObject[] roots = scene.GetRootGameObjects();
        foreach (GameObject root in roots)
        {
            if (root == null)
                continue;

            if (rootSummary.Length > 0)
                rootSummary += ", ";

            rootSummary += root.name + "(active=" + root.activeInHierarchy + ", pos=" + root.transform.position + ")";
        }

        int rendererCount = 0;
        int activeRendererCount = 0;
        Bounds rendererBounds = default;
        bool hasBounds = false;
        Renderer[] renderers = FindObjectsOfType<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || renderer.gameObject.scene != scene)
                continue;

            rendererCount++;
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
                continue;

            activeRendererCount++;
            if (!hasBounds)
            {
                rendererBounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                rendererBounds.Encapsulate(renderer.bounds);
            }
        }

        string cameraSummary = "";
        Camera[] cameras = FindObjectsOfType<Camera>(true);
        foreach (Camera camera in cameras)
        {
            if (camera == null || camera.gameObject.scene != scene)
                continue;

            if (cameraSummary.Length > 0)
                cameraSummary += ", ";

            cameraSummary += camera.name +
                "(enabled=" + camera.enabled +
                ", active=" + camera.gameObject.activeInHierarchy +
                ", tag=" + camera.tag +
                ", pos=" + camera.transform.position +
                ", rot=" + camera.transform.eulerAngles +
                ", cullingMask=" + camera.cullingMask + ")";
        }

        Transform xrRoot = ResolveXRRoot(scene);
        string xrRootSummary = xrRoot != null
            ? xrRoot.name + "(pos=" + xrRoot.position + ", rot=" + xrRoot.eulerAngles + ")"
            : "<none>";

        Debug.Log(
            "SceneBootstrapLoader diagnostics. scene=" + sceneName +
            ", roots=[" + rootSummary + "]" +
            ", renderers=" + rendererCount +
            ", activeRenderers=" + activeRendererCount +
            ", bounds=" + (hasBounds ? "center=" + rendererBounds.center + ", size=" + rendererBounds.size : "<none>") +
            ", cameras=[" + cameraSummary + "]" +
            ", xrRoot=" + xrRootSummary);
    }

    private void LogXRRuntimeOwnershipDiagnostics(string sceneName)
    {
        string trackedObjectSummary = "";
        Transform[] transforms = FindObjectsOfType<Transform>(true);
        foreach (Transform transform in transforms)
        {
            if (transform == null)
                continue;

            string objectName = transform.name;
            bool isTrackedName =
                objectName.Contains("XR Origin") ||
                objectName.Contains("Left Controller") ||
                objectName.Contains("Right Controller");

            if (!isTrackedName)
                continue;

            AppendObjectState(ref trackedObjectSummary, transform.gameObject);
        }

        string managerSummary = "";
        XRInteractionManager[] managers = FindObjectsOfType<XRInteractionManager>(true);
        foreach (XRInteractionManager manager in managers)
        {
            if (manager != null)
                AppendObjectState(ref managerSummary, manager.gameObject);
        }

        string eventSystemSummary = "";
        EventSystem[] eventSystems = FindObjectsOfType<EventSystem>(true);
        foreach (EventSystem eventSystem in eventSystems)
        {
            if (eventSystem != null)
                AppendObjectState(ref eventSystemSummary, eventSystem.gameObject);
        }

        string cameraSummary = "";
        Camera[] cameras = FindObjectsOfType<Camera>(true);
        foreach (Camera camera in cameras)
        {
            if (camera == null)
                continue;

            AppendObjectState(
                ref cameraSummary,
                camera.gameObject,
                ", enabled=" + camera.enabled + ", tag=" + camera.tag);
        }

        Debug.Log(
            "SceneBootstrapLoader XR ownership diagnostics. targetScene=" + sceneName +
            ", selfContainedMode=" + selfContainedXRModeActive +
            ", trackedObjects=[" + trackedObjectSummary + "]" +
            ", managers=[" + managerSummary + "]" +
            ", eventSystems=[" + eventSystemSummary + "]" +
            ", cameras=[" + cameraSummary + "]");
    }

    private void AppendObjectState(ref string summary, GameObject target, string extra = "")
    {
        if (target == null)
            return;

        if (summary.Length > 0)
            summary += ", ";

        summary += target.name +
            "(scene=" + target.scene.name +
            ", activeSelf=" + target.activeSelf +
            ", activeInHierarchy=" + target.activeInHierarchy +
            extra +
            ")";
    }

    private void BindInteractionManagersIfNeeded()
    {
        if (!autoBindInteractionManagers)
            return;

        if (IsCurrentContentSelfContainedXR())
            return;

        XRInteractionManager manager = ResolveSystemInteractionManager();
        if (manager == null)
        {
            Debug.LogWarning("SceneBootstrapLoader could not find XRInteractionManager to bind.");
            return;
        }

        int boundCount = 0;
        UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable[] interactables = FindObjectsOfType<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>(true);
        foreach (UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable interactable in interactables)
        {
            if (interactable == null || interactable.interactionManager != null)
                continue;

            if (IsSelfContainedXRContentScene(interactable.gameObject.scene.name))
                continue;

            interactable.interactionManager = manager;
            boundCount++;
            Debug.Log("SceneBootstrapLoader bound XRInteractionManager to " + interactable.name);
        }

        Debug.Log("SceneBootstrapLoader interaction bind complete. manager=" + manager.name + ", boundCount=" + boundCount);
    }

    private void EnforceRuntimeSceneArchitecture()
    {
        if (IsCurrentContentSelfContainedXR())
            return;

        if (disableLegacyInputModules)
            DisableLegacyInputModules();

        if (enforceSingleEventSystem)
            EnforceSingleEventSystem();

        if (disableExtraInteractionManagers)
            EnforceSingleInteractionManager();
    }

    private void DisableLegacyInputModules()
    {
        BaseInputModule[] inputModules = FindObjectsOfType<BaseInputModule>(true);
        foreach (BaseInputModule inputModule in inputModules)
        {
            if (inputModule == null)
                continue;

            if (IsSelfContainedXRContentScene(inputModule.gameObject.scene.name))
                continue;

            string moduleTypeName = inputModule.GetType().Name;
            if (moduleTypeName == "StandaloneInputModule" || moduleTypeName == "TouchInputModule")
            {
                inputModule.enabled = false;
                Debug.LogError(
                    "Disabled legacy UI input module. Scene=" + inputModule.gameObject.scene.name +
                    ", object=" + inputModule.name +
                    ", module=" + moduleTypeName +
                    ". Use InputSystemUIInputModule in TemplateSystems only.");
            }
        }
    }

    private void EnforceSingleEventSystem()
    {
        EventSystem[] eventSystems = FindObjectsOfType<EventSystem>(true);
        EventSystem keeper = null;

        foreach (EventSystem eventSystem in eventSystems)
        {
            if (eventSystem == null)
                continue;

            if (IsSelfContainedXRContentScene(eventSystem.gameObject.scene.name))
                continue;

            if (keeper == null ||
                string.Equals(eventSystem.gameObject.scene.name, systemsSceneName, System.StringComparison.OrdinalIgnoreCase))
            {
                keeper = eventSystem;
            }
        }

        foreach (EventSystem eventSystem in eventSystems)
        {
            if (eventSystem == null || eventSystem == keeper)
                continue;

            if (IsSelfContainedXRContentScene(eventSystem.gameObject.scene.name))
                continue;

            eventSystem.enabled = false;
            Debug.LogError(
                "Disabled duplicate EventSystem. Scene=" + eventSystem.gameObject.scene.name +
                ", object=" + eventSystem.name +
                ". Content scenes must not include EventSystem objects.");
        }
    }

    private void EnforceSingleInteractionManager()
    {
        XRInteractionManager keeper = ResolveSystemInteractionManager();
        if (keeper == null)
            return;

        XRInteractionManager[] managers = FindObjectsOfType<XRInteractionManager>(true);
        foreach (XRInteractionManager manager in managers)
        {
            if (manager == null || manager == keeper)
                continue;

            if (IsSelfContainedXRContentScene(manager.gameObject.scene.name))
                continue;

            manager.enabled = false;
            Debug.LogError(
                "Disabled duplicate XRInteractionManager. Scene=" + manager.gameObject.scene.name +
                ", object=" + manager.name +
                ". Content scenes must use the system manager from TemplateSystems.");
        }
    }

    private XRInteractionManager ResolveSystemInteractionManager()
    {
        XRInteractionManager[] managers = FindObjectsOfType<XRInteractionManager>(true);
        XRInteractionManager fallback = null;

        foreach (XRInteractionManager manager in managers)
        {
            if (manager == null)
                continue;

            if (fallback == null)
                fallback = manager;

            if (string.Equals(manager.gameObject.scene.name, systemsSceneName, System.StringComparison.OrdinalIgnoreCase))
                return manager;
        }

        return fallback;
    }

    private bool IsCurrentContentSelfContainedXR()
    {
        return IsSelfContainedXRContentScene(currentContentSceneName);
    }

    private bool IsSelfContainedXRContentScene(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName) || selfContainedXRContentSceneNames == null)
            return false;

        foreach (string selfContainedSceneName in selfContainedXRContentSceneNames)
        {
            if (string.IsNullOrWhiteSpace(selfContainedSceneName))
                continue;

            if (string.Equals(sceneName.Trim(), selfContainedSceneName.Trim(), System.StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void ConfigureSelfContainedXRMode(bool enabled)
    {
        if (!suspendSystemsForSelfContainedXRContent)
            return;

        if (enabled)
            SuspendSystemXRObjects();
        else
            RestoreSystemXRObjects();
    }

    private void SuspendSystemXRObjects()
    {
        if (selfContainedXRModeActive)
            return;

        Scene systemsScene = SceneManager.GetSceneByName(systemsSceneName);
        if (!systemsScene.IsValid() || !systemsScene.isLoaded)
            return;

        List<GameObject> candidates = new List<GameObject>();
        GameObject[] roots = systemsScene.GetRootGameObjects();
        foreach (GameObject root in roots)
        {
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform transform in transforms)
            {
                if (transform == null || transform.gameObject == null)
                    continue;

                if (ShouldSuspendSystemObject(transform.gameObject))
                    candidates.Add(transform.gameObject);
            }
        }

        for (int i = candidates.Count - 1; i >= 0; i--)
        {
            if (HasSuspendedAncestor(candidates[i].transform, candidates))
                candidates.RemoveAt(i);
        }

        foreach (GameObject candidate in candidates)
        {
            if (candidate == null || suspendedSystemObjectStates.ContainsKey(candidate))
                continue;

            suspendedSystemObjectStates.Add(candidate, candidate.activeSelf);
            candidate.SetActive(false);
            Debug.Log("SceneBootstrapLoader suspended system XR object for self-contained content: " + candidate.name);
        }

        selfContainedXRModeActive = true;
    }

    private void RestoreSystemXRObjects()
    {
        if (!selfContainedXRModeActive && suspendedSystemObjectStates.Count == 0)
            return;

        foreach (KeyValuePair<GameObject, bool> entry in suspendedSystemObjectStates)
        {
            if (entry.Key == null)
                continue;

            entry.Key.SetActive(entry.Value);
            Debug.Log("SceneBootstrapLoader restored system XR object: " + entry.Key.name);
        }

        suspendedSystemObjectStates.Clear();
        selfContainedXRModeActive = false;
    }

    private bool ShouldSuspendSystemObject(GameObject candidate)
    {
        if (candidate == null || !string.Equals(candidate.scene.name, systemsSceneName, System.StringComparison.OrdinalIgnoreCase))
            return false;

        string candidateName = candidate.name;
        if (candidateName.Contains("XR Origin") ||
            string.Equals(candidateName, "XR Interaction Manager", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(candidateName, "EventSystem", System.StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (candidate.GetComponent<XRInteractionManager>() != null || candidate.GetComponent<EventSystem>() != null)
            return true;

        Camera camera = candidate.GetComponent<Camera>();
        return camera != null && candidate.CompareTag("MainCamera");
    }

    private bool HasSuspendedAncestor(Transform transform, List<GameObject> candidates)
    {
        Transform parent = transform.parent;
        while (parent != null)
        {
            if (candidates.Contains(parent.gameObject))
                return true;

            parent = parent.parent;
        }

        return false;
    }
}
