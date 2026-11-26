using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

public class ExhibitInfoPanelController : MonoBehaviour
{
    public static ExhibitInfoPanelController Instance { get; private set; }

    [Header("Placement")]
    public UnityEngine.Camera targetCamera;
    public bool attachToCamera = true;
    public Vector3 cameraLocalPosition = new Vector3(0f, -0.18f, 1.6f);
    public Vector3 cameraLocalEulerAngles = Vector3.zero;
    public float panelScale = 0.0018f;

    [Header("Panel")]
    public Vector2 panelSize = new Vector2(760f, 430f);
    public string emptyDescriptionText = "\u6682\u65e0\u5c55\u54c1\u63cf\u8ff0\u3002";

    [Header("Text")]
    public TMP_FontAsset panelFontAsset;
    public string resourcesFontPath = "Fonts/NotoSansSC-Regular";

    private GameObject panelRoot;
    private TMP_Text titleText;
    private TMP_Text idText;
    private TMP_Text descriptionText;
    private TMP_Text statusText;
    private ExhibitItem currentItem;
    private TMP_FontAsset runtimeFontAsset;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        EnsurePanel();
        Hide();
    }

    public static ExhibitInfoPanelController GetOrCreate()
    {
        if (Instance != null)
            return Instance;

        ExhibitInfoPanelController existing = FindObjectOfType<ExhibitInfoPanelController>(true);
        if (existing != null)
            return existing;

        GameObject systemObject = new GameObject("ExhibitInfoPanelSystem");
        return systemObject.AddComponent<ExhibitInfoPanelController>();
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
        EnsurePanel();
        PlacePanel();

        string exhibitName = item != null && !string.IsNullOrWhiteSpace(item.exhibitName)
            ? item.exhibitName
            : "\u672a\u547d\u540d\u5c55\u54c1";
        string exhibitId = item != null && !string.IsNullOrWhiteSpace(item.exhibitId)
            ? item.exhibitId
            : "-";
        string description = item != null && !string.IsNullOrWhiteSpace(item.description)
            ? item.description
            : emptyDescriptionText;

        titleText.text = exhibitName;
        idText.text = "Exhibit ID: " + exhibitId;
        descriptionText.text = description;
        statusText.text = "\u5df2\u9009\u4e2d\u5c55\u54c1";

        panelRoot.SetActive(true);
        Debug.Log($"Exhibit info panel shown. exhibit_id={exhibitId}, exhibit_name={exhibitName}");
    }

    public void Hide()
    {
        if (panelRoot != null)
            panelRoot.SetActive(false);

        currentItem = null;
    }

    private void PlacePanel()
    {
        UnityEngine.Camera cameraToUse = ResolveCamera();
        if (attachToCamera && cameraToUse != null)
        {
            panelRoot.transform.SetParent(cameraToUse.transform, false);
            panelRoot.transform.localPosition = cameraLocalPosition;
            panelRoot.transform.localRotation = Quaternion.Euler(cameraLocalEulerAngles);
            panelRoot.transform.localScale = Vector3.one * panelScale;
            return;
        }

        if (cameraToUse != null)
        {
            Transform cameraTransform = cameraToUse.transform;
            panelRoot.transform.SetParent(null, true);
            panelRoot.transform.position = cameraTransform.position + cameraTransform.forward * cameraLocalPosition.z;
            panelRoot.transform.rotation = Quaternion.LookRotation(cameraTransform.forward, Vector3.up);
            panelRoot.transform.localScale = Vector3.one * panelScale;
        }
    }

    private UnityEngine.Camera ResolveCamera()
    {
        if (targetCamera != null)
            return targetCamera;

        targetCamera = UnityEngine.Camera.main;
        if (targetCamera == null)
            Debug.LogWarning("ExhibitInfoPanelController could not find Camera.main. Panel will stay at its current transform.");

        return targetCamera;
    }

    private void EnsurePanel()
    {
        if (panelRoot != null)
            return;

        panelRoot = new GameObject("ExhibitInfoPanel");
        panelRoot.transform.SetParent(transform, false);

        Canvas canvas = panelRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        CanvasScaler scaler = panelRoot.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 12f;

        panelRoot.AddComponent<GraphicRaycaster>();
        panelRoot.AddComponent<TrackedDeviceGraphicRaycaster>();

        RectTransform canvasRect = panelRoot.GetComponent<RectTransform>();
        canvasRect.sizeDelta = panelSize;

        Image background = CreateImage(panelRoot.transform, "Background", new Color(0.05f, 0.07f, 0.08f, 0.88f));
        RectTransform backgroundRect = background.GetComponent<RectTransform>();
        Stretch(backgroundRect, 0f, 0f, 0f, 0f);

        Image accent = CreateImage(panelRoot.transform, "AccentBar", new Color(0.15f, 0.58f, 0.95f, 1f));
        RectTransform accentRect = accent.GetComponent<RectTransform>();
        Anchor(accentRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -4f), new Vector2(0f, 0f));

        titleText = CreateText(panelRoot.transform, "Title", "\u8bf7\u9009\u62e9\u5c55\u54c1", 46, FontStyles.Bold, TextAlignmentOptions.Left);
        RectTransform titleRect = titleText.GetComponent<RectTransform>();
        Anchor(titleRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -92f), new Vector2(-150f, -24f));

        idText = CreateText(panelRoot.transform, "ExhibitId", "Exhibit ID: -", 22, FontStyles.Normal, TextAlignmentOptions.Left);
        RectTransform idRect = idText.GetComponent<RectTransform>();
        Anchor(idRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(38f, -126f), new Vector2(-36f, -94f));

        descriptionText = CreateText(panelRoot.transform, "Description", emptyDescriptionText, 30, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        RectTransform descriptionRect = descriptionText.GetComponent<RectTransform>();
        Anchor(descriptionRect, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(38f, 96f), new Vector2(-38f, -150f));

        statusText = CreateText(panelRoot.transform, "Status", "\u5f85\u9009\u62e9", 24, FontStyles.Normal, TextAlignmentOptions.Left);
        RectTransform statusRect = statusText.GetComponent<RectTransform>();
        Anchor(statusRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(38f, 30f), new Vector2(-220f, 76f));

        Button closeButton = CreateButton(panelRoot.transform, "CloseButton", "\u5173\u95ed");
        RectTransform closeRect = closeButton.GetComponent<RectTransform>();
        Anchor(closeRect, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-172f, 24f), new Vector2(-36f, 76f));
        closeButton.onClick.AddListener(OnCloseClicked);

        PlacePanel();
    }

    private void OnCloseClicked()
    {
        Debug.Log("Exhibit info panel close clicked.");
        ExhibitItem closingItem = currentItem;
        Hide();

        if (ExhibitViewerManager.Instance != null && ExhibitViewerManager.Instance.CurrentItem == closingItem)
            ExhibitViewerManager.Instance.CloseCurrent();
    }

    private static Image CreateImage(Transform parent, string objectName, Color color)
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
        RectTransform labelRect = labelText.GetComponent<RectTransform>();
        Stretch(labelRect, 0f, 0f, 0f, 0f);

        return button;
    }

    private void ApplyPanelFont(TMP_Text text)
    {
        TMP_FontAsset fontAsset = ResolvePanelFontAsset();
        if (fontAsset != null)
        {
            text.font = fontAsset;
        }
    }

    private TMP_FontAsset ResolvePanelFontAsset()
    {
        if (panelFontAsset != null)
            return panelFontAsset;

        if (runtimeFontAsset != null)
            return runtimeFontAsset;

        Font sourceFont = Resources.Load<Font>(resourcesFontPath);
        if (sourceFont == null)
        {
            sourceFont = Resources.Load<Font>("Fonts/NotoSansSC-VF");
        }

        if (sourceFont == null)
        {
            Debug.LogWarning(
                "ExhibitInfoPanelController could not load a Chinese font from Resources. " +
                "Chinese characters may render as squares.");
            return null;
        }

        runtimeFontAsset = TMP_FontAsset.CreateFontAsset(sourceFont);
        runtimeFontAsset.name = sourceFont.name + " Runtime TMP";
        runtimeFontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;

        Debug.Log("ExhibitInfoPanelController loaded TMP Chinese font: " + sourceFont.name);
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
