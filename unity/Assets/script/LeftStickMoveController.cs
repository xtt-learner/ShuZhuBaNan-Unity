using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using System.Collections.Generic;

[RequireComponent(typeof(CharacterController))]
[DefaultExecutionOrder(10000)]
public class LeftStickMoveController : MonoBehaviour
{
    [Header("References")]
    public Transform headTransform;
    public Transform cameraOffset;
    public InputActionReference moveAction;
    public InputActionReference turnAction;

    [Header("Movement")]
    public float moveSpeed = 1.5f;
    public float gravity = -9.81f;
    public bool useGravity = false;
    public bool lockRigHeight = true;
    public bool useCharacterControllerMove = false;
    public bool autoResolveHeadTransform = true;
    public float minHeight = 1.0f;
    public float skinWidthOffset = 0.02f;
    public float moveDeadZone = 0.15f;
    public bool updateCharacterControllerFromHead = false;

    [Header("Turning")]
    public bool enableRightStickTurn = true;
    public bool enableRightStickVerticalMove = true;
    public bool invertRightStickTurn = false;
    public bool invertRightStickVerticalMove = false;
    public float turnSpeed = 90f;
    public float verticalMoveSpeed = 1.2f;
    public float turnDeadZone = 0.25f;
    public bool useXRInputFallback = true;
    public bool debugInput = true;
    public float debugInputIntervalSeconds = 2f;
    public bool showDebugHud = true;
    public Vector3 debugHudLocalPosition = new Vector3(-0.45f, -0.28f, 1.2f);

    private CharacterController characterController;
    private float verticalVelocity;
    private bool moveActionEnabledByScript;
    private bool turnActionEnabledByScript;
    private float nextDebugInputTime;
    private bool rigHeightLocked;
    private float lockedRigY;
    private TextMesh debugHudText;

    public void ResetHeightLock()
    {
        rigHeightLocked = false;
        lockedRigY = transform.position.y;
        Debug.Log("LeftStickMoveController height lock reset. next lock y=" + lockedRigY);
    }

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();

        if (characterController == null)
            Debug.LogError("LeftStickMoveController requires a CharacterController on XR Origin.");

        if (headTransform == null && UnityEngine.Camera.main != null)
            headTransform = UnityEngine.Camera.main.transform;

        if (cameraOffset == null && headTransform != null)
            cameraOffset = headTransform.parent;
    }

    private void OnEnable()
    {
        moveActionEnabledByScript = EnableActionIfNeeded(moveAction);
        turnActionEnabledByScript = EnableActionIfNeeded(turnAction);
        Debug.Log("LeftStickMoveController enabled. Left stick moves, right stick turns.");
    }

    private void OnDisable()
    {
        DisableActionIfEnabledByScript(moveAction, moveActionEnabledByScript);
        DisableActionIfEnabledByScript(turnAction, turnActionEnabledByScript);
        moveActionEnabledByScript = false;
        turnActionEnabledByScript = false;
    }

    private void LateUpdate()
    {
        ResolveRuntimeReferences();

        if (headTransform == null)
        {
            LogInputSnapshotIfNeeded("no_head_transform");
            return;
        }

        EnsureLockedRigHeight();

        if (updateCharacterControllerFromHead && characterController != null && characterController.enabled)
            UpdateCharacterControllerToHead();

        if (ExhibitDisplayZoneController.IsModelRotationInputCaptured)
        {
            RestoreLockedRigHeight();
            UpdateDebugHud("Model fullscreen input");
            LogInputSnapshotIfNeeded("model_fullscreen_input");
            return;
        }

        ApplyTurn();
        ApplyMove();
        RestoreLockedRigHeight();
        UpdateDebugHud();
        LogInputSnapshotIfNeeded();
    }

    private void ApplyMove()
    {
        Vector2 input = ReadMoveInput();
        if (input.sqrMagnitude < moveDeadZone * moveDeadZone)
            input = Vector2.zero;

        Vector3 forward = headTransform.forward;
        Vector3 right = headTransform.right;
        forward.y = 0f;
        right.y = 0f;

        if (forward.sqrMagnitude > 0.0001f)
            forward.Normalize();
        if (right.sqrMagnitude > 0.0001f)
            right.Normalize();

        Vector3 horizontalMove = (forward * input.y + right * input.x) * moveSpeed;

        if (useGravity)
        {
            if (characterController.isGrounded && verticalVelocity < 0f)
                verticalVelocity = -1f;

            verticalVelocity += gravity * Time.deltaTime;
        }
        else
        {
            verticalVelocity = 0f;
        }

        Vector3 finalMove = horizontalMove;
        finalMove.y = useGravity ? verticalVelocity : 0f;
        MoveRig(finalMove * Time.deltaTime);
    }

    private void ApplyTurn()
    {
        if (!enableRightStickTurn)
            return;

        Vector2 turnInput = ReadTurnInput();

        if (Mathf.Abs(turnInput.x) >= turnDeadZone)
        {
            float turnDirection = invertRightStickTurn ? -turnInput.x : turnInput.x;
            float turnDegrees = turnDirection * turnSpeed * Time.deltaTime;
            transform.RotateAround(headTransform.position, Vector3.up, turnDegrees);
        }

        if (enableRightStickVerticalMove && Mathf.Abs(turnInput.y) >= turnDeadZone)
        {
            float verticalDirection = invertRightStickVerticalMove ? -turnInput.y : turnInput.y;
            float verticalDelta = verticalDirection * verticalMoveSpeed * Time.deltaTime;
            MoveVertical(verticalDelta);
        }
    }

    private Vector2 ReadMoveInput()
    {
        Vector2 actionValue = Vector2.zero;
        if (moveAction != null && moveAction.action != null)
            actionValue = moveAction.action.ReadValue<Vector2>();

        if (actionValue.sqrMagnitude >= moveDeadZone * moveDeadZone || !useXRInputFallback)
            return actionValue;

        Vector2 xrValue = ReadXRThumbstick(UnityEngine.XR.XRNode.LeftHand);
        if (xrValue.sqrMagnitude >= moveDeadZone * moveDeadZone)
            return xrValue;

        return ReadInputSystemHandAxis(UnityEngine.InputSystem.CommonUsages.LeftHand);
    }

    private Vector2 ReadTurnInput()
    {
        Vector2 actionValue = Vector2.zero;
        if (turnAction != null && turnAction.action != null)
            actionValue = turnAction.action.ReadValue<Vector2>();

        if (actionValue.sqrMagnitude >= turnDeadZone * turnDeadZone || !useXRInputFallback)
            return actionValue;

        Vector2 xrValue = ReadXRThumbstick(UnityEngine.XR.XRNode.RightHand);
        if (xrValue.sqrMagnitude >= turnDeadZone * turnDeadZone)
            return xrValue;

        return ReadInputSystemHandAxis(UnityEngine.InputSystem.CommonUsages.RightHand);
    }

    private static Vector2 ReadXRThumbstick(UnityEngine.XR.XRNode node)
    {
        UnityEngine.XR.InputDevice device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
        if (!device.isValid)
            device = FindXRControllerDevice(node);

        if (!device.isValid)
            return Vector2.zero;

        if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 axis))
        {
            if (axis.sqrMagnitude > 0.0001f)
                return axis;
        }

        UnityEngine.XR.InputFeatureUsage<Vector2> thumbstickUsage = new UnityEngine.XR.InputFeatureUsage<Vector2>("thumbstick");
        if (device.TryGetFeatureValue(thumbstickUsage, out axis))
        {
            if (axis.sqrMagnitude > 0.0001f)
                return axis;
        }

        UnityEngine.XR.InputFeatureUsage<Vector2> touchpadUsage = new UnityEngine.XR.InputFeatureUsage<Vector2>("touchpad");
        if (device.TryGetFeatureValue(touchpadUsage, out axis))
        {
            if (axis.sqrMagnitude > 0.0001f)
                return axis;
        }

        return ReadAnyXRVector2Axis(device);
    }

    private static UnityEngine.XR.InputDevice FindXRControllerDevice(UnityEngine.XR.XRNode node)
    {
        UnityEngine.XR.InputDeviceCharacteristics hand =
            node == UnityEngine.XR.XRNode.LeftHand
                ? UnityEngine.XR.InputDeviceCharacteristics.Left
                : UnityEngine.XR.InputDeviceCharacteristics.Right;

        List<UnityEngine.XR.InputDevice> devices = new List<UnityEngine.XR.InputDevice>();
        UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(
            UnityEngine.XR.InputDeviceCharacteristics.Controller |
            UnityEngine.XR.InputDeviceCharacteristics.HeldInHand |
            hand,
            devices);

        foreach (UnityEngine.XR.InputDevice device in devices)
        {
            if (device.isValid)
                return device;
        }

        devices.Clear();
        UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(
            UnityEngine.XR.InputDeviceCharacteristics.Controller | hand,
            devices);

        foreach (UnityEngine.XR.InputDevice device in devices)
        {
            if (device.isValid)
                return device;
        }

        devices.Clear();
        UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(hand, devices);
        foreach (UnityEngine.XR.InputDevice device in devices)
        {
            if (device.isValid)
                return device;
        }

        devices.Clear();
        UnityEngine.XR.InputDevices.GetDevices(devices);
        bool wantsLeft = node == UnityEngine.XR.XRNode.LeftHand;
        foreach (UnityEngine.XR.InputDevice device in devices)
        {
            if (!device.isValid)
                continue;

            string name = device.name != null ? device.name.ToLowerInvariant() : string.Empty;
            if ((wantsLeft && name.Contains("left")) || (!wantsLeft && name.Contains("right")))
                return device;
        }

        return default;
    }

    private static Vector2 ReadAnyXRVector2Axis(UnityEngine.XR.InputDevice device)
    {
        if (!device.isValid)
            return Vector2.zero;

        List<UnityEngine.XR.InputFeatureUsage> usages = new List<UnityEngine.XR.InputFeatureUsage>();
        if (!device.TryGetFeatureUsages(usages))
            return Vector2.zero;

        foreach (UnityEngine.XR.InputFeatureUsage usage in usages)
        {
            if (usage.type != typeof(Vector2) || !LooksLikeAxisUsage(usage.name))
                continue;

            UnityEngine.XR.InputFeatureUsage<Vector2> vectorUsage =
                new UnityEngine.XR.InputFeatureUsage<Vector2>(usage.name);
            if (device.TryGetFeatureValue(vectorUsage, out Vector2 value) && value.sqrMagnitude > 0.0001f)
                return value;
        }

        return Vector2.zero;
    }

    private static Vector2 ReadInputSystemHandAxis(UnityEngine.InputSystem.Utilities.InternedString handUsage)
    {
        foreach (UnityEngine.InputSystem.InputDevice device in UnityEngine.InputSystem.InputSystem.devices)
        {
            if (!HasUsage(device, handUsage) && !LooksLikeHandDevice(device, handUsage))
                continue;

            Vector2 value;
            Vector2Control primaryAxis = device.TryGetChildControl<Vector2Control>("primary2DAxis");
            if (primaryAxis != null)
            {
                value = primaryAxis.ReadValue();
                if (value.sqrMagnitude > 0.0001f)
                    return value;
            }

            Vector2Control thumbstick = device.TryGetChildControl<Vector2Control>("thumbstick");
            if (thumbstick != null)
            {
                value = thumbstick.ReadValue();
                if (value.sqrMagnitude > 0.0001f)
                    return value;
            }

            Vector2Control touchpad = device.TryGetChildControl<Vector2Control>("touchpad");
            if (touchpad != null)
            {
                value = touchpad.ReadValue();
                if (value.sqrMagnitude > 0.0001f)
                    return value;
            }

            foreach (UnityEngine.InputSystem.InputControl control in device.allControls)
            {
                Vector2Control vectorControl = control as Vector2Control;
                if (vectorControl == null || !LooksLikeAxisUsage(vectorControl.name))
                    continue;

                value = vectorControl.ReadValue();
                if (value.sqrMagnitude > 0.0001f)
                    return value;
            }
        }

        return Vector2.zero;
    }

    private static bool LooksLikeAxisUsage(string name)
    {
        if (string.IsNullOrEmpty(name))
            return false;

        string lower = name.ToLowerInvariant();
        return lower.Contains("stick") ||
            lower.Contains("axis") ||
            lower.Contains("touchpad") ||
            lower.Contains("joystick") ||
            lower.Contains("move") ||
            lower.Contains("2d");
    }

    private static bool HasUsage(UnityEngine.InputSystem.InputDevice device, UnityEngine.InputSystem.Utilities.InternedString usage)
    {
        foreach (UnityEngine.InputSystem.Utilities.InternedString item in device.usages)
        {
            if (item == usage)
                return true;
        }

        return false;
    }

    private static bool LooksLikeHandDevice(UnityEngine.InputSystem.InputDevice device, UnityEngine.InputSystem.Utilities.InternedString usage)
    {
        if (device == null)
            return false;

        string text = (device.name + " " + device.displayName + " " + device.description.product).ToLowerInvariant();
        bool wantsLeft = usage == UnityEngine.InputSystem.CommonUsages.LeftHand;
        bool wantsRight = usage == UnityEngine.InputSystem.CommonUsages.RightHand;

        return (wantsLeft && text.Contains("left")) ||
            (wantsRight && text.Contains("right"));
    }

    private void LogInputSnapshotIfNeeded(string reason = "")
    {
        if (!debugInput || Time.unscaledTime < nextDebugInputTime)
            return;

        nextDebugInputTime = Time.unscaledTime + Mathf.Max(0.5f, debugInputIntervalSeconds);

        Vector2 moveActionValue = moveAction != null && moveAction.action != null
            ? moveAction.action.ReadValue<Vector2>()
            : Vector2.zero;
        Vector2 leftXR = ReadXRThumbstick(UnityEngine.XR.XRNode.LeftHand);
        Vector2 leftInputSystem = ReadInputSystemHandAxis(UnityEngine.InputSystem.CommonUsages.LeftHand);
        Vector2 finalMove = ReadMoveInput();
        Vector2 turnActionValue = turnAction != null && turnAction.action != null
            ? turnAction.action.ReadValue<Vector2>()
            : Vector2.zero;
        Vector2 rightXR = ReadXRThumbstick(UnityEngine.XR.XRNode.RightHand);
        Vector2 rightInputSystem = ReadInputSystemHandAxis(UnityEngine.InputSystem.CommonUsages.RightHand);
        Vector2 finalTurn = ReadTurnInput();

        Debug.Log(
            "LeftStickMoveController input: " +
            "moveAction=" + moveActionValue +
            ", leftXR=" + leftXR +
            ", leftInputSystem=" + leftInputSystem +
            ", finalMove=" + finalMove +
            ", turnAction=" + turnActionValue +
            ", rightXR=" + rightXR +
            ", rightInputSystem=" + rightInputSystem +
            ", finalTurn=" + finalTurn +
            ", invertRightStickTurn=" + invertRightStickTurn +
            ", enableRightStickVerticalMove=" + enableRightStickVerticalMove +
            ", invertRightStickVerticalMove=" + invertRightStickVerticalMove +
            ", useGravity=" + useGravity +
            ", lockRigHeight=" + lockRigHeight +
            ", useCharacterControllerMove=" + useCharacterControllerMove +
            ", updateCharacterControllerFromHead=" + updateCharacterControllerFromHead +
            ", characterControllerPresent=" + (characterController != null) +
            ", characterControllerEnabled=" + (characterController != null && characterController.enabled) +
            ", headTransform=" + (headTransform != null ? headTransform.name : "NULL") +
            ", reason=" + reason +
            ", xrOriginPos=" + transform.position);
    }

    private void UpdateDebugHud()
    {
        UpdateDebugHud(string.Empty);
    }

    private void UpdateDebugHud(string overrideLine)
    {
        if (!showDebugHud)
            return;

        EnsureDebugHud();
        if (debugHudText == null)
            return;

        if (!string.IsNullOrEmpty(overrideLine))
        {
            debugHudText.text =
                "Move paused" +
                "\n" + overrideLine +
                "\nOrigin " + transform.position.ToString("F2");
            return;
        }

        Vector2 move = ReadMoveInput();
        Vector2 turn = ReadTurnInput();
        debugHudText.text =
            "Move L " + move.ToString("F2") +
            "\nTurn R " + turn.ToString("F2") +
            "\nOrigin " + transform.position.ToString("F2");
    }

    private void EnsureDebugHud()
    {
        if (!showDebugHud || debugHudText != null)
            return;

        Transform parent = headTransform != null ? headTransform : (Camera.main != null ? Camera.main.transform : transform);
        GameObject hudObject = new GameObject("MoveDebugHud");
        hudObject.transform.SetParent(parent, false);
        hudObject.transform.localPosition = debugHudLocalPosition;
        hudObject.transform.localRotation = Quaternion.identity;
        hudObject.transform.localScale = Vector3.one * 0.003f;

        debugHudText = hudObject.AddComponent<TextMesh>();
        debugHudText.fontSize = 42;
        debugHudText.characterSize = 0.1f;
        debugHudText.anchor = TextAnchor.MiddleLeft;
        debugHudText.alignment = TextAlignment.Left;
        debugHudText.color = Color.green;
        debugHudText.text = "Move input: init";
    }

    private void EnsureLockedRigHeight()
    {
        if (!lockRigHeight)
            return;

        if (!rigHeightLocked)
        {
            lockedRigY = transform.position.y;
            rigHeightLocked = true;
            Debug.Log("LeftStickMoveController locked XR rig height at y=" + lockedRigY);
        }
    }

    private void RestoreLockedRigHeight()
    {
        if (!lockRigHeight || !rigHeightLocked)
            return;

        Vector3 position = transform.position;
        if (Mathf.Abs(position.y - lockedRigY) > 0.0001f)
        {
            position.y = lockedRigY;
            transform.position = position;
        }
    }

    private void MoveVertical(float delta)
    {
        if (Mathf.Abs(delta) < 0.0001f)
            return;

        if (characterController != null && characterController.enabled)
            MoveRig(Vector3.up * delta);
        else
            transform.position += Vector3.up * delta;

        if (lockRigHeight)
        {
            lockedRigY = transform.position.y;
            rigHeightLocked = true;
        }
    }

    private static bool EnableActionIfNeeded(InputActionReference actionReference)
    {
        if (actionReference == null || actionReference.action == null || actionReference.action.enabled)
            return false;

        actionReference.action.Enable();
        return true;
    }

    private static void DisableActionIfEnabledByScript(InputActionReference actionReference, bool enabledByScript)
    {
        if (!enabledByScript || actionReference == null || actionReference.action == null)
            return;

        actionReference.action.Disable();
    }

    private void UpdateCharacterControllerToHead()
    {
        float headLocalY = Mathf.Abs(headTransform.localPosition.y);
        characterController.height = Mathf.Max(minHeight, headLocalY);

        Vector3 center = Vector3.zero;
        center.x = headTransform.localPosition.x;
        center.z = headTransform.localPosition.z;
        center.y = characterController.height / 2f + skinWidthOffset;
        characterController.center = center;
    }

    private void MoveRig(Vector3 delta)
    {
        if (delta.sqrMagnitude < 0.00000001f)
            return;

        if (useCharacterControllerMove && characterController != null && characterController.enabled)
            characterController.Move(delta);
        else
            transform.position += delta;
    }

    private void ResolveRuntimeReferences()
    {
        if (characterController == null)
            characterController = GetComponent<CharacterController>();

        if (!autoResolveHeadTransform && headTransform != null)
            return;

        if (headTransform != null && headTransform.gameObject.activeInHierarchy)
            return;

        Camera candidate = FindBestCamera();
        if (candidate == null)
            return;

        headTransform = candidate.transform;
        cameraOffset = headTransform.parent;
    }

    private Camera FindBestCamera()
    {
        Camera[] cameras = FindObjectsOfType<Camera>(true);
        foreach (Camera camera in cameras)
        {
            if (camera == null || !camera.enabled || !camera.gameObject.activeInHierarchy)
                continue;

            if (camera.transform.IsChildOf(transform))
                return camera;
        }

        if (Camera.main != null && Camera.main.enabled && Camera.main.gameObject.activeInHierarchy)
            return Camera.main;

        foreach (Camera camera in cameras)
        {
            if (camera != null && camera.enabled && camera.gameObject.activeInHierarchy)
                return camera;
        }

        return null;
    }
}
