using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class XRControllerVisibilityFix : MonoBehaviour
{
    private const string LeftControllerName = "Left Controller";
    private const string RightControllerName = "Right Controller";
    private const string LeftVisualName = "Left Controller Visual";
    private const string RightVisualName = "Right Controller Visual";
    private const string RuntimeVisualName = "PICO Runtime Controller Visual";

    public bool drivePoseFromXRNode = true;
    public bool createModelWhenMissing = true;
    public bool forceVisualsVisible = true;
    public bool showFallbackPoseWhenPoseMissing = true;
    public float rescanIntervalSeconds = 1f;
    public float diagnosticIntervalSeconds = 2f;
    public Vector3 modelLocalOffset = new Vector3(0f, 0f, -0.05f);
    public Vector3 fallbackLeftLocalOffset = new Vector3(-0.22f, -0.25f, 0.55f);
    public Vector3 fallbackRightLocalOffset = new Vector3(0.22f, -0.25f, 0.55f);
    public bool repairMissingMovementController = true;
    public bool repairRightRayFallback = true;
    public bool repairInteractionManagerBindings = true;

    private static XRControllerVisibilityFix instance;

    private readonly Dictionary<int, ControllerBinding> bindings = new Dictionary<int, ControllerBinding>();
    private float nextRescanTime;
    private float nextDiagnosticTime;
    private GameObject leftModelPrefab;
    private GameObject rightModelPrefab;
    private float nextRepairTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null)
            return;

        GameObject root = new GameObject("XR Controller Visibility Fix");
        DontDestroyOnLoad(root);
        instance = root.AddComponent<XRControllerVisibilityFix>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
        LoadControllerPrefabs();
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;

        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Start()
    {
        RescanControllers();
    }

    private void LateUpdate()
    {
        if (Time.unscaledTime >= nextRescanTime)
        {
            nextRescanTime = Time.unscaledTime + Mathf.Max(0.25f, rescanIntervalSeconds);
            RescanControllers();
        }

        if (Time.unscaledTime >= nextRepairTime)
        {
            nextRepairTime = Time.unscaledTime + Mathf.Max(0.25f, rescanIntervalSeconds);
            RepairRuntimeInputAndInteraction();
        }

        foreach (ControllerBinding binding in bindings.Values)
        {
            if (binding == null || binding.controller == null)
                continue;

            if (forceVisualsVisible)
                EnsureVisualVisible(binding);

            if (drivePoseFromXRNode)
                DriveControllerPose(binding, false);
        }

        if (Time.unscaledTime >= nextDiagnosticTime)
        {
            nextDiagnosticTime = Time.unscaledTime + Mathf.Max(0.5f, diagnosticIntervalSeconds);
            LogDiagnostics();
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RescanControllers();
    }

    private void LoadControllerPrefabs()
    {
        leftModelPrefab = Resources.Load<GameObject>("Prefabs/LeftControllerModel");
        rightModelPrefab = Resources.Load<GameObject>("Prefabs/RightControllerModel");

        Debug.Log(
            "XRControllerVisibilityFix loaded PICO controller prefabs. " +
            "left=" + (leftModelPrefab != null) +
            ", right=" + (rightModelPrefab != null));
    }

    private void RescanControllers()
    {
        bindings.Clear();

        Transform[] transforms = FindObjectsOfType<Transform>(true);
        foreach (Transform transform in transforms)
        {
            if (transform == null)
                continue;

            if (string.Equals(transform.name, LeftControllerName, StringComparison.OrdinalIgnoreCase))
                RegisterController(transform, XRNode.LeftHand, true);
            else if (string.Equals(transform.name, RightControllerName, StringComparison.OrdinalIgnoreCase))
                RegisterController(transform, XRNode.RightHand, false);
        }

        RepairRuntimeInputAndInteraction();
    }

    private void RegisterController(Transform controller, XRNode node, bool leftHand)
    {
        int id = controller.GetInstanceID();
        if (bindings.ContainsKey(id))
            return;

        ControllerBinding binding = new ControllerBinding
        {
            controller = controller,
            node = node,
            leftHand = leftHand,
            visualRoot = ResolveVisualRoot(controller, leftHand)
        };

        if (createModelWhenMissing)
            EnsureControllerModel(binding);

        EnsureVisualVisible(binding);
        DriveControllerPose(binding, true);
        bindings.Add(id, binding);
    }

    private Transform ResolveVisualRoot(Transform controller, bool leftHand)
    {
        string visualName = leftHand ? LeftVisualName : RightVisualName;
        Transform visual = FindChildByName(controller, visualName);
        if (visual != null)
            return visual;

        Transform runtimeVisual = FindChildByName(controller, RuntimeVisualName);
        if (runtimeVisual != null)
            return runtimeVisual;

        return controller;
    }

    private void EnsureControllerModel(ControllerBinding binding)
    {
        if (binding == null || binding.controller == null)
            return;

        if (HasControllerMesh(binding.visualRoot))
            return;

        Transform existingRuntimeVisual = FindChildByName(binding.controller, RuntimeVisualName);
        if (existingRuntimeVisual != null)
        {
            binding.visualRoot = existingRuntimeVisual;
            return;
        }

        GameObject visualRoot = new GameObject(RuntimeVisualName);
        visualRoot.transform.SetParent(binding.controller, false);
        visualRoot.transform.localPosition = modelLocalOffset;
        visualRoot.transform.localRotation = Quaternion.identity;
        visualRoot.transform.localScale = Vector3.one;
        visualRoot.layer = binding.controller.gameObject.layer;

        GameObject prefab = binding.leftHand ? leftModelPrefab : rightModelPrefab;
        if (prefab != null)
        {
            GameObject model = Instantiate(prefab, visualRoot.transform);
            model.name = prefab.name;
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
        }
        else
        {
            CreateFallbackControllerMarker(visualRoot.transform, binding.leftHand);
        }

        binding.visualRoot = visualRoot.transform;
        Debug.Log(
            "XRControllerVisibilityFix created runtime controller visual. " +
            "hand=" + (binding.leftHand ? "Left" : "Right") +
            ", controller=" + GetPath(binding.controller) +
            ", usedPicoPrefab=" + (prefab != null));
    }

    private void CreateFallbackControllerMarker(Transform parent, bool leftHand)
    {
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        marker.name = leftHand ? "Left Controller Fallback Marker" : "Right Controller Fallback Marker";
        marker.transform.SetParent(parent, false);
        marker.transform.localPosition = Vector3.zero;
        marker.transform.localRotation = Quaternion.identity;
        marker.transform.localScale = new Vector3(0.055f, 0.035f, 0.16f);
        marker.layer = parent.gameObject.layer;

        Collider collider = marker.GetComponent<Collider>();
        if (collider != null)
            Destroy(collider);

        Renderer renderer = marker.GetComponent<Renderer>();
        if (renderer != null)
            renderer.material.color = leftHand ? new Color(0.15f, 0.55f, 1f) : new Color(1f, 0.45f, 0.15f);
    }

    private void EnsureVisualVisible(ControllerBinding binding)
    {
        if (binding == null || binding.controller == null || binding.visualRoot == null)
            return;

        if (!binding.controller.gameObject.activeSelf)
            binding.controller.gameObject.SetActive(true);

        if (!binding.visualRoot.gameObject.activeSelf)
            binding.visualRoot.gameObject.SetActive(true);

        Renderer[] renderers = binding.visualRoot.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null)
                continue;

            if (!renderer.gameObject.activeSelf)
                renderer.gameObject.SetActive(true);

            if (!renderer.enabled)
                renderer.enabled = true;
        }
    }

    private void RepairRuntimeInputAndInteraction()
    {
        if (repairMissingMovementController)
            EnsureMovementControllers();

        if (repairRightRayFallback)
            EnsureRayFallbacks();

        if (repairInteractionManagerBindings)
            RepairInteractionManagerBindings();

        EnsureInputActionManagersEnabled();
    }

    private void EnsureMovementControllers()
    {
        Transform[] transforms = FindObjectsOfType<Transform>(true);
        foreach (Transform transform in transforms)
        {
            if (transform == null || !transform.name.Contains("XR Origin"))
                continue;

            LeftStickMoveController moveController = transform.GetComponent<LeftStickMoveController>();
            bool created = false;
            if (moveController == null)
            {
                moveController = transform.gameObject.AddComponent<LeftStickMoveController>();
                created = true;
            }

            Camera xrCamera = FindCameraUnder(transform);
            if (xrCamera != null)
            {
                moveController.headTransform = xrCamera.transform;
                moveController.cameraOffset = xrCamera.transform.parent;
            }
            else if (Camera.main != null)
            {
                moveController.headTransform = Camera.main.transform;
                moveController.cameraOffset = Camera.main.transform.parent;
            }

            moveController.useXRInputFallback = true;
            moveController.lockRigHeight = true;
            moveController.useCharacterControllerMove = false;
            moveController.autoResolveHeadTransform = true;
            moveController.debugInput = true;

            if (created)
            {
                Debug.Log(
                    "XRControllerVisibilityFix added LeftStickMoveController. " +
                    "xrOrigin=" + GetPath(transform) +
                    ", scene=" + transform.gameObject.scene.name +
                    ", head=" + (moveController.headTransform != null ? GetPath(moveController.headTransform) : "NULL"));
            }
        }
    }

    private void EnsureRayFallbacks()
    {
        foreach (ControllerBinding binding in bindings.Values)
        {
            if (binding == null || binding.controller == null)
                continue;

            XRRayExhibitClickFallback existing = binding.controller.GetComponentInChildren<XRRayExhibitClickFallback>(true);
            if (existing != null)
            {
                existing.controllerNode = binding.leftHand ? XRNode.LeftHand : XRNode.RightHand;
                existing.useInputSystemFallback = true;
                continue;
            }

            GameObject target = binding.controller.gameObject;
            if (target.GetComponent<XRRayInteractor>() == null)
                target.AddComponent<XRRayInteractor>();

            XRRayExhibitClickFallback fallback = target.AddComponent<XRRayExhibitClickFallback>();
            fallback.controllerNode = binding.leftHand ? XRNode.LeftHand : XRNode.RightHand;
            fallback.useInputSystemFallback = true;
            fallback.debugInput = true;
            fallback.showDebugHud = true;

            Debug.Log(
                "XRControllerVisibilityFix added controller click fallback. " +
                "hand=" + (binding.leftHand ? "Left" : "Right") +
                "controller=" + GetPath(binding.controller) +
                ", scene=" + binding.controller.gameObject.scene.name);
        }
    }

    private void EnsureInputActionManagersEnabled()
    {
        InputActionManager[] managers = FindObjectsOfType<InputActionManager>(true);
        foreach (InputActionManager manager in managers)
        {
            if (manager == null)
                continue;

            if (!manager.enabled)
                manager.enabled = true;

            if (!manager.gameObject.activeSelf)
                manager.gameObject.SetActive(true);

            manager.EnableInput();
        }
    }

    private void RepairInteractionManagerBindings()
    {
        XRInteractionManager[] managers = FindObjectsOfType<XRInteractionManager>(true);
        XRSimpleInteractable[] interactables = FindObjectsOfType<XRSimpleInteractable>(true);
        foreach (XRSimpleInteractable interactable in interactables)
        {
            if (interactable == null)
                continue;

            if (!interactable.gameObject.activeInHierarchy)
                continue;

            XRInteractionManager manager = FindBestInteractionManager(interactable.gameObject.scene, managers);
            if (manager == null)
                continue;

            if (interactable.interactionManager != manager)
                interactable.interactionManager = manager;
        }

        XRBaseInteractor[] interactors = FindObjectsOfType<XRBaseInteractor>(true);
        foreach (XRBaseInteractor interactor in interactors)
        {
            if (interactor == null)
                continue;

            if (!interactor.gameObject.activeInHierarchy)
                continue;

            XRInteractionManager manager = FindBestInteractionManager(interactor.gameObject.scene, managers);
            if (manager == null)
                continue;

            if (interactor.interactionManager != manager)
                interactor.interactionManager = manager;
        }
    }

    private static XRInteractionManager FindBestInteractionManager(Scene scene, XRInteractionManager[] managers)
    {
        XRInteractionManager fallback = null;
        foreach (XRInteractionManager manager in managers)
        {
            if (manager == null)
                continue;

            bool usable = manager.enabled && manager.gameObject.activeInHierarchy;
            if (!usable)
                continue;

            if (manager.gameObject.scene == scene)
                return manager;

            if (fallback == null)
                fallback = manager;
        }

        return fallback;
    }

    private static Camera FindCameraUnder(Transform root)
    {
        if (root == null)
            return null;

        Camera[] cameras = root.GetComponentsInChildren<Camera>(true);
        foreach (Camera camera in cameras)
        {
            if (camera != null && camera.enabled)
                return camera;
        }

        return cameras.Length > 0 ? cameras[0] : null;
    }

    private void DriveControllerPose(ControllerBinding binding, bool allowFallbackImmediately)
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(binding.node);
        Vector3 position = Vector3.zero;
        Quaternion rotation = Quaternion.identity;
        bool positionOk = device.isValid && device.TryGetFeatureValue(CommonUsages.devicePosition, out position);
        bool rotationOk = device.isValid && device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);

        if (positionOk)
            binding.controller.localPosition = position;
        else if (showFallbackPoseWhenPoseMissing && (allowFallbackImmediately || binding.controller.gameObject.activeInHierarchy))
            binding.controller.localPosition = ResolveFallbackLocalPosition(binding);

        if (rotationOk)
            binding.controller.localRotation = rotation;
        else if (showFallbackPoseWhenPoseMissing && (allowFallbackImmediately || binding.controller.gameObject.activeInHierarchy))
            binding.controller.localRotation = Quaternion.identity;
    }

    private Vector3 ResolveFallbackLocalPosition(ControllerBinding binding)
    {
        Vector3 offset = binding.leftHand ? fallbackLeftLocalOffset : fallbackRightLocalOffset;
        Transform camera = ResolveSiblingCamera(binding.controller);
        if (camera == null || binding.controller.parent == null)
            return new Vector3(offset.x, 1.1f + offset.y, offset.z);

        Vector3 world = camera.position +
            camera.right * offset.x +
            camera.up * offset.y +
            camera.forward * offset.z;

        return binding.controller.parent.InverseTransformPoint(world);
    }

    private Transform ResolveSiblingCamera(Transform controller)
    {
        if (controller == null || controller.parent == null)
            return Camera.main != null ? Camera.main.transform : null;

        Camera[] cameras = controller.parent.GetComponentsInChildren<Camera>(true);
        if (cameras.Length > 0)
            return cameras[0].transform;

        return Camera.main != null ? Camera.main.transform : null;
    }

    private void LogDiagnostics()
    {
        foreach (ControllerBinding binding in bindings.Values)
        {
            if (binding == null || binding.controller == null)
                continue;

            InputDevice device = InputDevices.GetDeviceAtXRNode(binding.node);
            bool isTracked = false;
            InputTrackingState trackingState = InputTrackingState.None;
            Vector3 position = Vector3.zero;
            Quaternion rotation = Quaternion.identity;
            bool isTrackedOk = device.isValid && device.TryGetFeatureValue(CommonUsages.isTracked, out isTracked);
            bool trackingStateOk = device.isValid && device.TryGetFeatureValue(CommonUsages.trackingState, out trackingState);
            bool positionOk = device.isValid && device.TryGetFeatureValue(CommonUsages.devicePosition, out position);
            bool rotationOk = device.isValid && device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
            int meshRendererCount = CountControllerMeshRenderers(binding.visualRoot);

            Debug.Log(
                "XRControllerVisibilityFix diagnostic: " +
                "hand=" + (binding.leftHand ? "Left" : "Right") +
                ", scene=" + binding.controller.gameObject.scene.name +
                ", controller=" + GetPath(binding.controller) +
                ", activeInHierarchy=" + binding.controller.gameObject.activeInHierarchy +
                ", visual=" + (binding.visualRoot != null ? GetPath(binding.visualRoot) : "NULL") +
                ", visualActive=" + (binding.visualRoot != null && binding.visualRoot.gameObject.activeInHierarchy) +
                ", meshRenderers=" + meshRendererCount +
                ", deviceValid=" + device.isValid +
                ", deviceName=" + (device.isValid ? device.name : "NULL") +
                ", isTrackedOk=" + isTrackedOk +
                ", isTracked=" + isTracked +
                ", trackingStateOk=" + trackingStateOk +
                ", trackingState=" + trackingState +
                ", positionOk=" + positionOk +
                ", position=" + position +
                ", rotationOk=" + rotationOk +
                ", rotation=" + rotation.eulerAngles);
        }
    }

    private static bool HasControllerMesh(Transform root)
    {
        return CountControllerMeshRenderers(root) > 0;
    }

    private static int CountControllerMeshRenderers(Transform root)
    {
        if (root == null)
            return 0;

        int count = 0;
        MeshRenderer[] meshRenderers = root.GetComponentsInChildren<MeshRenderer>(true);
        SkinnedMeshRenderer[] skinnedRenderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        count += meshRenderers.Length;
        count += skinnedRenderers.Length;
        return count;
    }

    private static Transform FindChildByName(Transform root, string childName)
    {
        if (root == null)
            return null;

        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child != root && string.Equals(child.name, childName, StringComparison.OrdinalIgnoreCase))
                return child;
        }

        return null;
    }

    private static string GetPath(Transform transform)
    {
        if (transform == null)
            return "NULL";

        string path = transform.name;
        Transform parent = transform.parent;
        while (parent != null)
        {
            path = parent.name + "/" + path;
            parent = parent.parent;
        }

        return path;
    }

    private class ControllerBinding
    {
        public Transform controller;
        public Transform visualRoot;
        public XRNode node;
        public bool leftHand;
    }
}
