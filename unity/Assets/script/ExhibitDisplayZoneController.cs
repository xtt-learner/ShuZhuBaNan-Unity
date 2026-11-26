using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

public class ExhibitDisplayZoneController : MonoBehaviour
{
    public enum DisplayZoneFullscreenTarget
    {
        None,
        Model
    }

    public static ExhibitDisplayZoneController Instance { get; private set; }

    [Header("Placement")]
    public UnityEngine.Camera targetCamera;
    public float displayDistance = 2.0f;
    public float verticalOffset = -0.15f;
    public float sideOffset = 0f;
    public bool faceUserOnShow = true;

    [Header("Panel")]
    public Vector2 panelSize = new Vector2(1180f, 720f);
    public float panelScale = 0.00145f;
    public Color backgroundColor = new Color(0.045f, 0.055f, 0.065f, 0.92f);
    public Color imageFrameColor = new Color(0.08f, 0.095f, 0.11f, 0.95f);
    public string noContentText = "\u6682\u65e0\u5c55\u793a\u8d44\u6e90";
    public string noImageText = "\u6682\u65e0\u56fe\u7247";
    public string modelHintText = "\u6a21\u578b\u5c55\u793a\u533a";

    [Header("Text")]
    public TMP_FontAsset panelFontAsset;
    public string resourcesFontPath = "Fonts/NotoSansSC-Regular";

    [Header("Model")]
    public int modelRenderTextureWidth = 1024;
    public int modelRenderTextureHeight = 1024;
    public Vector3 modelStageWorldPosition = new Vector3(10000f, 10000f, 10000f);
    public float modelCameraDistance = 4f;
    public float modelCameraOrthographicSize = 1.25f;
    public float modelFitSize = 1.55f;
    public Color modelBackgroundColor = new Color(0.03f, 0.035f, 0.04f, 1f);
    public Vector3 modelLightLocalEulerAngles = new Vector3(35f, -35f, 0f);
    public float modelLightIntensity = 1.2f;
    public Vector3 fallbackModelScale = new Vector3(0.35f, 0.35f, 0.35f);
    public bool rotateModelSlowly = true;
    public float modelRotationSpeed = 20f;
    public Vector3 modelShowcaseBaseEulerAngles = new Vector3(-24f, 0f, 0f);
    public float modelPitchSwingAmplitude = 10f;
    public float modelPitchSwingSpeed = 0.45f;
    public float modelRollSwingAmplitude = 4f;
    public float modelRollSwingSpeed = 0.28f;
    public bool disableModelCollidersInViewer = true;

    [Header("Interaction")]
    public bool addCloseButtonCollider = true;
    public Vector3 closeButtonColliderSize = new Vector3(190f, 74f, 20f);
    public bool addModelExpandCollider = true;
    public Vector3 modelAreaColliderSize = new Vector3(430f, 250f, 20f);
    public float fullscreenDisplayDistance = 1.2f;
    public float fullscreenVerticalOffset = -0.02f;
    public float fullscreenPanelScale = 0.0021f;
    public bool enableFullscreenJoystickRotation = true;
    public bool useInputSystemJoystickFallback = true;
    public float fullscreenJoystickDeadZone = 0.18f;
    public float fullscreenJoystickYawSpeed = 120f;
    public float fullscreenJoystickPitchSpeed = 80f;
    public float fullscreenMinPitch = -80f;
    public float fullscreenMaxPitch = 80f;
    public float expandInputDelayAfterShow = 0.45f;

    private GameObject zoneRoot;
    private GameObject panelRoot;
    private Transform modelStageRoot;
    private Transform modelPivot;
    private Camera modelCamera;
    private Light modelLight;
    private RenderTexture modelRenderTexture;
    private TMP_Text titleText;
    private TMP_Text idText;
    private TMP_Text descriptionText;
    private TMP_Text statusText;
    private TMP_Text imagePlaceholderText;
    private TMP_Text modelPlaceholderText;
    private RawImage displayImage;
    private RawImage modelRenderImage;
    private RectTransform imageFrameRect;
    private RectTransform modelFrameRect;
    private RectTransform titleRect;
    private RectTransform idRect;
    private RectTransform descriptionRect;
    private RectTransform statusRect;
    private RectTransform closeButtonRect;
    private GameObject currentModel;
    private GameObject currentModelPivot;
    private ExhibitItem currentItem;
    private TMP_FontAsset runtimeFontAsset;
    private float currentModelShowcaseTime;
    private DisplayZoneFullscreenTarget fullscreenTarget;
    private Vector3 fullscreenModelEulerAngles;
    private float nextAllowedExpandInputTime;

    public bool IsModelFullscreenActive
    {
        get
        {
            return zoneRoot != null &&
                zoneRoot.activeInHierarchy &&
                fullscreenTarget == DisplayZoneFullscreenTarget.Model &&
                currentModel != null;
        }
    }

    public static bool IsModelRotationInputCaptured
    {
        get
        {
            return Instance != null &&
                Instance.IsModelFullscreenActive &&
                Instance.enableFullscreenJoystickRotation;
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        EnsureZone();
        Hide();
    }

    private void Update()
    {
        if (IsModelFullscreenActive && enableFullscreenJoystickRotation)
        {
            ApplyFullscreenJoystickRotation();
            return;
        }

        if (rotateModelSlowly && currentModel != null)
        {
            Transform rotateTarget = currentModelPivot != null ? currentModelPivot.transform : currentModel.transform;
            currentModelShowcaseTime += Time.deltaTime;

            float yaw = currentModelShowcaseTime * modelRotationSpeed;
            float pitch = modelShowcaseBaseEulerAngles.x +
                Mathf.Sin(currentModelShowcaseTime * modelPitchSwingSpeed * Mathf.PI * 2f) * modelPitchSwingAmplitude;
            float roll = modelShowcaseBaseEulerAngles.z +
                Mathf.Cos(currentModelShowcaseTime * modelRollSwingSpeed * Mathf.PI * 2f) * modelRollSwingAmplitude;

            rotateTarget.localRotation = Quaternion.Euler(
                pitch,
                modelShowcaseBaseEulerAngles.y + yaw,
                roll);
        }
    }

    private void OnDestroy()
    {
        if (modelRenderTexture != null)
        {
            modelRenderTexture.Release();
            Destroy(modelRenderTexture);
            modelRenderTexture = null;
        }
    }

    public static ExhibitDisplayZoneController GetOrCreate()
    {
        if (Instance != null)
            return Instance;

        ExhibitDisplayZoneController existing = FindObjectOfType<ExhibitDisplayZoneController>(true);
        if (existing != null)
            return existing;

        GameObject systemObject = new GameObject("ExhibitDisplayZoneSystem");
        return systemObject.AddComponent<ExhibitDisplayZoneController>();
    }

    public static void ShowFor(ExhibitItem item)
    {
        GetOrCreate().Show(item);
    }

    public static void HideActive()
    {
        if (Instance != null)
            Instance.Hide();
    }

    public void Show(ExhibitItem item)
    {
        currentItem = item;
        EnsureZone();
        ClearModel();
        fullscreenTarget = DisplayZoneFullscreenTarget.None;
        nextAllowedExpandInputTime = Time.unscaledTime + Mathf.Max(0f, expandInputDelayAfterShow);
        ApplyPanelLayout();
        PlaceZone();

        string exhibitName = item != null && !string.IsNullOrWhiteSpace(item.exhibitName)
            ? item.exhibitName
            : "\u672a\u547d\u540d\u5c55\u54c1";
        string exhibitId = item != null && !string.IsNullOrWhiteSpace(item.exhibitId)
            ? item.exhibitId
            : "-";
        string description = item != null && !string.IsNullOrWhiteSpace(item.description)
            ? item.description
            : "\u6682\u65e0\u5c55\u54c1\u63cf\u8ff0\u3002";

        titleText.text = exhibitName;
        idText.text = "ExhibitName: " + exhibitName;
        descriptionText.text = description;

        ApplyImage(item);
        ApplyModel(item);

        bool hasAnyContent = HasImage(item) || HasModel(item);
        statusText.text = hasAnyContent ? "\u5c55\u793a\u533a\u5df2\u66f4\u65b0" : noContentText;

        zoneRoot.SetActive(true);
        Debug.Log(
            "Exhibit display zone shown. exhibit_id=" + exhibitId +
            ", exhibit_name=" + exhibitName +
            ", hasImage=" + HasImage(item) +
            ", hasModel=" + HasModel(item));
    }

    public void Hide()
    {
        ClearModel();
        fullscreenTarget = DisplayZoneFullscreenTarget.None;
        ApplyPanelLayout();

        if (zoneRoot != null)
            zoneRoot.SetActive(false);

        currentItem = null;
    }

    public void ToggleFullscreen(DisplayZoneFullscreenTarget target)
    {
        if (target == DisplayZoneFullscreenTarget.Model && currentModel == null)
            return;

        if (target == DisplayZoneFullscreenTarget.Model &&
            fullscreenTarget == DisplayZoneFullscreenTarget.None &&
            Time.unscaledTime < nextAllowedExpandInputTime)
        {
            Debug.Log("Exhibit display zone ignored early expand input after show.");
            return;
        }

        fullscreenTarget = fullscreenTarget == target ? DisplayZoneFullscreenTarget.None : target;
        if (fullscreenTarget == DisplayZoneFullscreenTarget.Model)
            CaptureCurrentModelRotationForFullscreen();

        ApplyPanelLayout();
        PlaceZone();

        Debug.Log("Exhibit display zone fullscreen changed. target=" + fullscreenTarget);
    }

    private void PlaceZone()
    {
        UnityEngine.Camera cameraToUse = ResolveCamera();
        if (cameraToUse == null)
            return;

        Transform cameraTransform = cameraToUse.transform;
        Vector3 forward = cameraTransform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
            forward = cameraTransform.forward;
        forward.Normalize();

        Vector3 right = cameraTransform.right;
        right.y = 0f;
        if (right.sqrMagnitude > 0.0001f)
            right.Normalize();

        zoneRoot.transform.SetParent(null, true);
        float resolvedDisplayDistance = fullscreenTarget == DisplayZoneFullscreenTarget.None
            ? displayDistance
            : fullscreenDisplayDistance;
        float resolvedVerticalOffset = fullscreenTarget == DisplayZoneFullscreenTarget.None
            ? verticalOffset
            : fullscreenVerticalOffset;

        zoneRoot.transform.position =
            cameraTransform.position +
            forward * resolvedDisplayDistance +
            right * sideOffset +
            Vector3.up * resolvedVerticalOffset;

        if (faceUserOnShow)
        {
            Vector3 lookDirection = zoneRoot.transform.position - cameraTransform.position;
            lookDirection.y = 0f;
            if (lookDirection.sqrMagnitude > 0.0001f)
                zoneRoot.transform.rotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
        }
    }

    private UnityEngine.Camera ResolveCamera()
    {
        if (targetCamera != null)
            return targetCamera;

        targetCamera = UnityEngine.Camera.main;
        if (targetCamera == null)
            Debug.LogWarning("ExhibitDisplayZoneController could not find Camera.main.");

        return targetCamera;
    }

    private void EnsureZone()
    {
        if (zoneRoot != null)
            return;

        zoneRoot = new GameObject("ExhibitDisplayZone");
        zoneRoot.transform.SetParent(transform, false);

        panelRoot = new GameObject("DisplayPanel");
        panelRoot.transform.SetParent(zoneRoot.transform, false);
        panelRoot.transform.localScale = Vector3.one * panelScale;

        Canvas canvas = panelRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        CanvasScaler scaler = panelRoot.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 12f;

        panelRoot.AddComponent<GraphicRaycaster>();
        panelRoot.AddComponent<TrackedDeviceGraphicRaycaster>();

        RectTransform canvasRect = panelRoot.GetComponent<RectTransform>();
        canvasRect.sizeDelta = panelSize;

        Image background = CreateImage(panelRoot.transform, "Background", backgroundColor);
        Stretch(background.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        Image accent = CreateImage(panelRoot.transform, "AccentBar", new Color(0.12f, 0.55f, 0.88f, 1f));
        Anchor(accent.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -5f), new Vector2(0f, 0f));

        titleText = CreateText(panelRoot.transform, "Title", "\u8bf7\u9009\u62e9\u5c55\u54c1", 48, FontStyles.Bold, TextAlignmentOptions.Left);
        titleRect = titleText.GetComponent<RectTransform>();
        Anchor(titleRect, new Vector2(0f, 1f), new Vector2(0.62f, 1f), new Vector2(38f, -88f), new Vector2(-20f, -24f));

        idText = CreateText(panelRoot.transform, "ExhibitId", "ExhibitName: -", 22, FontStyles.Normal, TextAlignmentOptions.Left);
        idRect = idText.GetComponent<RectTransform>();
        Anchor(idRect, new Vector2(0f, 1f), new Vector2(0.62f, 1f), new Vector2(40f, -124f), new Vector2(-20f, -92f));

        descriptionText = CreateText(panelRoot.transform, "Description", "\u6682\u65e0\u5c55\u54c1\u63cf\u8ff0\u3002", 27, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        descriptionRect = descriptionText.GetComponent<RectTransform>();
        Anchor(descriptionRect, new Vector2(0f, 0f), new Vector2(0.48f, 1f), new Vector2(40f, 104f), new Vector2(-26f, -160f));

        statusText = CreateText(panelRoot.transform, "Status", "\u5f85\u9009\u62e9", 24, FontStyles.Normal, TextAlignmentOptions.Left);
        statusRect = statusText.GetComponent<RectTransform>();
        Anchor(statusRect, new Vector2(0f, 0f), new Vector2(0.62f, 0f), new Vector2(40f, 32f), new Vector2(-26f, 82f));

        CreateImageArea();
        CreateModelArea();
        EnsureModelRenderStage();

        Button closeButton = CreateButton(panelRoot.transform, "CloseButton", "\u5173\u95ed");
        closeButtonRect = closeButton.GetComponent<RectTransform>();
        Anchor(closeButtonRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-214f, -96f), new Vector2(-36f, -28f));
        closeButton.onClick.AddListener(OnCloseClicked);
        AddCloseInteractable(closeButton.gameObject);
        ApplyPanelLayout();
    }

    private void CreateImageArea()
    {
        GameObject frameObject = new GameObject("ImageFrame");
        frameObject.transform.SetParent(panelRoot.transform, false);
        Image frame = frameObject.AddComponent<Image>();
        frame.color = imageFrameColor;
        imageFrameRect = frame.GetComponent<RectTransform>();
        Anchor(imageFrameRect, new Vector2(0.50f, 0.51f), new Vector2(0.97f, 0.90f), new Vector2(0f, 0f), new Vector2(0f, 0f));

        GameObject rawImageObject = new GameObject("DisplayImage");
        rawImageObject.transform.SetParent(frameObject.transform, false);
        displayImage = rawImageObject.AddComponent<RawImage>();
        displayImage.color = Color.white;
        Stretch(displayImage.GetComponent<RectTransform>(), 14f, 14f, 14f, 14f);

        imagePlaceholderText = CreateText(frameObject.transform, "ImagePlaceholder", noImageText, 28, FontStyles.Normal, TextAlignmentOptions.Center);
        Stretch(imagePlaceholderText.GetComponent<RectTransform>(), 24f, 24f, 24f, 24f);
    }

    private void CreateModelArea()
    {
        GameObject modelFrameObject = new GameObject("ModelFrame");
        modelFrameObject.transform.SetParent(panelRoot.transform, false);
        Image frame = modelFrameObject.AddComponent<Image>();
        frame.color = new Color(0.065f, 0.075f, 0.085f, 0.82f);
        modelFrameRect = frame.GetComponent<RectTransform>();
        Anchor(modelFrameRect, new Vector2(0.50f, 0.10f), new Vector2(0.97f, 0.48f), new Vector2(0f, 0f), new Vector2(0f, 0f));

        GameObject rawImageObject = new GameObject("ModelRenderImage");
        rawImageObject.transform.SetParent(modelFrameObject.transform, false);
        modelRenderImage = rawImageObject.AddComponent<RawImage>();
        modelRenderImage.color = Color.white;
        Stretch(modelRenderImage.GetComponent<RectTransform>(), 14f, 14f, 14f, 14f);

        modelPlaceholderText = CreateText(modelFrameObject.transform, "ModelPlaceholder", modelHintText, 28, FontStyles.Normal, TextAlignmentOptions.Center);
        Stretch(modelPlaceholderText.GetComponent<RectTransform>(), 24f, 24f, 24f, 24f);

        AddExpandInteractable(modelFrameObject, DisplayZoneFullscreenTarget.Model, modelAreaColliderSize);
    }

    private void ApplyImage(ExhibitItem item)
    {
        Texture texture = item != null ? item.displayImage : null;
        bool showImage = ShouldShowImage(item);

        displayImage.texture = showImage ? texture : null;
        displayImage.enabled = showImage;
        imagePlaceholderText.gameObject.SetActive(!showImage);
        imagePlaceholderText.text = showImage ? string.Empty : noImageText;
    }

    private void ApplyModel(ExhibitItem item)
    {
        GameObject prefab = ResolveModelPrefab(item);
        bool showModel = ShouldShowModel(item);

        if (!showModel)
        {
            if (modelRenderImage != null)
                modelRenderImage.enabled = false;

            modelPlaceholderText.gameObject.SetActive(true);
            modelPlaceholderText.text = prefab == null ? "\u6682\u65e0\u6a21\u578b" : modelHintText;
            return;
        }

        EnsureModelRenderStage();
        ClearModel();
        currentModelShowcaseTime = 0f;
        fullscreenModelEulerAngles = modelShowcaseBaseEulerAngles;

        currentModelPivot = new GameObject("ModelRenderPivot");
        currentModelPivot.transform.SetParent(modelPivot, false);
        currentModelPivot.transform.localPosition = Vector3.zero;
        currentModelPivot.transform.localRotation = Quaternion.Euler(modelShowcaseBaseEulerAngles);
        currentModelPivot.transform.localScale = Vector3.one;

        currentModel = Instantiate(prefab, currentModelPivot.transform);
        currentModel.name = prefab.name + "_DisplayInstance";
        currentModel.transform.localPosition = item.displayModelLocalPosition;
        currentModel.transform.localRotation = Quaternion.Euler(item.displayModelLocalEulerAngles);
        currentModel.transform.localScale = item.displayModelLocalScale == Vector3.zero
            ? fallbackModelScale
            : item.displayModelLocalScale;

        if (disableModelCollidersInViewer)
            DisableColliders(currentModel);

        FitCurrentModelToRenderStage();

        if (modelRenderImage != null)
        {
            modelRenderImage.texture = modelRenderTexture;
            modelRenderImage.enabled = true;
        }

        modelPlaceholderText.gameObject.SetActive(false);
        Debug.Log("Exhibit display zone rendered model in UI. prefab=" + prefab.name);
    }

    private GameObject ResolveModelPrefab(ExhibitItem item)
    {
        if (item == null)
            return null;

        if (item.displayModelPrefab != null)
            return item.displayModelPrefab;

        return item.viewerPrefab;
    }

    private bool HasImage(ExhibitItem item)
    {
        return ShouldShowImage(item);
    }

    private bool HasModel(ExhibitItem item)
    {
        return ShouldShowModel(item);
    }

    private bool ShouldShowImage(ExhibitItem item)
    {
        if (item == null || item.displayImage == null)
            return false;

        return item.displayType == ExhibitItem.ExhibitDisplayType.None ||
            item.displayType == ExhibitItem.ExhibitDisplayType.Image ||
            item.displayType == ExhibitItem.ExhibitDisplayType.ImageAndModel ||
            ResolveModelPrefab(item) == null;
    }

    private bool ShouldShowModel(ExhibitItem item)
    {
        if (item == null || ResolveModelPrefab(item) == null)
            return false;

        return item.displayType == ExhibitItem.ExhibitDisplayType.None ||
            item.displayType == ExhibitItem.ExhibitDisplayType.Model ||
            item.displayType == ExhibitItem.ExhibitDisplayType.ImageAndModel ||
            item.displayImage == null;
    }

    private void ClearModel()
    {
        if (currentModel != null)
        {
            Destroy(currentModel);
            currentModel = null;
        }

        if (currentModelPivot != null)
        {
            Destroy(currentModelPivot);
            currentModelPivot = null;
        }

        currentModelShowcaseTime = 0f;

        if (modelRenderImage != null)
            modelRenderImage.enabled = false;
    }

    private void OnCloseClicked()
    {
        Debug.Log("Exhibit display zone close clicked.");
        Hide();

        if (ExhibitViewerManager.Instance != null)
            ExhibitViewerManager.Instance.CloseCurrent();
    }

    private Image CreateImage(Transform parent, string objectName, Color color)
    {
        GameObject imageObject = new GameObject(objectName);
        imageObject.transform.SetParent(parent, false);
        Image image = imageObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    private TMP_Text CreateText(Transform parent, string objectName, string text, int fontSize, FontStyles style, TextAlignmentOptions alignment)
    {
        GameObject textObject = new GameObject(objectName);
        textObject.transform.SetParent(parent, false);

        TextMeshProUGUI tmpText = textObject.AddComponent<TextMeshProUGUI>();
        ApplyPanelFont(tmpText);
        tmpText.text = text;
        tmpText.fontSize = fontSize;
        tmpText.fontStyle = style;
        tmpText.alignment = alignment;
        tmpText.color = Color.white;
        tmpText.enableWordWrapping = true;
        tmpText.overflowMode = TextOverflowModes.Ellipsis;
        tmpText.raycastTarget = false;
        return tmpText;
    }

    private Button CreateButton(Transform parent, string objectName, string label)
    {
        GameObject buttonObject = new GameObject(objectName);
        buttonObject.transform.SetParent(parent, false);

        Image image = buttonObject.AddComponent<Image>();
        image.color = new Color(0.14f, 0.42f, 0.66f, 1f);

        Button button = buttonObject.AddComponent<Button>();
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(0.14f, 0.42f, 0.66f, 1f);
        colors.highlightedColor = new Color(0.18f, 0.55f, 0.85f, 1f);
        colors.pressedColor = new Color(0.08f, 0.28f, 0.45f, 1f);
        colors.selectedColor = colors.highlightedColor;
        button.colors = colors;

        TMP_Text labelText = CreateText(buttonObject.transform, "Label", label, 24, FontStyles.Bold, TextAlignmentOptions.Center);
        Stretch(labelText.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        return button;
    }

    private void AddCloseInteractable(GameObject buttonObject)
    {
        if (!addCloseButtonCollider || buttonObject == null)
            return;

        DisplayZoneCloseProxy closeProxy = buttonObject.GetComponent<DisplayZoneCloseProxy>();
        if (closeProxy == null)
            closeProxy = buttonObject.AddComponent<DisplayZoneCloseProxy>();

        BoxCollider collider = buttonObject.GetComponent<BoxCollider>();
        if (collider == null)
            collider = buttonObject.AddComponent<BoxCollider>();

        collider.size = closeButtonColliderSize;
        collider.center = Vector3.zero;
        collider.isTrigger = false;

        UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable interactable = buttonObject.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();
        if (interactable == null)
            interactable = buttonObject.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();

        XRInteractionManager manager = FindObjectOfType<XRInteractionManager>(true);
        if (manager != null)
            interactable.interactionManager = manager;

        interactable.selectEntered.AddListener(_ => closeProxy.TriggerClose());
    }

    private void AddExpandInteractable(GameObject targetObject, DisplayZoneFullscreenTarget target, Vector3 colliderSize)
    {
        if (!addModelExpandCollider || targetObject == null)
            return;

        DisplayZoneExpandProxy expandProxy = targetObject.GetComponent<DisplayZoneExpandProxy>();
        if (expandProxy == null)
            expandProxy = targetObject.AddComponent<DisplayZoneExpandProxy>();

        expandProxy.controller = this;
        expandProxy.target = target;

        BoxCollider collider = targetObject.GetComponent<BoxCollider>();
        if (collider == null)
            collider = targetObject.AddComponent<BoxCollider>();

        collider.size = colliderSize;
        collider.center = Vector3.zero;
        collider.isTrigger = false;

        UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable interactable = targetObject.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();
        if (interactable == null)
            interactable = targetObject.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();

        XRInteractionManager manager = FindObjectOfType<XRInteractionManager>(true);
        if (manager != null)
            interactable.interactionManager = manager;

        interactable.selectEntered.AddListener(_ => expandProxy.TriggerExpand());
    }

    private void ApplyPanelLayout()
    {
        if (panelRoot != null)
            panelRoot.transform.localScale = Vector3.one * (fullscreenTarget == DisplayZoneFullscreenTarget.None ? panelScale : fullscreenPanelScale);

        bool modelFullscreen = fullscreenTarget == DisplayZoneFullscreenTarget.Model;

        if (titleText != null)
        {
            titleText.gameObject.SetActive(true);
            if (modelFullscreen)
                Anchor(titleRect, new Vector2(0f, 1f), new Vector2(0.74f, 1f), new Vector2(38f, -82f), new Vector2(-20f, -24f));
            else
                Anchor(titleRect, new Vector2(0f, 1f), new Vector2(0.62f, 1f), new Vector2(38f, -88f), new Vector2(-20f, -24f));
        }

        if (idText != null)
        {
            idText.gameObject.SetActive(true);
            if (modelFullscreen)
                Anchor(idRect, new Vector2(0f, 1f), new Vector2(0.74f, 1f), new Vector2(40f, -118f), new Vector2(-20f, -86f));
            else
                Anchor(idRect, new Vector2(0f, 1f), new Vector2(0.62f, 1f), new Vector2(40f, -124f), new Vector2(-20f, -92f));
        }

        if (descriptionText != null)
        {
            descriptionText.gameObject.SetActive(true);
            if (modelFullscreen)
                Anchor(descriptionRect, new Vector2(0f, 0f), new Vector2(0.35f, 1f), new Vector2(40f, 104f), new Vector2(-20f, -150f));
            else
                Anchor(descriptionRect, new Vector2(0f, 0f), new Vector2(0.48f, 1f), new Vector2(40f, 104f), new Vector2(-26f, -160f));
        }

        if (statusText != null)
        {
            statusText.gameObject.SetActive(true);
            if (modelFullscreen)
                Anchor(statusRect, new Vector2(0f, 0f), new Vector2(0.35f, 0f), new Vector2(40f, 32f), new Vector2(-20f, 82f));
            else
                Anchor(statusRect, new Vector2(0f, 0f), new Vector2(0.62f, 0f), new Vector2(40f, 32f), new Vector2(-26f, 82f));
        }

        if (imageFrameRect != null)
        {
            Anchor(imageFrameRect, new Vector2(0.50f, 0.51f), new Vector2(0.97f, 0.90f), new Vector2(0f, 0f), new Vector2(0f, 0f));
            imageFrameRect.gameObject.SetActive(fullscreenTarget == DisplayZoneFullscreenTarget.None);
        }

        if (modelFrameRect != null)
        {
            if (modelFullscreen)
                Anchor(modelFrameRect, new Vector2(0.37f, 0.10f), new Vector2(0.97f, 0.84f), new Vector2(0f, 0f), new Vector2(0f, 0f));
            else
                Anchor(modelFrameRect, new Vector2(0.50f, 0.10f), new Vector2(0.97f, 0.48f), new Vector2(0f, 0f), new Vector2(0f, 0f));

            modelFrameRect.gameObject.SetActive(true);
            SyncModelExpandColliderWithFrame();
        }

        if (closeButtonRect != null)
            Anchor(closeButtonRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-214f, -96f), new Vector2(-36f, -28f));
    }

    private void SyncModelExpandColliderWithFrame()
    {
        if (!addModelExpandCollider || modelFrameRect == null)
            return;

        BoxCollider collider = modelFrameRect.GetComponent<BoxCollider>();
        if (collider == null)
            return;

        Vector2 rectSize = modelFrameRect.rect.size;
        if (rectSize.x <= 0f || rectSize.y <= 0f)
        {
            collider.size = modelAreaColliderSize;
            collider.center = Vector3.zero;
            return;
        }

        collider.size = new Vector3(
            Mathf.Max(1f, rectSize.x),
            Mathf.Max(1f, rectSize.y),
            Mathf.Max(1f, modelAreaColliderSize.z));
        collider.center = Vector3.zero;
    }

    private void CaptureCurrentModelRotationForFullscreen()
    {
        Transform rotateTarget = currentModelPivot != null ? currentModelPivot.transform : (currentModel != null ? currentModel.transform : null);
        if (rotateTarget == null)
            return;

        fullscreenModelEulerAngles = NormalizeEulerAngles(rotateTarget.localEulerAngles);
    }

    private void ApplyFullscreenJoystickRotation()
    {
        Transform rotateTarget = currentModelPivot != null ? currentModelPivot.transform : (currentModel != null ? currentModel.transform : null);
        if (rotateTarget == null)
            return;

        Vector2 input = ReadModelRotationJoystickInput();
        if (input.sqrMagnitude < fullscreenJoystickDeadZone * fullscreenJoystickDeadZone)
            return;

        fullscreenModelEulerAngles.y += input.x * fullscreenJoystickYawSpeed * Time.deltaTime;
        fullscreenModelEulerAngles.x = Mathf.Clamp(
            fullscreenModelEulerAngles.x - input.y * fullscreenJoystickPitchSpeed * Time.deltaTime,
            fullscreenMinPitch,
            fullscreenMaxPitch);

        rotateTarget.localRotation = Quaternion.Euler(
            fullscreenModelEulerAngles.x,
            fullscreenModelEulerAngles.y,
            fullscreenModelEulerAngles.z);
    }

    private Vector2 ReadModelRotationJoystickInput()
    {
        Vector2 left = ReadJoystick(XRNode.LeftHand);
        Vector2 right = ReadJoystick(XRNode.RightHand);
        Vector2 combined = left.sqrMagnitude >= right.sqrMagnitude ? left : right;

        if (combined.sqrMagnitude >= fullscreenJoystickDeadZone * fullscreenJoystickDeadZone)
            return Vector2.ClampMagnitude(combined, 1f);

        return Vector2.zero;
    }

    private Vector2 ReadJoystick(XRNode node)
    {
        Vector2 xrValue = ReadXRJoystick(node);
        if (xrValue.sqrMagnitude >= fullscreenJoystickDeadZone * fullscreenJoystickDeadZone || !useInputSystemJoystickFallback)
            return xrValue;

        return ReadInputSystemJoystick(node);
    }

    private static Vector2 ReadXRJoystick(XRNode node)
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (!device.isValid)
            device = FindXRControllerDevice(node);

        if (!device.isValid)
            return Vector2.zero;

        if (device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 axis) && axis.sqrMagnitude > 0.0001f)
            return axis;

        InputFeatureUsage<Vector2> thumbstickUsage = new InputFeatureUsage<Vector2>("thumbstick");
        if (device.TryGetFeatureValue(thumbstickUsage, out axis) && axis.sqrMagnitude > 0.0001f)
            return axis;

        InputFeatureUsage<Vector2> touchpadUsage = new InputFeatureUsage<Vector2>("touchpad");
        if (device.TryGetFeatureValue(touchpadUsage, out axis) && axis.sqrMagnitude > 0.0001f)
            return axis;

        return Vector2.zero;
    }

    private static InputDevice FindXRControllerDevice(XRNode node)
    {
        InputDeviceCharacteristics hand =
            node == XRNode.LeftHand
                ? InputDeviceCharacteristics.Left
                : InputDeviceCharacteristics.Right;

        System.Collections.Generic.List<InputDevice> devices = new System.Collections.Generic.List<InputDevice>();
        InputDevices.GetDevicesWithCharacteristics(
            InputDeviceCharacteristics.Controller |
            InputDeviceCharacteristics.HeldInHand |
            hand,
            devices);

        foreach (InputDevice device in devices)
        {
            if (device.isValid)
                return device;
        }

        devices.Clear();
        InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.Controller | hand, devices);
        foreach (InputDevice device in devices)
        {
            if (device.isValid)
                return device;
        }

        return default;
    }

    private static Vector2 ReadInputSystemJoystick(XRNode node)
    {
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Utilities.InternedString handUsage =
            node == XRNode.LeftHand
                ? UnityEngine.InputSystem.CommonUsages.LeftHand
                : UnityEngine.InputSystem.CommonUsages.RightHand;

        foreach (UnityEngine.InputSystem.InputDevice device in UnityEngine.InputSystem.InputSystem.devices)
        {
            if (!HasInputSystemUsage(device, handUsage) && !LooksLikeInputSystemHandDevice(device, node))
                continue;

            Vector2 value = ReadInputSystemVector2Control(device, "primary2DAxis");
            if (value.sqrMagnitude > 0.0001f)
                return value;

            value = ReadInputSystemVector2Control(device, "thumbstick");
            if (value.sqrMagnitude > 0.0001f)
                return value;

            value = ReadInputSystemVector2Control(device, "touchpad");
            if (value.sqrMagnitude > 0.0001f)
                return value;
        }
#endif

        return Vector2.zero;
    }

#if ENABLE_INPUT_SYSTEM
    private static Vector2 ReadInputSystemVector2Control(UnityEngine.InputSystem.InputDevice device, string controlName)
    {
        UnityEngine.InputSystem.Controls.Vector2Control control =
            device.TryGetChildControl<UnityEngine.InputSystem.Controls.Vector2Control>(controlName);
        return control != null ? control.ReadValue() : Vector2.zero;
    }

    private static bool HasInputSystemUsage(UnityEngine.InputSystem.InputDevice device, UnityEngine.InputSystem.Utilities.InternedString usage)
    {
        foreach (UnityEngine.InputSystem.Utilities.InternedString item in device.usages)
        {
            if (item == usage)
                return true;
        }

        return false;
    }

    private static bool LooksLikeInputSystemHandDevice(UnityEngine.InputSystem.InputDevice device, XRNode node)
    {
        if (device == null)
            return false;

        string text = (device.name + " " + device.displayName + " " + device.description.product).ToLowerInvariant();
        return node == XRNode.LeftHand
            ? text.Contains("left")
            : text.Contains("right");
    }
#endif

    private static Vector3 NormalizeEulerAngles(Vector3 eulerAngles)
    {
        eulerAngles.x = NormalizeAngle(eulerAngles.x);
        eulerAngles.y = NormalizeAngle(eulerAngles.y);
        eulerAngles.z = NormalizeAngle(eulerAngles.z);
        return eulerAngles;
    }

    private static float NormalizeAngle(float angle)
    {
        while (angle > 180f)
            angle -= 360f;
        while (angle < -180f)
            angle += 360f;

        return angle;
    }

    private void EnsureModelRenderStage()
    {
        if (modelStageRoot != null)
            return;

        GameObject stageObject = new GameObject("ExhibitModelRenderStage");
        stageObject.transform.SetParent(transform, false);
        stageObject.transform.position = modelStageWorldPosition;
        stageObject.transform.rotation = Quaternion.identity;
        modelStageRoot = stageObject.transform;

        GameObject pivotObject = new GameObject("ModelPivot");
        pivotObject.transform.SetParent(modelStageRoot, false);
        pivotObject.transform.localPosition = Vector3.zero;
        pivotObject.transform.localRotation = Quaternion.identity;
        pivotObject.transform.localScale = Vector3.one;
        modelPivot = pivotObject.transform;

        GameObject cameraObject = new GameObject("ModelRenderCamera");
        cameraObject.transform.SetParent(modelStageRoot, false);
        cameraObject.transform.localPosition = new Vector3(0f, 0f, -modelCameraDistance);
        cameraObject.transform.localRotation = Quaternion.identity;
        modelCamera = cameraObject.AddComponent<Camera>();
        modelCamera.clearFlags = CameraClearFlags.SolidColor;
        modelCamera.backgroundColor = modelBackgroundColor;
        modelCamera.orthographic = true;
        modelCamera.orthographicSize = modelCameraOrthographicSize;
        modelCamera.nearClipPlane = 0.01f;
        modelCamera.farClipPlane = 20f;
        modelCamera.enabled = true;

        modelRenderTexture = new RenderTexture(
            Mathf.Max(256, modelRenderTextureWidth),
            Mathf.Max(256, modelRenderTextureHeight),
            24,
            RenderTextureFormat.ARGB32);
        modelRenderTexture.name = "ExhibitModelRenderTexture";
        modelRenderTexture.Create();
        modelCamera.targetTexture = modelRenderTexture;

        GameObject lightObject = new GameObject("ModelRenderLight");
        lightObject.transform.SetParent(modelStageRoot, false);
        lightObject.transform.localRotation = Quaternion.Euler(modelLightLocalEulerAngles);
        modelLight = lightObject.AddComponent<Light>();
        modelLight.type = LightType.Directional;
        modelLight.intensity = modelLightIntensity;
    }

    private void FitCurrentModelToRenderStage()
    {
        if (currentModel == null)
            return;

        Renderer[] renderers = currentModel.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            Debug.LogWarning("Exhibit display zone model has no renderers: " + currentModel.name);
            return;
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        Vector3 size = bounds.size;
        float maxDimension = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
        if (maxDimension <= 0.0001f)
            return;

        float scaleFactor = modelFitSize / maxDimension;
        currentModel.transform.localScale *= scaleFactor;

        bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        Vector3 offset = modelPivot.position - bounds.center;
        currentModel.transform.position += offset;
    }

    private static void DisableColliders(GameObject root)
    {
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        foreach (Collider collider in colliders)
            collider.enabled = false;
    }

    private void ApplyPanelFont(TMP_Text text)
    {
        TMP_FontAsset fontAsset = ResolvePanelFontAsset();
        if (fontAsset != null)
            text.font = fontAsset;
    }

    private TMP_FontAsset ResolvePanelFontAsset()
    {
        if (panelFontAsset != null)
            return panelFontAsset;

        if (runtimeFontAsset != null)
            return runtimeFontAsset;

        Font sourceFont = Resources.Load<Font>(resourcesFontPath);
        if (sourceFont == null)
            sourceFont = Resources.Load<Font>("Fonts/NotoSansSC-VF");

        if (sourceFont == null)
        {
            Debug.LogWarning("ExhibitDisplayZoneController could not load a Chinese font from Resources.");
            return null;
        }

        runtimeFontAsset = TMP_FontAsset.CreateFontAsset(sourceFont);
        runtimeFontAsset.name = sourceFont.name + " DisplayZone Runtime TMP";
        runtimeFontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        return runtimeFontAsset;
    }

    private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    private static void Anchor(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }
}
