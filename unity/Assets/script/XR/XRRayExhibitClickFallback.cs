using UnityEngine;
using UnityEngine.XR;


[RequireComponent(typeof(UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor))]
public class XRRayExhibitClickFallback : MonoBehaviour
{
    public XRNode controllerNode = XRNode.RightHand;
    public bool useTriggerButton = true;
    public bool useTriggerAxis = true;
    public bool useGripButton = true;
    public bool useGripAxis = true;
    public bool usePrimaryButton = false;
    public bool useSecondaryButton = false;
    public bool useInputSystemFallback = true;
    public float minClickIntervalSeconds = 0.25f;
    public float axisPressThreshold = 0.5f;
    public float fallbackRayDistance = 30f;
    public LayerMask fallbackRaycastMask = ~0;
    public bool debugInput = true;
    public float debugIntervalSeconds = 2f;
    public bool showDebugHud = true;
    public Vector3 debugHudLocalPosition = new Vector3(0.22f, -0.18f, 0.9f);
    public Vector3 debugHudLocalEulerAngles = Vector3.zero;
    public int debugHudFontSize = 42;

    private UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor rayInteractor;
    private bool wasPressed;
    private float nextAllowedClickTime;
    private float nextDebugTime;
    private ExhibitItem currentHoveredItem;
    private XRClickDebugVisual currentHoveredVisual;
    private TextMesh debugHudText;

    private void Awake()
    {
        rayInteractor = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>();
        EnsureDebugHud();
        Debug.Log("XRRayExhibitClickFallback enabled on " + name + ", controllerNode=" + controllerNode);
    }

    private void Update()
    {
        UpdateHoverState();

        string inputSummary;
        bool pressed = ReadClickPressed(out inputSummary);

        UpdateDebugHud(inputSummary);

        if (debugInput && Time.unscaledTime >= nextDebugTime)
        {
            nextDebugTime = Time.unscaledTime + Mathf.Max(0.25f, debugIntervalSeconds);
            LogDiagnosticSnapshot(inputSummary);
        }

        if (pressed && !wasPressed && Time.unscaledTime >= nextAllowedClickTime)
        {
            nextAllowedClickTime = Time.unscaledTime + Mathf.Max(0.05f, minClickIntervalSeconds);
            TryClickCurrentHit();
        }

        wasPressed = pressed;
    }

    private void TryClickCurrentHit()
    {
        if (rayInteractor == null)
            return;

        if (!TryGetRayHit(out RaycastHit hit))
        {
            Debug.Log(
                "XRRayExhibitClickFallback click pressed but no 3D hit. origin=" + transform.position +
                ", forward=" + transform.forward +
                ", rayInteractorEnabled=" + rayInteractor.enabled);
            SetDebugHudMessage("RightRay: pressed, no hit");
            return;
        }

        StartupMenuButtonHitbox startupMenuButton = hit.collider.GetComponentInParent<StartupMenuButtonHitbox>();
        if (startupMenuButton != null)
        {
            Debug.Log(
                "XRRayExhibitClickFallback activated startup menu button. object=" + startupMenuButton.name +
                ", collider=" + hit.collider.name);
            SetDebugHudMessage("RightRay: startup menu");
            startupMenuButton.Trigger();
            return;
        }

        DisplayZoneCloseProxy closeProxy = hit.collider.GetComponentInParent<DisplayZoneCloseProxy>();
        if (closeProxy != null)
        {
            Debug.Log(
                "XRRayExhibitClickFallback activated close proxy. object=" + closeProxy.name +
                ", collider=" + hit.collider.name);
            SetDebugHudMessage("RightRay: close");
            closeProxy.TriggerClose();
            return;
        }

        DisplayZoneExpandProxy expandProxy = hit.collider.GetComponentInParent<DisplayZoneExpandProxy>();
        if (expandProxy != null)
        {
            Debug.Log(
                "XRRayExhibitClickFallback activated display expand proxy. object=" + expandProxy.name +
                ", collider=" + hit.collider.name);
            SetDebugHudMessage("RightRay: expand " + expandProxy.target);
            expandProxy.TriggerExpand();
            return;
        }

        SceneTeleportProxy teleportProxy = hit.collider.GetComponentInParent<SceneTeleportProxy>();
        if (teleportProxy != null)
        {
            Debug.Log(
                "XRRayExhibitClickFallback activated teleport proxy. proxy=" + teleportProxy.name +
                ", collider=" + hit.collider.name);
            SetDebugHudMessage("RightRay: teleport " + teleportProxy.name);
            teleportProxy.TriggerTeleport();
            return;
        }

        ExhibitItem item = hit.collider.GetComponentInParent<ExhibitItem>();
        if (item == null)
        {
            Debug.Log(
                "XRRayExhibitClickFallback hit non-exhibit collider: " + hit.collider.name +
                ", root=" + hit.collider.transform.root.name +
                ", distance=" + hit.distance);
            SetDebugHudMessage("RightRay: hit non-exhibit " + hit.collider.name);
            return;
        }

        XRClickDebugVisual visual = hit.collider.GetComponentInParent<XRClickDebugVisual>();
        if (visual != null)
            visual.PulseSelect();

        Debug.Log(
            "XRRayExhibitClickFallback selected exhibit. exhibit_id=" + item.exhibitId +
            ", exhibit_name=" + item.exhibitName +
            ", collider=" + hit.collider.name);
        SetDebugHudMessage("RightRay: selected " + SafeName(item.exhibitName));

        if (ExhibitViewerManager.Instance != null)
            ExhibitViewerManager.Instance.ShowExhibit(item);
        else
            ExhibitDisplayZoneController.ShowFor(item);
    }

    private bool ReadClickPressed(out string summary)
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(controllerNode);
        string xrSummary;
        bool pressed = ReadXRClickPressed(device, out xrSummary);
        string inputSystemSummary = string.Empty;

        if (!pressed && useInputSystemFallback)
        {
            pressed = ReadInputSystemClickPressed(out inputSystemSummary);
        }

        summary = xrSummary;
        if (!string.IsNullOrEmpty(inputSystemSummary))
            summary += ", " + inputSystemSummary;

        return pressed;
    }

    private bool ReadXRClickPressed(InputDevice device, out string summary)
    {
        if (!device.isValid)
        {
            summary = "xrDeviceValid=false";
            return false;
        }

        bool pressed = false;
        bool triggerButton = TryReadBool(device, CommonUsages.triggerButton);
        bool gripButton = TryReadBool(device, CommonUsages.gripButton);
        bool primaryButton = TryReadBool(device, CommonUsages.primaryButton);
        bool secondaryButton = TryReadBool(device, CommonUsages.secondaryButton);
        float triggerAxis = TryReadFloat(device, CommonUsages.trigger);
        float gripAxis = TryReadFloat(device, CommonUsages.grip);

        if (useTriggerButton && triggerButton)
            pressed = true;

        if (!pressed && useTriggerAxis && triggerAxis >= axisPressThreshold)
            pressed = true;

        if (!pressed && useGripButton && gripButton)
            pressed = true;

        if (!pressed && useGripAxis && gripAxis >= axisPressThreshold)
            pressed = true;

        if (!pressed && usePrimaryButton)
            pressed = primaryButton;

        if (!pressed && useSecondaryButton)
            pressed = secondaryButton;

        summary =
            "xrDeviceValid=true" +
            ", triggerButton=" + triggerButton +
            ", trigger=" + triggerAxis.ToString("0.00") +
            ", gripButton=" + gripButton +
            ", grip=" + gripAxis.ToString("0.00") +
            ", primaryButton=" + primaryButton +
            ", secondaryButton=" + secondaryButton +
            ", pressed=" + pressed;

        return pressed;
    }

    private bool ReadInputSystemClickPressed(out string summary)
    {
#if ENABLE_INPUT_SYSTEM
        bool foundHand = false;
        bool triggerButton = false;
        bool gripButton = false;
        bool primaryButton = false;
        bool secondaryButton = false;
        float triggerAxis = 0f;
        float gripAxis = 0f;

        foreach (UnityEngine.InputSystem.InputDevice inputDevice in UnityEngine.InputSystem.InputSystem.devices)
        {
            UnityEngine.InputSystem.Utilities.InternedString handUsage =
                controllerNode == XRNode.LeftHand
                    ? UnityEngine.InputSystem.CommonUsages.LeftHand
                    : UnityEngine.InputSystem.CommonUsages.RightHand;

            if (!HasInputSystemUsage(inputDevice, handUsage))
                continue;

            foundHand = true;
            triggerButton |= ReadInputSystemButton(inputDevice, "triggerButton") || ReadInputSystemButton(inputDevice, "triggerPressed");
            gripButton |= ReadInputSystemButton(inputDevice, "gripButton") || ReadInputSystemButton(inputDevice, "gripPressed");
            primaryButton |= ReadInputSystemButton(inputDevice, "primaryButton");
            secondaryButton |= ReadInputSystemButton(inputDevice, "secondaryButton");
            triggerAxis = Mathf.Max(triggerAxis, ReadInputSystemAxis(inputDevice, "trigger"));
            gripAxis = Mathf.Max(gripAxis, ReadInputSystemAxis(inputDevice, "grip"));
        }

        bool pressed =
            (useTriggerButton && triggerButton) ||
            (useTriggerAxis && triggerAxis >= axisPressThreshold) ||
            (useGripButton && gripButton) ||
            (useGripAxis && gripAxis >= axisPressThreshold) ||
            (usePrimaryButton && primaryButton) ||
            (useSecondaryButton && secondaryButton);

        summary =
            "inputSystemHand=" + controllerNode +
            ", inputSystemFound=" + foundHand +
            ", inputTriggerButton=" + triggerButton +
            ", inputTrigger=" + triggerAxis.ToString("0.00") +
            ", inputGripButton=" + gripButton +
            ", inputGrip=" + gripAxis.ToString("0.00") +
            ", inputPrimaryButton=" + primaryButton +
            ", inputSecondaryButton=" + secondaryButton +
            ", inputPressed=" + pressed;

        return pressed;
#else
        summary = "inputSystem=disabled";
        return false;
#endif
    }

    private bool TryGetRayHit(out RaycastHit hit)
    {
        if (rayInteractor != null &&
            rayInteractor.enabled &&
            rayInteractor.TryGetCurrent3DRaycastHit(out hit) &&
            hit.collider != null)
        {
            return true;
        }

        return Physics.Raycast(
            transform.position,
            transform.forward,
            out hit,
            fallbackRayDistance,
            fallbackRaycastMask,
            QueryTriggerInteraction.Collide);
    }

    private void LogDiagnosticSnapshot(string inputSummary)
    {
        string hitSummary = "rayHit=false";
        if (TryGetRayHit(out RaycastHit hit) && hit.collider != null)
        {
            ExhibitItem item = hit.collider.GetComponentInParent<ExhibitItem>();
            DisplayZoneExpandProxy expandProxy = hit.collider.GetComponentInParent<DisplayZoneExpandProxy>();
            hitSummary =
                "rayHit=true" +
                ", collider=" + hit.collider.name +
                ", displayExpand=" + (expandProxy != null ? expandProxy.target.ToString() : "none") +
                ", exhibit=" + (item != null ? item.exhibitName : "none") +
                ", distance=" + hit.distance.ToString("0.00");
        }

        Debug.Log(
            "XRRayExhibitClickFallback snapshot: " + inputSummary +
            ", " + hitSummary +
            ", origin=" + transform.position +
            ", forward=" + transform.forward +
            ", rayInteractorEnabled=" + (rayInteractor != null && rayInteractor.enabled));
    }

    private void UpdateHoverState()
    {
        ExhibitItem nextHoveredItem = null;
        XRClickDebugVisual nextHoveredVisual = null;

        if (TryGetRayHit(out RaycastHit hit) && hit.collider != null)
        {
            nextHoveredItem = hit.collider.GetComponentInParent<ExhibitItem>();
            if (nextHoveredItem != null)
                nextHoveredVisual = hit.collider.GetComponentInParent<XRClickDebugVisual>();
        }

        if (currentHoveredVisual != null && currentHoveredVisual != nextHoveredVisual)
            currentHoveredVisual.SetManualHover(false);

        currentHoveredItem = nextHoveredItem;
        currentHoveredVisual = nextHoveredVisual;

        if (currentHoveredVisual != null)
            currentHoveredVisual.SetManualHover(true);
    }

    private void EnsureDebugHud()
    {
        if (!showDebugHud || debugHudText != null)
            return;

        Transform parent = null;
        UnityEngine.Camera mainCamera = UnityEngine.Camera.main;
        if (mainCamera != null)
            parent = mainCamera.transform;
        else
            parent = transform;

        GameObject hudObject = new GameObject("RightRayDebugHud");
        hudObject.transform.SetParent(parent, false);
        hudObject.transform.localPosition = debugHudLocalPosition;
        hudObject.transform.localRotation = Quaternion.Euler(debugHudLocalEulerAngles);
        hudObject.transform.localScale = Vector3.one * 0.003f;

        debugHudText = hudObject.AddComponent<TextMesh>();
        debugHudText.fontSize = debugHudFontSize;
        debugHudText.characterSize = 0.1f;
        debugHudText.anchor = TextAnchor.MiddleLeft;
        debugHudText.alignment = TextAlignment.Left;
        debugHudText.color = Color.cyan;
        debugHudText.text = "RightRay: init";
    }

    private void UpdateDebugHud(string inputSummary)
    {
        if (!showDebugHud)
            return;

        EnsureDebugHud();
        if (debugHudText == null)
            return;

        string line1 = "RightRay: " + (currentHoveredItem != null ? SafeName(currentHoveredItem.exhibitName) : "no exhibit");
        string line2 = inputSummary;
        debugHudText.text = line1 + "\n" + line2;
    }

    private void SetDebugHudMessage(string message)
    {
        if (!showDebugHud)
            return;

        EnsureDebugHud();
        if (debugHudText == null)
            return;

        debugHudText.text = message;
    }

    private static string SafeName(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "-" : value;
    }

    private static bool TryReadBool(InputDevice device, InputFeatureUsage<bool> usage)
    {
        return device.TryGetFeatureValue(usage, out bool value) && value;
    }

    private static float TryReadFloat(InputDevice device, InputFeatureUsage<float> usage)
    {
        return device.TryGetFeatureValue(usage, out float value) ? value : 0f;
    }

#if ENABLE_INPUT_SYSTEM
    private static bool HasInputSystemUsage(
        UnityEngine.InputSystem.InputDevice device,
        UnityEngine.InputSystem.Utilities.InternedString usage)
    {
        foreach (UnityEngine.InputSystem.Utilities.InternedString item in device.usages)
        {
            if (item == usage)
                return true;
        }

        return false;
    }

    private static bool ReadInputSystemButton(UnityEngine.InputSystem.InputDevice device, string controlName)
    {
        UnityEngine.InputSystem.Controls.ButtonControl control =
            device.TryGetChildControl<UnityEngine.InputSystem.Controls.ButtonControl>(controlName);

        return control != null && control.isPressed;
    }

    private static float ReadInputSystemAxis(UnityEngine.InputSystem.InputDevice device, string controlName)
    {
        UnityEngine.InputSystem.Controls.AxisControl control =
            device.TryGetChildControl<UnityEngine.InputSystem.Controls.AxisControl>(controlName);

        return control != null ? control.ReadValue() : 0f;
    }
#endif
}
