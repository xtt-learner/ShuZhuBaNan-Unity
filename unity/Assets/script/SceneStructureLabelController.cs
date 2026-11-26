using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class SceneStructureLabelController : MonoBehaviour
{
    public enum LabelFollowMode
    {
        LockedToModel,
        BillboardToCamera,
    }

    [Header("Lookup")]
    public string contentSceneName = "uavmodel";
    public string rootObjectName = "gsmodel";
    public string labelObjectName = "ObjectNameLabel";
    public bool restrictToContentScene = true;

    [Header("Visibility")]
    public bool restoreOriginalStateOnHide = false;
    public bool restoreOriginalLocalTransformOnShow = true;

    [Header("Follow Mode")]
    public LabelFollowMode followMode = LabelFollowMode.LockedToModel;
    public bool assignWorldCamera = false;
    public bool disableRaycastTargets = true;

    private readonly List<LabelState> labels = new List<LabelState>();
    private Transform cachedRoot;
    private string cachedSceneName;
    private bool cacheReady;

    private class LabelState
    {
        public Transform transform;
        public GameObject gameObject;
        public bool originalActive;
        public Vector3 originalLocalPosition;
        public Quaternion originalLocalRotation;
        public Vector3 originalLocalScale;
    }

    public int ShowLabels()
    {
        RefreshCacheIfNeeded();
        ConfigureLabelCanvases();

        int shownCount = 0;
        foreach (LabelState label in labels)
        {
            if (label == null || label.gameObject == null)
                continue;

            if (restoreOriginalLocalTransformOnShow && label.transform != null)
                RestoreLocalTransform(label);

            label.gameObject.SetActive(true);
            shownCount++;
        }

        Debug.Log(
            "Scene structure labels shown. root=" + rootObjectName +
            ", label_name=" + labelObjectName +
            ", count=" + shownCount);
        return shownCount;
    }

    public int HideLabels()
    {
        RefreshCacheIfNeeded();

        int hiddenCount = 0;
        foreach (LabelState label in labels)
        {
            if (label == null || label.gameObject == null)
                continue;

            bool targetState = restoreOriginalStateOnHide ? label.originalActive : false;
            label.gameObject.SetActive(targetState);
            hiddenCount++;
        }

        Debug.Log(
            "Scene structure labels hidden. root=" + rootObjectName +
            ", label_name=" + labelObjectName +
            ", count=" + hiddenCount);
        return hiddenCount;
    }

    public int ToggleLabels()
    {
        return AreAnyLabelsVisible() ? HideLabels() : ShowLabels();
    }

    public void RefreshCache()
    {
        labels.Clear();
        cacheReady = true;

        GameObject root = FindRootObject();
        if (root == null)
        {
            cachedRoot = null;
            cachedSceneName = string.Empty;
            Debug.LogWarning(
                "SceneStructureLabelController could not find root object. " +
                "scene=" + ResolveTargetSceneName() +
                ", root=" + rootObjectName);
            return;
        }

        cachedRoot = root.transform;
        cachedSceneName = root.scene.name;

        Transform[] candidates = root.GetComponentsInChildren<Transform>(true);
        foreach (Transform candidate in candidates)
        {
            if (candidate == null || candidate == root.transform)
                continue;

            if (!string.Equals(candidate.name, labelObjectName, System.StringComparison.OrdinalIgnoreCase))
                continue;

            labels.Add(new LabelState
            {
                transform = candidate,
                gameObject = candidate.gameObject,
                originalActive = candidate.gameObject.activeSelf,
                originalLocalPosition = candidate.localPosition,
                originalLocalRotation = candidate.localRotation,
                originalLocalScale = candidate.localScale,
            });
        }

        Debug.Log(
            "Scene structure labels cached. scene=" + cachedSceneName +
            ", root=" + rootObjectName +
            ", label_name=" + labelObjectName +
            ", count=" + labels.Count);
    }

    private bool AreAnyLabelsVisible()
    {
        RefreshCacheIfNeeded();

        foreach (LabelState label in labels)
        {
            if (label != null && label.gameObject != null && label.gameObject.activeSelf)
                return true;
        }

        return false;
    }

    private void LateUpdate()
    {
        if (followMode != LabelFollowMode.BillboardToCamera || labels.Count == 0)
            return;

        Camera mainCamera = Camera.main;
        if (mainCamera == null)
            return;

        Vector3 cameraPosition = mainCamera.transform.position;
        foreach (LabelState label in labels)
        {
            if (label == null || label.transform == null || label.gameObject == null || !label.gameObject.activeInHierarchy)
                continue;

            Vector3 direction = label.transform.position - cameraPosition;
            if (direction.sqrMagnitude < 0.0001f)
                continue;

            label.transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        }
    }

    private void RestoreLocalTransform(LabelState label)
    {
        label.transform.localPosition = label.originalLocalPosition;
        label.transform.localRotation = label.originalLocalRotation;
        label.transform.localScale = label.originalLocalScale;
    }

    private void RefreshCacheIfNeeded()
    {
        if (!cacheReady || cachedRoot == null || !cachedRoot.gameObject.scene.isLoaded)
        {
            RefreshCache();
            return;
        }

        string targetSceneName = ResolveTargetSceneName();
        if (!string.IsNullOrWhiteSpace(targetSceneName) &&
            !string.Equals(cachedSceneName, targetSceneName, System.StringComparison.OrdinalIgnoreCase))
        {
            RefreshCache();
        }
    }

    private void ConfigureLabelCanvases()
    {
        Camera mainCamera = Camera.main;
        foreach (LabelState label in labels)
        {
            if (label == null || label.gameObject == null)
                continue;

            Canvas[] canvases = label.gameObject.GetComponentsInChildren<Canvas>(true);
            foreach (Canvas canvas in canvases)
            {
                if (canvas == null || canvas.renderMode != RenderMode.WorldSpace)
                    continue;

                canvas.worldCamera = assignWorldCamera && mainCamera != null ? mainCamera : null;
            }

            if (!disableRaycastTargets)
                continue;

            Graphic[] graphics = label.gameObject.GetComponentsInChildren<Graphic>(true);
            foreach (Graphic graphic in graphics)
            {
                if (graphic != null)
                    graphic.raycastTarget = false;
            }
        }
    }

    private GameObject FindRootObject()
    {
        string targetSceneName = ResolveTargetSceneName();
        Transform[] transforms = FindObjectsOfType<Transform>(true);
        GameObject fallback = null;

        foreach (Transform item in transforms)
        {
            if (item == null || !string.Equals(item.name, rootObjectName, System.StringComparison.OrdinalIgnoreCase))
                continue;

            if (fallback == null)
                fallback = item.gameObject;

            if (!restrictToContentScene || string.IsNullOrWhiteSpace(targetSceneName))
                return item.gameObject;

            if (string.Equals(item.gameObject.scene.name, targetSceneName, System.StringComparison.OrdinalIgnoreCase))
                return item.gameObject;
        }

        return restrictToContentScene ? null : fallback;
    }

    private string ResolveTargetSceneName()
    {
        if (SceneBootstrapLoader.Instance != null &&
            !string.IsNullOrWhiteSpace(SceneBootstrapLoader.Instance.CurrentContentSceneName))
        {
            return SceneBootstrapLoader.Instance.CurrentContentSceneName;
        }

        return contentSceneName;
    }
}
