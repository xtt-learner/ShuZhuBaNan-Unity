using System.Collections.Generic;
using UnityEngine;

public class CourtyardHighlightProxy : MonoBehaviour
{
    [Header("Order")]
    public int order = 0;
    public string label;
    public float startSeconds = -1f;

    [Header("Target")]
    public Transform targetRoot;
    public bool includeInactiveChildren = true;
    public Renderer[] targetRenderers;

    [Header("Highlight Volume Bounds")]
    public bool showMarkerWhenNoTargetRenderers = true;
    public Vector3 fallbackMarkerScale = new Vector3(0.45f, 0.45f, 0.45f);
    public Color fallbackMarkerColor = new Color(1f, 0.72f, 0.18f, 0.9f);

    [Header("Highlight Volume Visual")]
    public bool showVolumeFill = false;
    [Range(0f, 1f)] public float fillAlpha = 0.035f;
    public bool showSoftGlow = true;
    [Range(0f, 1f)] public float glowAlpha = 0.12f;
    public float glowScaleMultiplier = 1.08f;
    public bool showVolumeEdges = true;
    [Range(0f, 1f)] public float edgeAlpha = 0.55f;
    public float edgeWidth = 0.022f;
    public bool useCornerBrackets = true;
    [Range(0.05f, 0.5f)] public float cornerSegmentRatio = 0.22f;
    public float pulseScaleAmount = 0.08f;

    private GameObject volumeRootObject;
    private Renderer softGlowRenderer;
    private Material softGlowMaterial;
    private Renderer volumeFillRenderer;
    private Material volumeFillMaterial;
    private Material edgeMaterial;
    private LineRenderer[] edgeLines;

    private void Reset()
    {
        if (targetRoot == null)
            targetRoot = transform;
        if (string.IsNullOrWhiteSpace(label))
            label = name;

        CollectRenderers();
    }

    private void Awake()
    {
        if (targetRoot == null)
            targetRoot = transform;
        if (targetRenderers == null || targetRenderers.Length == 0)
            CollectRenderers();
    }

    [ContextMenu("Collect Renderers")]
    public void CollectRenderers()
    {
        Transform root = targetRoot != null ? targetRoot : transform;
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactiveChildren);
        List<Renderer> filtered = new List<Renderer>();
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || renderer == volumeFillRenderer)
                continue;

            if (volumeRootObject != null && renderer.transform.IsChildOf(volumeRootObject.transform))
                continue;

            if (renderer != null)
                filtered.Add(renderer);
        }

        targetRenderers = filtered.ToArray();
        Debug.Log("CourtyardHighlightProxy collected renderers. proxy=" + name + ", count=" + targetRenderers.Length);
    }

    public Renderer[] GetHighlightRenderers(bool createFallbackIfNeeded = true)
    {
        if (targetRenderers == null || targetRenderers.Length == 0)
            CollectRenderers();

        if (targetRenderers != null && targetRenderers.Length > 0)
        {
            SetFallbackMarkerVisible(false);
            return targetRenderers;
        }

        if (showMarkerWhenNoTargetRenderers && createFallbackIfNeeded)
            EnsureHighlightVolume();

        return targetRenderers;
    }

    public void SetFallbackMarkerVisible(bool visible)
    {
        SetHighlightVolumeVisible(visible);
    }

    public void SetHighlightVolumeVisible(bool visible)
    {
        if (visible)
            EnsureHighlightVolume();

        if (volumeRootObject != null)
            volumeRootObject.SetActive(visible);
    }

    public void ApplyHighlightVisual(Color fillColor, Color edgeColor, float pulse)
    {
        EnsureHighlightVolume();
        if (volumeRootObject == null)
            return;

        if (!volumeRootObject.activeSelf)
            volumeRootObject.SetActive(true);

        float normalizedPulse = Mathf.Clamp01(pulse);
        float scalePulse = 1f + normalizedPulse * Mathf.Max(0f, pulseScaleAmount);
        volumeRootObject.transform.localScale = Vector3.one * scalePulse;

        Color currentGlow = Color.Lerp(fillColor, edgeColor, 0.35f);
        currentGlow.a = showSoftGlow ? glowAlpha * (0.55f + normalizedPulse * 0.45f) : 0f;

        if (softGlowRenderer != null)
        {
            softGlowRenderer.enabled = showSoftGlow && currentGlow.a > 0.001f;
            softGlowMaterial.color = currentGlow;
            SetMaterialColor(softGlowMaterial, currentGlow);
        }

        Color currentFill = fillColor;
        currentFill.a = showVolumeFill ? fillAlpha * (0.65f + normalizedPulse * 0.35f) : 0f;

        if (volumeFillRenderer != null)
        {
            volumeFillRenderer.enabled = showVolumeFill && currentFill.a > 0.001f;
            volumeFillMaterial.color = currentFill;
            SetMaterialColor(volumeFillMaterial, currentFill);
        }

        Color currentEdge = edgeColor;
        currentEdge.a = showVolumeEdges ? edgeAlpha * (0.75f + normalizedPulse * 0.25f) : 0f;

        if (edgeLines != null)
        {
            foreach (LineRenderer line in edgeLines)
            {
                if (line == null)
                    continue;

                line.enabled = showVolumeEdges && currentEdge.a > 0.001f;
                line.startColor = currentEdge;
                line.endColor = currentEdge;
                line.startWidth = edgeWidth;
                line.endWidth = edgeWidth;
            }
        }
    }

    private void OnDrawGizmos()
    {
        DrawProxyGizmo(false);
    }

    private void OnDrawGizmosSelected()
    {
        DrawProxyGizmo(true);
    }

    private void EnsureHighlightVolume()
    {
        if (volumeRootObject != null && softGlowRenderer != null && volumeFillRenderer != null && edgeLines != null)
            return;

        volumeRootObject = new GameObject("Runtime_HighlightVolume");
        volumeRootObject.transform.SetParent(transform, false);
        volumeRootObject.transform.localPosition = Vector3.zero;
        volumeRootObject.transform.localRotation = Quaternion.identity;
        volumeRootObject.transform.localScale = Vector3.one;

        GameObject glowObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        glowObject.name = "SoftGlow";
        glowObject.transform.SetParent(volumeRootObject.transform, false);
        glowObject.transform.localPosition = Vector3.zero;
        glowObject.transform.localRotation = Quaternion.identity;
        glowObject.transform.localScale = fallbackMarkerScale * Mathf.Max(0.01f, glowScaleMultiplier);

        Collider glowCollider = glowObject.GetComponent<Collider>();
        if (glowCollider != null)
            Destroy(glowCollider);

        softGlowRenderer = glowObject.GetComponent<Renderer>();
        softGlowMaterial = CreateTransparentMaterial("Courtyard Highlight Soft Glow", fallbackMarkerColor, glowAlpha);
        if (softGlowRenderer != null)
            softGlowRenderer.sharedMaterial = softGlowMaterial;

        GameObject fillObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fillObject.name = "SoftFill";
        fillObject.transform.SetParent(volumeRootObject.transform, false);
        fillObject.transform.localPosition = Vector3.zero;
        fillObject.transform.localRotation = Quaternion.identity;
        fillObject.transform.localScale = fallbackMarkerScale;

        Collider fillCollider = fillObject.GetComponent<Collider>();
        if (fillCollider != null)
            Destroy(fillCollider);

        volumeFillRenderer = fillObject.GetComponent<Renderer>();
        volumeFillMaterial = CreateTransparentMaterial("Courtyard Highlight Fill", fallbackMarkerColor, fillAlpha);
        if (volumeFillRenderer != null)
            volumeFillRenderer.sharedMaterial = volumeFillMaterial;

        edgeMaterial = CreateTransparentMaterial("Courtyard Highlight Edge", fallbackMarkerColor, edgeAlpha);
        edgeLines = CreateEdgeLines(volumeRootObject.transform);

        volumeRootObject.SetActive(false);
        Debug.Log("CourtyardHighlightProxy created highlight volume. proxy=" + name);
    }

    private void DrawProxyGizmo(bool selected)
    {
        Color color = fallbackMarkerColor;
        color.a = selected ? 0.95f : 0.45f;
        Gizmos.color = color;

        Matrix4x4 oldMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, fallbackMarkerScale);

        if (selected)
            Gizmos.DrawCube(Vector3.zero, fallbackMarkerScale * 0.18f);

        Gizmos.matrix = oldMatrix;
    }

    private LineRenderer[] CreateEdgeLines(Transform parent)
    {
        Vector3 half = fallbackMarkerScale * 0.5f;
        Vector3[] corners =
        {
            new Vector3(-half.x, -half.y, -half.z),
            new Vector3(half.x, -half.y, -half.z),
            new Vector3(half.x, -half.y, half.z),
            new Vector3(-half.x, -half.y, half.z),
            new Vector3(-half.x, half.y, -half.z),
            new Vector3(half.x, half.y, -half.z),
            new Vector3(half.x, half.y, half.z),
            new Vector3(-half.x, half.y, half.z),
        };

        int[,] edges =
        {
            {0, 1}, {1, 2}, {2, 3}, {3, 0},
            {4, 5}, {5, 6}, {6, 7}, {7, 4},
            {0, 4}, {1, 5}, {2, 6}, {3, 7},
        };

        if (useCornerBrackets)
            return CreateCornerBracketLines(parent, corners);

        LineRenderer[] lines = new LineRenderer[12];
        for (int i = 0; i < lines.Length; i++)
        {
            GameObject edgeObject = new GameObject("Edge_" + (i + 1).ToString("00"));
            edgeObject.transform.SetParent(parent, false);

            LineRenderer line = CreateLineRenderer(edgeObject);
            line.SetPosition(0, corners[edges[i, 0]]);
            line.SetPosition(1, corners[edges[i, 1]]);
            lines[i] = line;
        }

        return lines;
    }

    private LineRenderer[] CreateCornerBracketLines(Transform parent, Vector3[] corners)
    {
        List<LineRenderer> lines = new List<LineRenderer>();
        Vector3 size = fallbackMarkerScale;
        Vector3 segment = size * Mathf.Clamp(cornerSegmentRatio, 0.05f, 0.5f);

        for (int i = 0; i < corners.Length; i++)
        {
            Vector3 corner = corners[i];
            Vector3 xEnd = corner + new Vector3(-Mathf.Sign(corner.x) * segment.x, 0f, 0f);
            Vector3 yEnd = corner + new Vector3(0f, -Mathf.Sign(corner.y) * segment.y, 0f);
            Vector3 zEnd = corner + new Vector3(0f, 0f, -Mathf.Sign(corner.z) * segment.z);

            lines.Add(CreateBracketLine(parent, "Corner_" + (i + 1).ToString("00") + "_X", corner, xEnd));
            lines.Add(CreateBracketLine(parent, "Corner_" + (i + 1).ToString("00") + "_Y", corner, yEnd));
            lines.Add(CreateBracketLine(parent, "Corner_" + (i + 1).ToString("00") + "_Z", corner, zEnd));
        }

        return lines.ToArray();
    }

    private LineRenderer CreateBracketLine(Transform parent, string lineName, Vector3 start, Vector3 end)
    {
        GameObject lineObject = new GameObject(lineName);
        lineObject.transform.SetParent(parent, false);

        LineRenderer line = CreateLineRenderer(lineObject);
        line.SetPosition(0, start);
        line.SetPosition(1, end);
        return line;
    }

    private LineRenderer CreateLineRenderer(GameObject lineObject)
    {
        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.positionCount = 2;
        line.numCapVertices = 4;
        line.numCornerVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sharedMaterial = edgeMaterial;
        line.startWidth = edgeWidth;
        line.endWidth = edgeWidth;
        return line;
    }

    private Material CreateTransparentMaterial(string materialName, Color color, float alpha)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Unlit/Color");
        if (shader == null)
            shader = Shader.Find("Standard");

        Material material = new Material(shader);
        material.name = materialName;

        Color materialColor = color;
        materialColor.a = alpha;
        material.color = materialColor;
        SetMaterialColor(material, materialColor);
        ConfigureTransparentMaterial(material);
        return material;
    }

    private static void SetMaterialColor(Material material, Color color)
    {
        if (material == null)
            return;

        material.color = color;
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_EmissionColor"))
            material.SetColor("_EmissionColor", color);
    }

    private static void ConfigureTransparentMaterial(Material material)
    {
        if (material == null)
            return;

        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_Mode", 3f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.EnableKeyword("_ALPHABLEND_ON");
        material.DisableKeyword("_ALPHATEST_ON");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }
}
