using System.Collections.Generic;
using UnityEngine;

public class CourtyardHighlightManager : MonoBehaviour
{
    public static CourtyardHighlightManager Instance { get; private set; }

    [Header("Highlight")]
    public Color highlightColor = new Color(1f, 0.72f, 0.18f, 1f);
    public Color secondaryHighlightColor = new Color(0.25f, 0.85f, 1f, 1f);
    public float emissionIntensity = 1.8f;
    public bool pulseHighlight = true;
    public float pulseSpeed = 2.4f;

    private readonly HashSet<CourtyardHighlightProxy> activeProxies = new HashSet<CourtyardHighlightProxy>();
    private readonly Dictionary<Renderer, MaterialPropertyBlock> propertyBlocks =
        new Dictionary<Renderer, MaterialPropertyBlock>();

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Multiple CourtyardHighlightManager instances found. Keeping " + Instance.name);
            return;
        }

        Instance = this;
    }

    private void Update()
    {
        if (activeProxies.Count == 0 || !pulseHighlight)
            return;

        ApplyActiveColor();
    }

    public void Highlight(CourtyardHighlightProxy proxy)
    {
        ClearHighlight();
        AddHighlight(proxy);
    }

    public void AddHighlight(CourtyardHighlightProxy proxy)
    {

        if (proxy == null)
        {
            Debug.LogWarning("CourtyardHighlightManager AddHighlight called with null proxy.");
            return;
        }

        proxy.GetHighlightRenderers();
        proxy.SetHighlightVolumeVisible(true);

        activeProxies.Add(proxy);
        ApplyActiveColor();
        Debug.Log("CourtyardHighlightManager highlighted proxy=" + proxy.name + ", label=" + proxy.label + ", active_count=" + activeProxies.Count);
    }

    public void HighlightGroup(IEnumerable<CourtyardHighlightProxy> proxies)
    {
        ClearHighlight();

        if (proxies == null)
        {
            Debug.LogWarning("CourtyardHighlightManager HighlightGroup called with null proxies.");
            return;
        }

        foreach (CourtyardHighlightProxy proxy in proxies)
            AddHighlight(proxy);
    }

    public void ClearHighlight()
    {
        foreach (CourtyardHighlightProxy proxy in activeProxies)
        {
            if (proxy == null)
                continue;

            Renderer[] renderers = proxy.GetHighlightRenderers(false);
            if (renderers != null)
            {
                foreach (Renderer renderer in renderers)
                {
                    if (renderer != null)
                        renderer.SetPropertyBlock(null);
                }
            }

            proxy.SetHighlightVolumeVisible(false);
        }

        activeProxies.Clear();
    }

    [ContextMenu("Clear Highlight")]
    private void ClearHighlightFromInspector()
    {
        ClearHighlight();
    }

    private void ApplyActiveColor()
    {
        float pulse = pulseHighlight
            ? 0.65f + Mathf.Sin(Time.unscaledTime * pulseSpeed) * 0.25f
            : 1f;

        Color color = Color.Lerp(secondaryHighlightColor, highlightColor, pulse);
        Color emission = color * Mathf.Max(0f, emissionIntensity);

        foreach (CourtyardHighlightProxy proxy in activeProxies)
        {
            if (proxy == null)
                continue;

            proxy.ApplyHighlightVisual(color, emission, Mathf.Clamp01(pulse));

            Renderer[] renderers = proxy.GetHighlightRenderers(false);
            if (renderers == null || renderers.Length == 0)
                continue;

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null)
                    continue;

                MaterialPropertyBlock block = GetBlock(renderer);
                renderer.GetPropertyBlock(block);
                block.SetColor(ColorId, color);
                block.SetColor(BaseColorId, color);
                block.SetColor(EmissionColorId, emission);
                renderer.SetPropertyBlock(block);
            }
        }
    }

    private MaterialPropertyBlock GetBlock(Renderer renderer)
    {
        if (!propertyBlocks.TryGetValue(renderer, out MaterialPropertyBlock block) || block == null)
        {
            block = new MaterialPropertyBlock();
            propertyBlocks[renderer] = block;
        }

        return block;
    }
}
