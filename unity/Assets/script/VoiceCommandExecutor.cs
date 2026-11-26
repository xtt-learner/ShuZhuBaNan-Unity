using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

public class VoiceCommandExecutor : MonoBehaviour
{
    [System.Serializable]
    public class SceneRoute
    {
        public string sceneName;
        public string displayName;
        public string[] aliases;
        public string spawnPointName = "SpawnPoint";
        public string spawnPointId;
        public VideoClip transitionVideoClip;
        public string transitionVideoUrl;
    }

    [Header("References")]
    public Transform xrOrigin;
    public Transform headTransform;
    public Transform[] tourPoints;
    public VoiceApiClient apiClient;
    public AudioSource tourNarrationAudioSource;

    [Header("Tour Defaults")]
    public float defaultTourSpeed = 1.0f;
    public float defaultTourRadius = 3.0f;
    public float defaultTourDurationSeconds = 18f;
    public float waypointPauseSeconds = 1.2f;
    public bool disableManualMoveDuringTour = true;
    public bool autoFindNamedTourPoints = true;
    public string tourPointsParentName = "VoiceTarget";
    public string alternateTourPointsParentName = "Voice Target";
    public string tourPointNamePrefix = "TourPoint";
    public bool allowCircularFallbackWhenNoTourPoints = false;
    public bool rotateRigDuringTour = false;
    public float tourArrivalDistance = 0.15f;
    public float tourSegmentWarningDistance = 2.5f;
    public bool alignHeadToFirstTourPointOnStart = true;
    public bool tourPointsRepresentHeadPosition = true;
    public bool useCharacterControllerDuringTour = false;
    public bool requireExplicitTeleportAnchorForExhibits = true;
    public bool allowFallbackGameObjectTeleport = false;
    public bool keepCurrentEyeHeightOnTeleport = true;

    [Header("Tour Narration")]
    public bool enableTourNarration = true;
    public bool preferLocalTourNarration = true;
    public bool useBackendTourText = true;
    public string tourNarrationSessionId = "tour";

    [Header("Highlight Tour")]
    public CourtyardHighlightTourPlayer highlightTourPlayer;
    public bool playNarrationDuringHighlightTour = true;

    [Header("Scene Structure Labels")]
    public SceneStructureLabelController sceneStructureLabelController;

    [Header("Keyboard Debug")]
    public bool enableKeyboardDebugShortcuts = true;
    public KeyCode showSceneStructureLabelsLegacyKey = KeyCode.F8;
    public KeyCode hideSceneStructureLabelsLegacyKey = KeyCode.F9;
    public KeyCode toggleSceneStructureLabelsLegacyKey = KeyCode.F10;
#if ENABLE_INPUT_SYSTEM
    public UnityEngine.InputSystem.Key showSceneStructureLabelsInputSystemKey = UnityEngine.InputSystem.Key.F8;
    public UnityEngine.InputSystem.Key hideSceneStructureLabelsInputSystemKey = UnityEngine.InputSystem.Key.F9;
    public UnityEngine.InputSystem.Key toggleSceneStructureLabelsInputSystemKey = UnityEngine.InputSystem.Key.F10;
#endif

    [Header("Cross Scene Navigation")]
    public bool allowSceneSwitching = true;
    public bool allowSceneNameFallback = true;
    public SceneRoute[] sceneRoutes;

    private Coroutine tourCoroutine;
    private LeftStickMoveController manualMoveController;
    private CharacterController characterController;
    private bool manualMoveWasEnabled;
    private bool manualMoveDisabledByTour;
    private Coroutine tourNarrationCoroutine;

    private void Awake()
    {
        if (apiClient == null)
            apiClient = GetComponent<VoiceApiClient>();

        if (tourNarrationAudioSource == null)
            tourNarrationAudioSource = GetComponent<AudioSource>();

        if (highlightTourPlayer == null)
            highlightTourPlayer = FindObjectOfType<CourtyardHighlightTourPlayer>(true);

        if (sceneStructureLabelController == null)
            sceneStructureLabelController = FindObjectOfType<SceneStructureLabelController>(true);

        if (xrOrigin == null)
        {
            GameObject originObject = GameObject.Find("XR Origin (XR Rig)");
            if (originObject != null)
                xrOrigin = originObject.transform;
        }

        if (headTransform == null && UnityEngine.Camera.main != null)
            headTransform = UnityEngine.Camera.main.transform;

        if (xrOrigin != null)
        {
            manualMoveController = xrOrigin.GetComponent<LeftStickMoveController>();
            characterController = xrOrigin.GetComponent<CharacterController>();
        }
    }

    private void Update()
    {
        HandleKeyboardDebugShortcuts();
    }

    public void Execute(VoiceCommand command)
    {
        if (command == null || string.IsNullOrWhiteSpace(command.type))
            return;

        string type = command.type.Trim().ToLowerInvariant();
        Debug.Log("Voice command received: " + type);

        switch (type)
        {
            case "exit_app":
                ExitApp();
                break;
            case "start_tour":
                StartTour(command);
                break;
            case "start_highlight_tour":
            case "highlight_tour":
                StartHighlightTour(command);
                break;
            case "stop_tour":
                StopTour();
                break;
            case "stop_highlight_tour":
                StopHighlightTour();
                break;
            case "show_scene_structure_labels":
            case "show_structure_labels":
                ShowSceneStructureLabels();
                break;
            case "hide_scene_structure_labels":
            case "hide_structure_labels":
                HideSceneStructureLabels();
                break;
            case "navigate_to":
                NavigateTo(command);
                break;
            default:
                Debug.LogWarning("Unsupported voice command: " + command.type);
                break;
        }
    }

    public void ExitApp()
    {
        Debug.Log("Voice command: exit_app");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    public void StartTour(VoiceCommand command)
    {
        if (xrOrigin == null)
        {
            Debug.LogError("VoiceCommandExecutor cannot start tour because xrOrigin is missing.");
            return;
        }

        Debug.Log("Voice start_tour requested.");
        StopTour();
        ResolveTourPointsIfNeeded();
        PlayTourNarrationIfAvailable();
        tourCoroutine = StartCoroutine(TourRoutine(command));
    }

    public void StartHighlightTour(VoiceCommand command)
    {
        Debug.Log("Voice start_highlight_tour requested.");

        if (tourCoroutine != null)
        {
            StopCoroutine(tourCoroutine);
            tourCoroutine = null;
            RestoreManualMove();
        }

        EnsureHighlightTourPlayer();
        if (highlightTourPlayer == null)
        {
            Debug.LogWarning("VoiceCommandExecutor could not start highlight tour because CourtyardHighlightTourPlayer is missing.");
            return;
        }

        highlightTourPlayer.StartHighlightTour();
        Debug.Log("Voice start_highlight_tour started highlight player immediately.");

        if (playNarrationDuringHighlightTour)
            PlayTourNarrationIfAvailable();
    }

    public void NavigateTo(VoiceCommand command)
    {
        if (xrOrigin == null)
        {
            Debug.LogError("VoiceCommandExecutor cannot navigate because xrOrigin is missing.");
            return;
        }

        string targetName = command.@params != null ? command.@params.target_name : null;
        if (string.IsNullOrWhiteSpace(targetName))
        {
            Debug.LogWarning("Voice navigate_to command did not include target_name.");
            return;
        }

        Debug.Log("Voice navigate_to requested. target=" + targetName);
        if (IsHighlightTourTarget(targetName))
        {
            StartHighlightTour(command);
            return;
        }

        StopTour();

        VoiceNavigationTarget target = FindNavigationTarget(targetName);
        if (target != null)
        {
            NavigateToNavigationTarget(target);
            Debug.Log("Voice navigation completed. target=" + target.ResolvedName);
            return;
        }

        ExhibitItem exhibit = FindExhibitTarget(targetName);
        if (exhibit != null)
        {
            ShowExhibit(exhibit);
            Debug.Log("Voice navigation completed via ExhibitItem. target=" + exhibit.exhibitName);
            return;
        }

        GameObject byName = FindGameObjectTarget(targetName);
        if (byName != null && allowFallbackGameObjectTeleport)
        {
            TeleportToTransform(byName.transform, byName.name, true, 1.4f);
            Debug.Log("Voice navigation completed via GameObject name. target=" + byName.name);
            return;
        }

        if (allowSceneSwitching &&
            (TryFindSceneRoute(targetName, out SceneRoute route) || TryFindBuiltInSceneRoute(targetName, out route)))
        {
            LoadSceneRoute(route, targetName);
            return;
        }

        if (allowSceneSwitching && allowSceneNameFallback && IsLikelySceneName(targetName))
        {
            LoadSceneRoute(
                new SceneRoute
                {
                    sceneName = targetName,
                    displayName = targetName,
                    spawnPointName = "SpawnPoint",
                },
                targetName);
            return;
        }

        Debug.LogWarning("Voice navigation target not found: " + targetName);
    }

    public void StopTour()
    {
        if (tourCoroutine != null)
        {
            StopCoroutine(tourCoroutine);
            tourCoroutine = null;
        }

        RestoreManualMove();
        StopHighlightTour();
        StopTourNarration();
        Debug.Log("Voice command: stop_tour");
    }

    public void StopHighlightTour()
    {
        if (highlightTourPlayer == null)
            highlightTourPlayer = FindObjectOfType<CourtyardHighlightTourPlayer>(true);

        if (highlightTourPlayer != null)
            highlightTourPlayer.StopHighlightTour();

        Debug.Log("Voice command: stop_highlight_tour");
    }

    public void ShowSceneStructureLabels()
    {
        EnsureSceneStructureLabelController();
        if (sceneStructureLabelController == null)
        {
            Debug.LogWarning("VoiceCommandExecutor could not show scene structure labels because controller is missing.");
            return;
        }

        int count = sceneStructureLabelController.ShowLabels();
        Debug.Log("Voice command: show_scene_structure_labels, count=" + count);
    }

    public void HideSceneStructureLabels()
    {
        EnsureSceneStructureLabelController();
        if (sceneStructureLabelController == null)
        {
            Debug.LogWarning("VoiceCommandExecutor could not hide scene structure labels because controller is missing.");
            return;
        }

        int count = sceneStructureLabelController.HideLabels();
        Debug.Log("Voice command: hide_scene_structure_labels, count=" + count);
    }

    private void HandleKeyboardDebugShortcuts()
    {
        if (!enableKeyboardDebugShortcuts)
            return;

        if (GetDebugKeyDown(showSceneStructureLabelsLegacyKey, GetShowSceneStructureLabelsInputSystemKey()))
        {
            ShowSceneStructureLabels();
            return;
        }

        if (GetDebugKeyDown(hideSceneStructureLabelsLegacyKey, GetHideSceneStructureLabelsInputSystemKey()))
        {
            HideSceneStructureLabels();
            return;
        }

        if (GetDebugKeyDown(toggleSceneStructureLabelsLegacyKey, GetToggleSceneStructureLabelsInputSystemKey()))
        {
            EnsureSceneStructureLabelController();
            if (sceneStructureLabelController != null)
                sceneStructureLabelController.ToggleLabels();
        }
    }

    private bool GetDebugKeyDown(KeyCode legacyKey, int inputSystemKeyCode)
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(legacyKey))
            return true;
#endif

#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard != null && inputSystemKeyCode >= 0)
        {
            UnityEngine.InputSystem.Controls.KeyControl key = keyboard[(UnityEngine.InputSystem.Key)inputSystemKeyCode];
            if (key != null && key.wasPressedThisFrame)
                return true;
        }
#endif

        return false;
    }

    private int GetShowSceneStructureLabelsInputSystemKey()
    {
#if ENABLE_INPUT_SYSTEM
        return (int)showSceneStructureLabelsInputSystemKey;
#else
        return -1;
#endif
    }

    private int GetHideSceneStructureLabelsInputSystemKey()
    {
#if ENABLE_INPUT_SYSTEM
        return (int)hideSceneStructureLabelsInputSystemKey;
#else
        return -1;
#endif
    }

    private int GetToggleSceneStructureLabelsInputSystemKey()
    {
#if ENABLE_INPUT_SYSTEM
        return (int)toggleSceneStructureLabelsInputSystemKey;
#else
        return -1;
#endif
    }

    public bool TryGetSceneRouteForSceneName(string sceneName, out SceneRoute route)
    {
        route = null;
        if (sceneRoutes == null || string.IsNullOrWhiteSpace(sceneName))
            return false;

        foreach (SceneRoute candidate in sceneRoutes)
        {
            if (candidate == null || string.IsNullOrWhiteSpace(candidate.sceneName))
                continue;

            if (string.Equals(candidate.sceneName.Trim(), sceneName.Trim(), System.StringComparison.OrdinalIgnoreCase))
            {
                route = candidate;
                return true;
            }
        }

        return false;
    }

    private IEnumerator TourRoutine(VoiceCommand command)
    {
        DisableManualMove();

        float speed = command.@params != null && command.@params.speed > 0.01f
            ? command.@params.speed
            : defaultTourSpeed;
        float radius = command.@params != null && command.@params.radius > 0.01f
            ? command.@params.radius
            : defaultTourRadius;
        float duration = command.@params != null && command.@params.duration_seconds > 0.01f
            ? command.@params.duration_seconds
            : defaultTourDurationSeconds;

        if (tourPoints != null && tourPoints.Length > 0)
        {
            Debug.Log(
                "Voice tour started. point_count=" + tourPoints.Length +
                ", rotateRigDuringTour=" + rotateRigDuringTour +
                ", alignHeadToFirstTourPointOnStart=" + alignHeadToFirstTourPointOnStart +
                ", tourPointsRepresentHeadPosition=" + tourPointsRepresentHeadPosition +
                ", useCharacterControllerDuringTour=" + useCharacterControllerDuringTour +
                ", xrOriginStart=" + xrOrigin.position +
                ", headStart=" + (headTransform != null ? headTransform.position.ToString() : "NULL"));
            LogResolvedTourRoute(tourPoints);

            if (alignHeadToFirstTourPointOnStart)
                AlignHeadToTourPoint(tourPoints[0], "tour_start");

            for (int index = 0; index < tourPoints.Length; index++)
            {
                Transform point = tourPoints[index];
                if (point == null)
                    continue;

                Debug.Log("Voice tour moving to waypoint " + (index + 1) + "/" + tourPoints.Length + ": " + point.name);
                yield return MoveTo(point.position, speed);
                if (rotateRigDuringTour)
                    FaceToward(point.position + point.forward);
                yield return new WaitForSeconds(waypointPauseSeconds);
            }
        }
        else
        {
            if (allowCircularFallbackWhenNoTourPoints)
            {
                Debug.LogWarning("Voice tour has no TourPoint route. Falling back to circular movement around current position.");
                yield return CircleAroundCurrentPosition(radius, duration, speed);
            }
            else
            {
                Debug.LogWarning("Voice tour has no TourPoint route. Tour movement skipped to avoid unintended movement through scene geometry.");
            }
        }

        tourCoroutine = null;
        RestoreManualMove();
    }

    private IEnumerator MoveTo(Vector3 targetPosition, float speed)
    {
        Vector3 targetRigPosition = ResolveRigPositionForTourPoint(targetPosition);

        while (GetTourMoveDistance(xrOrigin.position, targetRigPosition) > Mathf.Max(0.03f, tourArrivalDistance))
        {
            Vector3 next = Vector3.MoveTowards(xrOrigin.position, targetRigPosition, speed * Time.deltaTime);
            next.y = targetRigPosition.y;
            MoveRig(next - xrOrigin.position);
            if (rotateRigDuringTour)
                FaceToward(targetPosition);
            yield return null;
        }
    }

    private IEnumerator CircleAroundCurrentPosition(float radius, float durationSeconds, float speed)
    {
        Vector3 center = xrOrigin.position;
        float elapsed = 0f;
        float angularSpeed = Mathf.Max(8f, speed / Mathf.Max(0.1f, radius) * Mathf.Rad2Deg);

        while (elapsed < durationSeconds)
        {
            elapsed += Time.deltaTime;
            float angle = elapsed * angularSpeed * Mathf.Deg2Rad;
            Vector3 target = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            target.y = center.y;

            Vector3 delta = Vector3.MoveTowards(xrOrigin.position, target, speed * Time.deltaTime) - xrOrigin.position;
            MoveRig(delta);
            if (rotateRigDuringTour)
                FaceToward(center);
            yield return null;
        }
    }

    private void MoveRig(Vector3 delta)
    {
        if (useCharacterControllerDuringTour && characterController != null && characterController.enabled)
            characterController.Move(delta);
        else
            xrOrigin.position += delta;
    }

    private void AlignHeadToTourPoint(Transform point, string reason)
    {
        if (point == null || xrOrigin == null || headTransform == null)
            return;

        CharacterController controller = characterController;
        bool controllerWasEnabled = controller != null && controller.enabled;
        if (controllerWasEnabled)
            controller.enabled = false;

        Vector3 beforeOrigin = xrOrigin.position;
        Vector3 beforeHead = headTransform.position;
        Vector3 headOffset = headTransform.position - xrOrigin.position;
        xrOrigin.position = point.position - headOffset;

        if (controllerWasEnabled)
            controller.enabled = true;

        if (manualMoveController != null)
            manualMoveController.ResetHeightLock();

        Debug.Log(
            "Voice tour aligned head to tour point. reason=" + reason +
            ", point=" + point.name +
            ", pointWorld=" + point.position +
            ", originBefore=" + beforeOrigin +
            ", headBefore=" + beforeHead +
            ", originAfter=" + xrOrigin.position +
            ", headAfter=" + headTransform.position +
            ", headDistanceToPoint=" + Vector3.Distance(headTransform.position, point.position).ToString("0.000"));
    }

    private void NavigateToNavigationTarget(VoiceNavigationTarget target)
    {
        ExhibitItem exhibit = target.GetComponent<ExhibitItem>();
        bool isExhibit = exhibit != null || target.targetType == VoiceNavigationTarget.TargetType.Exhibit;

        if (!isExhibit || !requireExplicitTeleportAnchorForExhibits || target.teleportAnchor != null)
        {
            Transform anchor = target.Anchor;
            TeleportToTransform(anchor, target.ResolvedName, target.faceTargetForward, target.arrivalOffsetMeters);
        }
        else
        {
            Debug.Log(
                "Voice navigation skipped teleport for exhibit without explicit teleportAnchor. target=" +
                target.ResolvedName);
        }

        if (exhibit != null)
            ShowExhibit(exhibit);
    }

    private void ShowExhibit(ExhibitItem exhibit)
    {
        if (exhibit == null)
            return;

        if (ExhibitViewerManager.Instance != null)
            ExhibitViewerManager.Instance.ShowExhibit(exhibit);
        else
            ExhibitDisplayZoneController.ShowFor(exhibit);
    }

    private void TeleportToTransform(Transform target, string label, bool faceForward, float offsetMeters)
    {
        if (target == null || xrOrigin == null)
            return;

        CharacterController controller = characterController;
        bool controllerWasEnabled = controller != null && controller.enabled;
        if (controllerWasEnabled)
            controller.enabled = false;

        Vector3 approachDirection = ResolveApproachDirection(target);
        Vector3 desiredEyePosition = target.position - approachDirection * Mathf.Max(0f, offsetMeters);
        if (keepCurrentEyeHeightOnTeleport && headTransform != null)
            desiredEyePosition.y = headTransform.position.y;
        else
            desiredEyePosition.y = target.position.y;

        if (faceForward)
        {
            Vector3 lookDirection = target.position - desiredEyePosition;
            lookDirection.y = 0f;
            if (lookDirection.sqrMagnitude > 0.001f)
                xrOrigin.rotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
        }

        if (headTransform != null)
        {
            Vector3 eyeOffset = headTransform.position - xrOrigin.position;
            xrOrigin.position = desiredEyePosition - eyeOffset;
        }
        else
        {
            xrOrigin.position = desiredEyePosition;
        }

        if (controllerWasEnabled)
            controller.enabled = true;

        Debug.Log("Teleported XR Origin to voice navigation target: " + label);
    }

    private void FaceToward(Vector3 targetPosition)
    {
        Vector3 direction = targetPosition - xrOrigin.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        xrOrigin.rotation = Quaternion.RotateTowards(xrOrigin.rotation, targetRotation, 80f * Time.deltaTime);
    }

    private void DisableManualMove()
    {
        if (!disableManualMoveDuringTour || manualMoveController == null)
            return;

        manualMoveWasEnabled = manualMoveController.enabled;
        manualMoveController.enabled = false;
        manualMoveDisabledByTour = true;
    }

    private void RestoreManualMove()
    {
        if (!disableManualMoveDuringTour || manualMoveController == null || !manualMoveDisabledByTour)
            return;

        manualMoveController.enabled = manualMoveWasEnabled;
        manualMoveDisabledByTour = false;
    }

    private static Vector3 Flatten(Vector3 value)
    {
        value.y = 0f;
        return value;
    }

    private Vector3 ResolveApproachDirection(Transform target)
    {
        Vector3 fromViewer = headTransform != null
            ? target.position - headTransform.position
            : target.position - xrOrigin.position;
        fromViewer.y = 0f;
        if (fromViewer.sqrMagnitude > 0.001f)
            return fromViewer.normalized;

        Vector3 forward = target.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude > 0.001f)
            return forward.normalized;

        return Vector3.forward;
    }

    private VoiceNavigationTarget FindNavigationTarget(string query)
    {
        string normalizedQuery = Normalize(query);
        VoiceNavigationTarget[] targets = FindObjectsOfType<VoiceNavigationTarget>(true);
        VoiceNavigationTarget partialMatch = null;

        foreach (VoiceNavigationTarget target in targets)
        {
            if (target == null)
                continue;

            if (Matches(normalizedQuery, target.ResolvedName) ||
                Matches(normalizedQuery, target.targetId) ||
                MatchesAny(normalizedQuery, target.aliases))
            {
                return target;
            }

            string targetName = Normalize(target.ResolvedName);
            if (partialMatch == null &&
                !string.IsNullOrEmpty(targetName) &&
                (targetName.Contains(normalizedQuery) || normalizedQuery.Contains(targetName)))
            {
                partialMatch = target;
            }
        }

        return partialMatch;
    }

    private ExhibitItem FindExhibitTarget(string query)
    {
        string normalizedQuery = Normalize(query);
        ExhibitItem[] exhibits = FindObjectsOfType<ExhibitItem>(true);
        ExhibitItem partialMatch = null;

        foreach (ExhibitItem exhibit in exhibits)
        {
            if (exhibit == null)
                continue;

            if (Matches(normalizedQuery, exhibit.exhibitName) || Matches(normalizedQuery, exhibit.exhibitId))
                return exhibit;

            string exhibitName = Normalize(exhibit.exhibitName);
            if (partialMatch == null &&
                !string.IsNullOrEmpty(exhibitName) &&
                (exhibitName.Contains(normalizedQuery) || normalizedQuery.Contains(exhibitName)))
            {
                partialMatch = exhibit;
            }
        }

        return partialMatch;
    }

    private GameObject FindGameObjectTarget(string query)
    {
        string normalizedQuery = Normalize(query);
        Transform[] transforms = FindObjectsOfType<Transform>(true);
        GameObject partialMatch = null;

        foreach (Transform item in transforms)
        {
            if (item == null)
                continue;

            string itemName = Normalize(item.name);
            if (itemName == normalizedQuery)
                return item.gameObject;

            if (partialMatch == null &&
                !string.IsNullOrEmpty(itemName) &&
                (itemName.Contains(normalizedQuery) || normalizedQuery.Contains(itemName)))
            {
                partialMatch = item.gameObject;
            }
        }

        return partialMatch;
    }

    private bool MatchesAny(string normalizedQuery, string[] values)
    {
        if (values == null)
            return false;

        foreach (string value in values)
        {
            if (Matches(normalizedQuery, value))
                return true;
        }

        return false;
    }

    private bool Matches(string normalizedQuery, string candidate)
    {
        string normalizedCandidate = Normalize(candidate);
        return !string.IsNullOrEmpty(normalizedQuery) &&
            !string.IsNullOrEmpty(normalizedCandidate) &&
            normalizedQuery == normalizedCandidate;
    }

    private string Normalize(string value)
    {
        value = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return Regex.Replace(value, @"[^\p{L}\p{Nd}]+", string.Empty);
    }

    private bool TryFindSceneRoute(string query, out SceneRoute route)
    {
        route = null;
        if (sceneRoutes == null || sceneRoutes.Length == 0)
            return false;

        string normalizedQuery = Normalize(query);
        SceneRoute partialMatch = null;

        foreach (SceneRoute candidate in sceneRoutes)
        {
            if (candidate == null || string.IsNullOrWhiteSpace(candidate.sceneName))
                continue;

            if (Matches(normalizedQuery, candidate.displayName) ||
                Matches(normalizedQuery, candidate.sceneName) ||
                MatchesAny(normalizedQuery, candidate.aliases))
            {
                route = candidate;
                Debug.Log("Voice scene route matched from inspector. query=" + query + ", scene=" + route.sceneName);
                return true;
            }

            string normalizedDisplayName = Normalize(candidate.displayName);
            string normalizedSceneName = Normalize(candidate.sceneName);
            if (partialMatch == null &&
                (
                    (!string.IsNullOrEmpty(normalizedDisplayName) &&
                     (normalizedDisplayName.Contains(normalizedQuery) || normalizedQuery.Contains(normalizedDisplayName))) ||
                    (!string.IsNullOrEmpty(normalizedSceneName) &&
                     (normalizedSceneName.Contains(normalizedQuery) || normalizedQuery.Contains(normalizedSceneName)))
                ))
            {
                partialMatch = candidate;
            }
        }

        route = partialMatch;
        if (route != null)
            Debug.Log("Voice scene route matched from inspector. query=" + query + ", scene=" + route.sceneName);
        return route != null;
    }

    private bool TryFindBuiltInSceneRoute(string query, out SceneRoute route)
    {
        route = null;
        string normalizedQuery = Normalize(query);

        if (ContainsAny(normalizedQuery, "前门大厅", "前门大庭", "千门大厅", "qianmendating"))
        {
            route = new SceneRoute
            {
                sceneName = "qianmendating",
                displayName = "前门大厅",
                spawnPointName = "SpawnPoint",
                spawnPointId = "default",
            };
        }
        else if (ContainsAny(normalizedQuery, "西侧展厅", "西侧展馆", "西展厅", "SampleScene"))
        {
            route = new SceneRoute
            {
                sceneName = "SampleScene",
                displayName = "西侧展厅",
                spawnPointName = "SpawnPoint",
                spawnPointId = "default",
            };
        }

        else if (ContainsAny(normalizedQuery, "\u5C4B\u5B50", "\u5C4B\u5B50\u573A\u666F", "\u5C4B\u5B50\u6A21\u578B", "\u5C4B\u5B50\u4E00", "\u623F\u5B50", "\u4EA4\u4E92\u573A\u666F", "\u4EA4\u4E92", "\u5C4B\u5B50\u4EA4\u4E92\u573A\u666F", "mesh\u4EA4\u4E92\u573A\u666F", "\u7F51\u683C\u573A\u666F", "\u7F51\u683C\u6A21\u578B", "mesh", "mesh\u573A\u666F", "mesh\u6A21\u578B", "wuzi", "\u4E94\u5B50", "PICOtemplate_wuzi"))
        {
            route = new SceneRoute
            {
                sceneName = "PICOtemplate_wuzi",
                displayName = "\u5C4B\u5B50 Mesh \u573A\u666F",
                spawnPointName = "SpawnPoint",
                spawnPointId = "default",
            };
        }

        if (route == null)
            return false;

        Debug.Log("Voice built-in scene route matched. query=" + query + ", scene=" + route.sceneName);
        return true;
    }

    private bool ContainsAny(string normalizedQuery, params string[] candidates)
    {
        if (string.IsNullOrEmpty(normalizedQuery) || candidates == null)
            return false;

        foreach (string candidate in candidates)
        {
            string normalizedCandidate = Normalize(candidate);
            if (!string.IsNullOrEmpty(normalizedCandidate) &&
                (normalizedQuery.Contains(normalizedCandidate) || normalizedCandidate.Contains(normalizedQuery)))
            {
                return true;
            }
        }

        return false;
    }

    private void LoadSceneRoute(SceneRoute route, string requestedTargetName)
    {
        string sceneName = route.sceneName.Trim();
        string spawnPointName = string.IsNullOrWhiteSpace(route.spawnPointName) ? "SpawnPoint" : route.spawnPointName.Trim();
        string spawnPointId = string.IsNullOrWhiteSpace(route.spawnPointId) ? string.Empty : route.spawnPointId.Trim();

        VoiceSceneNavigationState.SetPendingSceneTarget(sceneName, spawnPointName, spawnPointId, requestedTargetName);
        Debug.Log(
            "Voice cross-scene navigation requested. target=" + requestedTargetName +
            ", scene=" + sceneName +
            ", spawnPointName=" + spawnPointName +
            ", spawnPointId=" + spawnPointId);

        if (SceneBootstrapLoader.Instance != null)
        {
            SceneTransitionVideoPlayer transitionVideoPlayer = SceneTransitionVideoPlayer.GetOrCreate();
            if (transitionVideoPlayer.HasVideoForScene(sceneName, route.transitionVideoClip, route.transitionVideoUrl))
            {
                transitionVideoPlayer.PlayThenLoadScene(
                    sceneName,
                    spawnPointName,
                    spawnPointId,
                    requestedTargetName,
                    route.transitionVideoClip,
                    route.transitionVideoUrl);
            }
            else
            {
                SceneBootstrapLoader.Instance.LoadContentScene(sceneName, spawnPointName, spawnPointId, requestedTargetName);
            }
        }
        else
        {
            Debug.LogWarning("SceneBootstrapLoader not found. Falling back to single-scene load.");
            SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        }
    }

    private bool IsLikelySceneName(string value)
    {
        return Regex.IsMatch(value ?? string.Empty, @"^[A-Za-z0-9_\-]+$");
    }

    private Vector3 ResolveRigPositionForTourPoint(Vector3 targetPosition)
    {
        if (!tourPointsRepresentHeadPosition)
        {
            Vector3 directRigPosition = targetPosition;
            directRigPosition.y = xrOrigin.position.y;
            return directRigPosition;
        }

        Vector3 targetRigPosition = targetPosition;

        if (headTransform == null)
        {
            targetRigPosition.y = xrOrigin.position.y;
            return targetRigPosition;
        }

        Vector3 headOffset = headTransform.position - xrOrigin.position;
        targetRigPosition.x -= headOffset.x;
        targetRigPosition.y -= headOffset.y;
        targetRigPosition.z -= headOffset.z;
        return targetRigPosition;
    }

    private float GetTourMoveDistance(Vector3 currentRigPosition, Vector3 targetRigPosition)
    {
        if (tourPointsRepresentHeadPosition)
            return Vector3.Distance(currentRigPosition, targetRigPosition);

        return Vector3.Distance(Flatten(currentRigPosition), Flatten(targetRigPosition));
    }

    private void ResolveTourPointsIfNeeded()
    {
        if (!autoFindNamedTourPoints)
            return;

        GameObject parentObject = FindTourPointsParentObject();
        Transform parent = parentObject != null ? parentObject.transform : null;

        Transform[] candidates = parent != null
            ? parent.GetComponentsInChildren<Transform>(true)
            : new Transform[0];

        if (parent == null)
        {
            Debug.LogWarning(
                "Voice tour route parent not found in current scene. " +
                "Expected parent name=" + tourPointsParentName +
                ", alternate=" + alternateTourPointsParentName +
                ". Tour points will be empty to avoid mixing points from other loaded scenes.");
        }

        tourPoints = candidates
            .Where(item => item != null && item != parent && item.name.StartsWith(tourPointNamePrefix))
            .OrderBy(item => GetNaturalTourPointOrder(item.name))
            .ThenBy(item => item.name)
            .ToArray();

        Debug.Log(
            "Voice tour route resolved. scene=" + SceneManager.GetActiveScene().name +
            ", parent=" + (parentObject != null ? parentObject.name : "<not found>") +
            ", point_count=" + (tourPoints != null ? tourPoints.Length : 0));
    }

    private void LogResolvedTourRoute(Transform[] points)
    {
        if (points == null || points.Length == 0)
            return;

        Vector3 previous = Vector3.zero;
        for (int i = 0; i < points.Length; i++)
        {
            Transform point = points[i];
            if (point == null)
                continue;

            string segmentInfo = string.Empty;
            if (i > 0)
            {
                float segmentDistance = Vector3.Distance(Flatten(previous), Flatten(point.position));
                segmentInfo = ", segmentDistance=" + segmentDistance.ToString("0.00");

                if (tourSegmentWarningDistance > 0f && segmentDistance > tourSegmentWarningDistance)
                {
                    Debug.LogWarning(
                        "Voice tour segment is long and may leave the model if the straight line crosses outside. " +
                        "from=" + points[i - 1].name +
                        ", to=" + point.name +
                        ", distance=" + segmentDistance.ToString("0.00") +
                        ", suggested=add intermediate TourPoint objects.");
                }
            }

            Debug.Log(
                "Voice tour point " + (i + 1) + "/" + points.Length +
                ": name=" + point.name +
                ", scene=" + point.gameObject.scene.name +
                ", worldPos=" + point.position +
                segmentInfo);

            previous = point.position;
        }
    }

    private GameObject FindTourPointsParentObject()
    {
        string contentSceneName = ResolveCurrentContentSceneName();
        Transform[] transforms = FindObjectsOfType<Transform>(true);

        GameObject exactCurrentScene = FindTourPointsParentByName(transforms, contentSceneName, false);
        if (exactCurrentScene != null)
            return exactCurrentScene;

        GameObject normalizedCurrentScene = FindTourPointsParentByName(transforms, contentSceneName, true);
        if (normalizedCurrentScene != null)
            return normalizedCurrentScene;

        GameObject exactAnyScene = FindTourPointsParentByName(transforms, null, false);
        if (exactAnyScene != null)
            return exactAnyScene;

        return FindTourPointsParentByName(transforms, null, true);
    }

    private GameObject FindTourPointsParentByName(Transform[] transforms, string sceneName, bool normalized)
    {
        if (transforms == null)
            return null;

        string expectedName = normalized ? Normalize(tourPointsParentName) : tourPointsParentName;
        string alternateName = normalized ? Normalize(alternateTourPointsParentName) : alternateTourPointsParentName;

        foreach (Transform item in transforms)
        {
            if (item == null)
                continue;

            if (!string.IsNullOrWhiteSpace(sceneName) &&
                !string.Equals(item.gameObject.scene.name, sceneName, System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string itemName = normalized ? Normalize(item.name) : item.name;
            if (string.Equals(itemName, expectedName, System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(itemName, alternateName, System.StringComparison.OrdinalIgnoreCase))
            {
                return item.gameObject;
            }
        }

        return null;
    }

    private void EnsureHighlightTourPlayer()
    {
        if (highlightTourPlayer != null)
            return;

        highlightTourPlayer = FindObjectOfType<CourtyardHighlightTourPlayer>(true);
        if (highlightTourPlayer != null)
            return;

        CourtyardHighlightManager manager = FindObjectOfType<CourtyardHighlightManager>(true);
        if (manager == null)
        {
            GameObject managerObject = new GameObject("CourtyardHighlightSystem_Runtime");
            manager = managerObject.AddComponent<CourtyardHighlightManager>();
        }

        highlightTourPlayer = manager.GetComponent<CourtyardHighlightTourPlayer>();
        if (highlightTourPlayer == null)
            highlightTourPlayer = manager.gameObject.AddComponent<CourtyardHighlightTourPlayer>();

        highlightTourPlayer.highlightManager = manager;
        Debug.Log("VoiceCommandExecutor created runtime CourtyardHighlightSystem.");
    }

    private void EnsureSceneStructureLabelController()
    {
        if (sceneStructureLabelController != null)
            return;

        sceneStructureLabelController = FindObjectOfType<SceneStructureLabelController>(true);
        if (sceneStructureLabelController != null)
            return;

        GameObject controllerObject = new GameObject("SceneStructureLabelController_Runtime");
        sceneStructureLabelController = controllerObject.AddComponent<SceneStructureLabelController>();
        Debug.Log("VoiceCommandExecutor created runtime SceneStructureLabelController.");
    }

    private static bool IsHighlightTourTarget(string targetName)
    {
        if (string.IsNullOrWhiteSpace(targetName))
            return false;

        return targetName.Contains("\u56db\u5408\u9662\u7ed3\u6784") ||
               targetName.Contains("\u9ad8\u4eae\u64ad\u62a5") ||
               targetName.Contains("\u9ad8\u4eae\u8bb2\u89e3") ||
               targetName.Contains("\u7ed3\u6784\u9ad8\u4eae");
    }

    private void PlayTourNarrationIfAvailable()
    {
        if (!enableTourNarration || apiClient == null || tourNarrationAudioSource == null)
            return;

        VoiceTourNarration narration = FindTourNarration();
        string localNarrationText = narration != null && narration.playOnTourStart
            ? narration.GetNarrationText()
            : string.Empty;

        if (preferLocalTourNarration && !string.IsNullOrWhiteSpace(localNarrationText))
        {
            Debug.Log("Voice tour narration source=local_inspector.");
            StopTourNarration();
            tourNarrationCoroutine = StartCoroutine(PlayTourNarrationRoutine(localNarrationText));
            return;
        }

        if (useBackendTourText)
        {
            string sceneName = ResolveCurrentContentSceneName();
            if (!string.IsNullOrWhiteSpace(sceneName))
            {
                Debug.Log("Voice tour narration source=backend scene=" + sceneName);
                StopTourNarration();
                tourNarrationCoroutine = StartCoroutine(PlayBackendTourNarrationRoutine(sceneName));
                return;
            }
        }

        if (string.IsNullOrWhiteSpace(localNarrationText))
            return;

        Debug.Log("Voice tour narration source=local_inspector_fallback.");
        StopTourNarration();
        tourNarrationCoroutine = StartCoroutine(PlayTourNarrationRoutine(localNarrationText));
    }

    private IEnumerator PlayBackendTourNarrationRoutine(string sceneName)
    {
        Debug.Log("Voice tour narration backend_tts_start scene=" + sceneName);

        TtsResponse ttsResponse = null;
        string ttsError = null;
        yield return apiClient.SynthesizeTourNarration(
            sceneName,
            tourNarrationSessionId,
            response => ttsResponse = response,
            error => ttsError = error);

        if (!string.IsNullOrEmpty(ttsError))
        {
            Debug.LogError("Voice tour backend narration TTS failed: " + ttsError);
            tourNarrationCoroutine = null;
            yield break;
        }

        yield return PlayTtsResponseAudio(ttsResponse, "backend narration");
        tourNarrationCoroutine = null;
    }

    private IEnumerator PlayTourNarrationRoutine(string narrationText)
    {
        Debug.Log("Voice tour narration tts_start text=" + narrationText);

        TtsResponse ttsResponse = null;
        string ttsError = null;
        yield return apiClient.SynthesizeTextToSpeech(
            narrationText,
            tourNarrationSessionId,
            response => ttsResponse = response,
            error => ttsError = error);

        if (!string.IsNullOrEmpty(ttsError))
        {
            Debug.LogError("Voice tour narration TTS failed: " + ttsError);
            tourNarrationCoroutine = null;
            yield break;
        }

        yield return PlayTtsResponseAudio(ttsResponse, "local narration");
        tourNarrationCoroutine = null;
    }

    private IEnumerator PlayTtsResponseAudio(TtsResponse ttsResponse, string label)
    {
        if (ttsResponse == null || string.IsNullOrWhiteSpace(ttsResponse.audio_url))
        {
            Debug.LogWarning("Voice tour " + label + " TTS returned empty audio_url.");
            yield break;
        }

        AudioClip narrationClip = null;
        string downloadError = null;
        yield return apiClient.DownloadAudioClip(
            ttsResponse.audio_url,
            clip => narrationClip = clip,
            error => downloadError = error);

        if (!string.IsNullOrEmpty(downloadError))
        {
            Debug.LogError("Voice tour " + label + " audio download failed: " + downloadError);
            yield break;
        }

        if (narrationClip != null)
        {
            tourNarrationAudioSource.Stop();
            tourNarrationAudioSource.clip = narrationClip;
            tourNarrationAudioSource.Play();
            Debug.Log("Voice tour " + label + " playing.");
        }
    }

    private void StopTourNarration()
    {
        if (tourNarrationCoroutine != null)
        {
            StopCoroutine(tourNarrationCoroutine);
            tourNarrationCoroutine = null;
        }

        if (tourNarrationAudioSource != null)
        {
            tourNarrationAudioSource.Stop();
            tourNarrationAudioSource.clip = null;
        }
    }

    private VoiceTourNarration FindTourNarration()
    {
        GameObject parentObject = FindTourPointsParentObject();
        if (parentObject != null)
        {
            VoiceTourNarration narration = parentObject.GetComponent<VoiceTourNarration>();
            if (narration != null)
                return narration;
        }

        return FindObjectOfType<VoiceTourNarration>(true);
    }

    private string ResolveCurrentContentSceneName()
    {
        if (SceneBootstrapLoader.Instance != null &&
            !string.IsNullOrWhiteSpace(SceneBootstrapLoader.Instance.CurrentContentSceneName))
        {
            return SceneBootstrapLoader.Instance.CurrentContentSceneName;
        }

        return SceneManager.GetActiveScene().name;
    }

    private int GetNaturalTourPointOrder(string value)
    {
        Match match = Regex.Match(value ?? string.Empty, @"(\d+)$");
        if (match.Success && int.TryParse(match.Groups[1].Value, out int order))
            return order;

        return int.MaxValue;
    }
}
