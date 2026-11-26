using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class VoiceInteractionController : MonoBehaviour
{
    public enum FallbackButton
    {
        A,
        B
    }

    [Header("References")]
    public VoiceRecorder recorder;
    public VoiceApiClient apiClient;
    public VoiceCommandExecutor commandExecutor;
    public AudioSource answerAudioSource;
    public TMP_Text statusText;
    public TMP_Text userText;
    public TMP_Text answerText;
    public InputActionReference recordAction;

    [Header("Options")]
    public bool enableTts = true;
    public bool toggleRecordOnButtonPress = false;
    public string sessionId;
    public bool useRightHandFallbackButton = true;
    public FallbackButton fallbackButton = FallbackButton.A;
    public bool debugInput = true;
    public float debugInputIntervalSeconds = 2f;
    public float minButtonIntervalSeconds = 0.6f;
    public bool interruptAssistantOnRecordButton = true;

    [Header("Recording Popup")]
    public GameObject recordingPopup;
    public TMP_Text recordingPopupText;
    public string recordingPopupMessage = "Recording...";

    [Header("Runtime Debug UI")]
    public bool autoCreateDebugPanel = true;
    public bool assistantPanelStartsVisible = false;
    public bool toggleAssistantPanelWithB = true;
    public bool useScreenSpaceCameraPanel = true;
    public bool disableLegacyRecordingPopupWhenAutoPanelCreated = true;
    public Vector3 debugPanelLocalPosition = new Vector3(0f, -0.32f, 1.4f);
    public float debugPanelPlaneDistance = 1.2f;
    public int debugPanelSortingOrder = 5000;
    public float runtimeDebugPanelScale = 0.75f;
    public string runtimeChineseFontResource = "Fonts/NotoSansSC-Regular";

    private bool isBusy;
    private bool actionEnabledByScript;
    private bool previousFallbackPressed;
    private bool previousPanelTogglePressed;
    private float nextDebugInputTime;
    private float nextAllowedButtonTime;
    private float nextAllowedPanelToggleTime;
    private GameObject assistantPanelRoot;
    private Canvas assistantPanelCanvas;
    private TMP_FontAsset runtimeChineseFontAsset;
    private int interactionVersion;

    private void Awake()
    {
        if (recorder == null)
            recorder = GetComponent<VoiceRecorder>();

        if (apiClient == null)
            apiClient = GetComponent<VoiceApiClient>();

        if (commandExecutor == null)
            commandExecutor = GetComponent<VoiceCommandExecutor>();

        if (answerAudioSource == null)
            answerAudioSource = GetComponent<AudioSource>();

        if (string.IsNullOrWhiteSpace(sessionId))
            sessionId = Guid.NewGuid().ToString("N");

        if (autoCreateDebugPanel && statusText == null && userText == null && answerText == null)
            CreateRuntimeDebugPanel();

        ApplyRuntimeChineseFont();

        if (assistantPanelRoot == null && recordingPopup != null)
            assistantPanelRoot = recordingPopup;

        SetAssistantPanelVisible(assistantPanelStartsVisible);
    }

    private void OnEnable()
    {
        if (recordAction != null && recordAction.action != null && !recordAction.action.enabled)
        {
            recordAction.action.Enable();
            actionEnabledByScript = true;
        }

        if (recordAction == null || recordAction.action == null)
            Debug.LogWarning("VoiceInteractionController recordAction is not assigned. Right-hand fallback button will be used if enabled.");
        else
            Debug.Log("VoiceInteractionController recordAction: " + recordAction.action.name);

        if (recorder == null)
            Debug.LogError("VoiceInteractionController missing VoiceRecorder reference.");

        if (apiClient == null)
            Debug.LogError("VoiceInteractionController missing VoiceApiClient reference.");

        Debug.Log("VoiceInteractionController enabled. sessionId=" + sessionId);

        if (apiClient != null)
            StartCoroutine(apiClient.SendClientEvent("voice_controller_enabled", sessionId, "{}"));
    }

    private void OnDisable()
    {
        if (actionEnabledByScript && recordAction != null && recordAction.action != null)
        {
            recordAction.action.Disable();
            actionEnabledByScript = false;
        }
    }

    private void Update()
    {
        if (recorder == null || apiClient == null)
            return;

        HandleAssistantPanelToggle();
        EnsureAssistantPanelCameraBinding();

        if (debugInput && Time.unscaledTime >= nextDebugInputTime)
        {
            LogInputSnapshot();
            nextDebugInputTime = Time.unscaledTime + Mathf.Max(0.5f, debugInputIntervalSeconds);
        }

        bool pressedThisFrame = recordAction != null &&
            recordAction.action != null &&
            recordAction.action.WasPressedThisFrame();

        bool releasedThisFrame = recordAction != null &&
            recordAction.action != null &&
            recordAction.action.WasReleasedThisFrame();

        if (useRightHandFallbackButton)
        {
            bool fallbackPressed = ReadRightHandFallbackButton();
            pressedThisFrame = pressedThisFrame || (fallbackPressed && !previousFallbackPressed);
            releasedThisFrame = releasedThisFrame || (!fallbackPressed && previousFallbackPressed);
            previousFallbackPressed = fallbackPressed;
        }

        if (pressedThisFrame)
        {
            if (Time.unscaledTime < nextAllowedButtonTime)
            {
                // Ignore only this press edge. Do not return from Update, because a release edge
                // in the same frame still needs to be handled for push-to-talk.
            }
            else
            {
                nextAllowedButtonTime = Time.unscaledTime + Mathf.Max(0.1f, minButtonIntervalSeconds);

                if (!toggleRecordOnButtonPress && isBusy)
                {
                    Debug.Log("Voice record button ignored while assistant is busy.");
                }
                else
                {
                    if (interruptAssistantOnRecordButton && !recorder.IsRecording && !isBusy)
                        InterruptAssistantOutput();

                    Debug.Log("Voice record button pressed.");
                    StartCoroutine(apiClient.SendClientEvent("button_pressed", sessionId, BuildSceneContextJson()));

                    if (toggleRecordOnButtonPress)
                        ToggleRecording();
                    else
                        StartRecording();
                }
            }
        }

        if (!toggleRecordOnButtonPress && releasedThisFrame && recorder.IsRecording)
        {
            Debug.Log("Voice record button released.");
            StartCoroutine(apiClient.SendClientEvent("button_released", sessionId, BuildSceneContextJson()));
            StopAndAsk();
        }
    }

    public void ToggleRecording()
    {
        if (recorder.IsRecording)
            StopAndAsk();
        else
            StartRecording();
    }

    public void StartRecording()
    {
        if (recorder.IsRecording || isBusy)
            return;

        if (recorder.StartRecording())
        {
            ShowRecordingPopup(true);
            SetStatus("Recording...");
            StartCoroutine(apiClient.SendClientEvent("record_start", sessionId, BuildSceneContextJson()));
        }
        else
        {
            ShowRecordingPopup(false);
            SetStatus("Cannot start recording. Check microphone permission.");
        }
    }

    public void StopAndAsk()
    {
        if (!recorder.IsRecording)
            return;

        ShowRecordingPopup(false);
        StartCoroutine(apiClient.SendClientEvent("record_stop", sessionId, BuildSceneContextJson()));
        byte[] wavBytes = recorder.StopAndGetWav();
        StartCoroutine(SendAudio(wavBytes));
    }

    private IEnumerator SendAudio(byte[] wavBytes)
    {
        int requestVersion = interactionVersion;
        isBusy = true;
        SetStatus("Processing...");
        StartCoroutine(apiClient.SendClientEvent("ask_by_audio_start", sessionId, BuildSceneContextJson()));

        string sceneContext = BuildSceneContextJson();
        AskByAudioResponse response = null;
        string error = null;

        yield return apiClient.AskByAudio(
            wavBytes,
            sessionId,
            sceneContext,
            enableTts,
            result => response = result,
            message => error = message);

        if (requestVersion != interactionVersion)
        {
            isBusy = false;
            yield break;
        }

        if (!string.IsNullOrEmpty(error))
        {
            SetStatus("Request failed");
            Debug.LogError(error);
            StartCoroutine(apiClient.SendClientEvent("ask_by_audio_error", sessionId, error));
            isBusy = false;
            yield break;
        }

        if (response == null)
        {
            SetStatus("No backend response");
            StartCoroutine(apiClient.SendClientEvent("ask_by_audio_empty_response", sessionId, "{}"));
            isBusy = false;
            yield break;
        }

        sessionId = response.session_id;
        SetText(userText, "\u6211\uff1a" + CleanDisplayText(response.user_text));
        SetText(answerText, "\u56de\u7b54\uff1a" + CleanDisplayText(response.answer_text));
        if (commandExecutor != null && response.command != null && !string.IsNullOrWhiteSpace(response.command.type))
        {
            Debug.Log("Voice command executing from backend response: " + response.command.type);
            StartCoroutine(apiClient.SendClientEvent("voice_command_execute", sessionId, response.command.type));
            commandExecutor.Execute(response.command);
        }
        else
        {
            Debug.Log("Voice backend response did not include executable command.");
        }

        if (enableTts && !string.IsNullOrWhiteSpace(response.audio_url) && answerAudioSource != null)
        {
            SetStatus("Playing...");
            yield return apiClient.DownloadAudioClip(
                response.audio_url,
                clip =>
                {
                    if (requestVersion != interactionVersion)
                        return;

                    answerAudioSource.clip = clip;
                    answerAudioSource.Play();
                },
                message => Debug.LogError(message));
        }

        if (requestVersion != interactionVersion)
        {
            isBusy = false;
            yield break;
        }

        SetStatus("语音助手已就绪");
        StartCoroutine(apiClient.SendClientEvent("ask_by_audio_done", sessionId, response.answer_text));
        isBusy = false;
    }

    private string BuildSceneContextJson()
    {
        ExhibitItem item = ExhibitViewerManager.Instance != null
            ? ExhibitViewerManager.Instance.CurrentItem
            : null;

        SceneContextPayload payload = new SceneContextPayload
        {
            scene_name = ResolveCurrentSceneName(),
            exhibit_id = item != null ? item.exhibitId : "",
            exhibit_name = item != null ? item.exhibitName : "",
            description = item != null ? item.description : ""
        };

        return JsonUtility.ToJson(payload);
    }

    private string ResolveCurrentSceneName()
    {
        if (SceneBootstrapLoader.Instance != null &&
            !string.IsNullOrWhiteSpace(SceneBootstrapLoader.Instance.CurrentContentSceneName))
        {
            return SceneBootstrapLoader.Instance.CurrentContentSceneName;
        }

        return SceneManager.GetActiveScene().name;
    }

    private void SetStatus(string value)
    {
        SetText(statusText, value);
        Debug.Log(value);
    }

    private void ShowRecordingPopup(bool visible)
    {
        if (recordingPopup != null)
            recordingPopup.SetActive(visible);

        if (visible)
            SetText(recordingPopupText, recordingPopupMessage);
    }

    private bool ReadRightHandFallbackButton()
    {
        return ReadRightHandButton(fallbackButton);
    }

    private bool ReadRightHandButton(FallbackButton button)
    {
        UnityEngine.XR.InputDevice rightHand = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        bool xrPressed = false;

        if (rightHand.isValid)
        {
            UnityEngine.XR.InputFeatureUsage<bool> usage = button == FallbackButton.A
                ? UnityEngine.XR.CommonUsages.primaryButton
                : UnityEngine.XR.CommonUsages.secondaryButton;

            xrPressed = rightHand.TryGetFeatureValue(usage, out bool pressed) && pressed;
        }

        return xrPressed || ReadInputSystemPicoButton(button);
    }

    private bool ReadInputSystemPicoButton(FallbackButton targetButton)
    {
        foreach (UnityEngine.InputSystem.InputDevice device in UnityEngine.InputSystem.InputSystem.devices)
        {
            if (!HasUsage(device, UnityEngine.InputSystem.CommonUsages.RightHand))
                continue;

            string controlName = targetButton == FallbackButton.A ? "primaryButton" : "secondaryButton";
            ButtonControl control = device.TryGetChildControl<ButtonControl>(controlName);
            if (control != null && control.isPressed)
                return true;
        }

        return false;
    }

    private void LogInputSnapshot()
    {
        UnityEngine.XR.InputDevice rightHand = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        bool xrA = false;
        bool xrB = false;
        bool xrAOk = rightHand.isValid && rightHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out xrA);
        bool xrBOk = rightHand.isValid && rightHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out xrB);

        bool actionPressed = recordAction != null &&
            recordAction.action != null &&
            recordAction.action.IsPressed();

        bool inputSystemA = false;
        bool inputSystemB = false;
        string rightHandDevices = "";

        foreach (UnityEngine.InputSystem.InputDevice device in UnityEngine.InputSystem.InputSystem.devices)
        {
            if (!HasUsage(device, UnityEngine.InputSystem.CommonUsages.RightHand))
                continue;

            rightHandDevices += device.displayName + " ";
            ButtonControl primary = device.TryGetChildControl<ButtonControl>("primaryButton");
            ButtonControl secondary = device.TryGetChildControl<ButtonControl>("secondaryButton");
            inputSystemA = inputSystemA || (primary != null && primary.isPressed);
            inputSystemB = inputSystemB || (secondary != null && secondary.isPressed);
        }

        Debug.Log(
            "Voice input snapshot: " +
            "recordAction=" + (recordAction != null && recordAction.action != null ? recordAction.action.name : "NULL") +
            ", actionPressed=" + actionPressed +
            ", xrRightValid=" + rightHand.isValid +
            ", xrAOk=" + xrAOk +
            ", xrA=" + xrA +
            ", xrBOk=" + xrBOk +
            ", xrB=" + xrB +
            ", inputSystemA=" + inputSystemA +
            ", inputSystemB=" + inputSystemB +
            ", rightHandDevices=" + rightHandDevices);
    }

    private bool HasUsage(UnityEngine.InputSystem.InputDevice device, UnityEngine.InputSystem.Utilities.InternedString usage)
    {
        foreach (UnityEngine.InputSystem.Utilities.InternedString item in device.usages)
        {
            if (item == usage)
                return true;
        }

        return false;
    }

    private static void SetText(TMP_Text target, string value)
    {
        if (target != null)
            target.text = value;
    }

    private void CreateRuntimeDebugPanel()
    {
        UnityEngine.Camera targetCamera = UnityEngine.Camera.main;
        if (targetCamera == null)
        {
            Debug.LogWarning("Voice debug panel was not created because Camera.main is missing.");
            return;
        }

        GameObject canvasObject = new GameObject("VoiceRuntimeDebugPanel");
        assistantPanelRoot = canvasObject;

        Canvas canvas = canvasObject.AddComponent<Canvas>();
        assistantPanelCanvas = canvas;
        canvas.renderMode = useScreenSpaceCameraPanel ? RenderMode.ScreenSpaceCamera : RenderMode.WorldSpace;
        canvas.worldCamera = targetCamera;
        canvas.overrideSorting = true;
        canvas.sortingOrder = debugPanelSortingOrder;

        if (useScreenSpaceCameraPanel)
        {
            canvas.planeDistance = debugPanelPlaneDistance;
            canvasObject.transform.localScale = Vector3.one * runtimeDebugPanelScale;
        }
        else
        {
            canvasObject.transform.SetParent(targetCamera.transform, false);
            canvasObject.transform.localPosition = debugPanelLocalPosition;
            canvasObject.transform.localRotation = Quaternion.identity;
            canvasObject.transform.localScale = Vector3.one * (0.0025f * runtimeDebugPanelScale);
        }

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.dynamicPixelsPerUnit = 12f;

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(860f, 420f);

        GameObject backgroundObject = new GameObject("Background");
        backgroundObject.transform.SetParent(canvasObject.transform, false);
        Image background = backgroundObject.AddComponent<Image>();
        background.color = new Color(0.02f, 0.025f, 0.03f, 0.96f);
        background.raycastTarget = false;
        RectTransform backgroundRect = backgroundObject.GetComponent<RectTransform>();
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;

        statusText = CreateDebugText(canvasObject.transform, "StatusText", new Vector2(0f, 150f), new Vector2(780f, 56f), 32, "\u8bed\u97f3\u52A9\u624B\u5DF2\u5C31\u7EEA");
        userText = CreateDebugText(canvasObject.transform, "UserText", new Vector2(0f, 60f), new Vector2(780f, 96f), 24, "\u6211\uff1a-");
        answerText = CreateDebugText(canvasObject.transform, "AnswerText", new Vector2(0f, -82f), new Vector2(780f, 176f), 24, "\u56de\u7b54\uff1a-");
        recordingPopupText = statusText;

        if (disableLegacyRecordingPopupWhenAutoPanelCreated && recordingPopup != null)
        {
            recordingPopup.SetActive(false);
            recordingPopup = null;
        }

        Debug.Log("Voice runtime debug panel created.");
    }

    private TMP_Text CreateDebugText(Transform parent, string objectName, Vector2 anchoredPosition, Vector2 size, int fontSize, string initialText)
    {
        GameObject textObject = new GameObject(objectName);
        textObject.transform.SetParent(parent, false);

        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        text.text = initialText;
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Overflow;

        TMP_FontAsset chineseFont = GetRuntimeChineseFontAsset();
        if (chineseFont != null)
            text.font = chineseFont;

        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPosition;

        return text;
    }

    private void HandleAssistantPanelToggle()
    {
        if (!toggleAssistantPanelWithB)
            return;

        bool pressed = ReadRightHandButton(FallbackButton.B);
        if (pressed && !previousPanelTogglePressed && Time.unscaledTime >= nextAllowedPanelToggleTime)
        {
            ToggleAssistantPanel();
            nextAllowedPanelToggleTime = Time.unscaledTime + 0.4f;
        }

        previousPanelTogglePressed = pressed;
    }

    private void ToggleAssistantPanel()
    {
        bool nextVisible = assistantPanelRoot == null || !assistantPanelRoot.activeSelf;
        SetAssistantPanelVisible(nextVisible);
        Debug.Log("Voice assistant panel " + (nextVisible ? "shown" : "hidden"));
    }

    private void SetAssistantPanelVisible(bool visible)
    {
        if (visible)
            EnsureAssistantPanelCameraBinding(true);

        if (assistantPanelRoot != null)
            assistantPanelRoot.SetActive(visible);
    }

    private void EnsureAssistantPanelCameraBinding(bool force = false)
    {
        if (assistantPanelRoot == null)
            return;

        UnityEngine.Camera targetCamera = UnityEngine.Camera.main;
        if (targetCamera == null)
            return;

        if (assistantPanelCanvas == null)
            assistantPanelCanvas = assistantPanelRoot.GetComponent<Canvas>();

        if (assistantPanelCanvas != null)
            assistantPanelCanvas.worldCamera = targetCamera;

        if (!useScreenSpaceCameraPanel &&
            (force || assistantPanelRoot.transform.parent != targetCamera.transform))
        {
            assistantPanelRoot.transform.SetParent(targetCamera.transform, false);
            assistantPanelRoot.transform.localPosition = debugPanelLocalPosition;
            assistantPanelRoot.transform.localRotation = Quaternion.identity;
            assistantPanelRoot.transform.localScale = Vector3.one * (0.0025f * runtimeDebugPanelScale);
        }
    }

    private static string CleanDisplayText(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "-";
        return value.Trim();
    }

    private void InterruptAssistantOutput()
    {
        interactionVersion++;
        if (answerAudioSource != null)
        {
            answerAudioSource.Stop();
            answerAudioSource.clip = null;
        }

        isBusy = false;
        SetStatus("Interrupted");
        Debug.Log("Voice assistant output interrupted.");
        StartCoroutine(apiClient.SendClientEvent("assistant_interrupted", sessionId, BuildSceneContextJson()));
    }

    private void ApplyRuntimeChineseFont()
    {
        TMP_FontAsset chineseFont = GetRuntimeChineseFontAsset();
        if (chineseFont == null)
            return;

        ApplyFont(statusText, chineseFont);
        ApplyFont(userText, chineseFont);
        ApplyFont(answerText, chineseFont);
        ApplyFont(recordingPopupText, chineseFont);
    }

    private void ApplyFont(TMP_Text text, TMP_FontAsset fontAsset)
    {
        if (text == null || fontAsset == null)
            return;
        text.font = fontAsset;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Overflow;
    }

    private TMP_FontAsset GetRuntimeChineseFontAsset()
    {
        if (runtimeChineseFontAsset != null)
            return runtimeChineseFontAsset;

        Font chineseFont = Resources.Load<Font>(runtimeChineseFontResource);
        if (chineseFont == null)
        {
            Debug.LogWarning("Chinese font resource not found: " + runtimeChineseFontResource);
            return null;
        }

        runtimeChineseFontAsset = TMP_FontAsset.CreateFontAsset(chineseFont);
        runtimeChineseFontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        return runtimeChineseFontAsset;
    }
}

[Serializable]
public class SceneContextPayload
{
    public string scene_name;
    public string exhibit_id;
    public string exhibit_name;
    public string description;
}
