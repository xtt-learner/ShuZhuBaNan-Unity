using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

[RequireComponent(typeof(UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable))]
public class XRClickDebugVisual : MonoBehaviour
{
    public Renderer debugRenderer;
    public Color hoverColor = Color.green;
    public Color selectColor = Color.yellow;
    public float selectFlashSeconds = 0.45f;

    private UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable interactable;
    private Color originalColor = Color.white;
    private bool xriHoverActive;
    private bool manualHoverActive;
    private float selectFlashUntil;

    private void Awake()
    {
        interactable = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();
        EnsureInteractionManager();

        if (debugRenderer == null)
            debugRenderer = GetComponentInChildren<Renderer>(true);

        if (debugRenderer != null && debugRenderer.material != null)
            originalColor = debugRenderer.material.color;
    }

    private void Update()
    {
        RefreshColor();
    }

    private void OnEnable()
    {
        EnsureInteractionManager();

        if (interactable == null)
            return;

        interactable.hoverEntered.AddListener(OnHoverEntered);
        interactable.hoverExited.AddListener(OnHoverExited);
        interactable.selectEntered.AddListener(OnSelectEntered);
    }

    private void OnDisable()
    {
        if (interactable == null)
            return;

        interactable.hoverEntered.RemoveListener(OnHoverEntered);
        interactable.hoverExited.RemoveListener(OnHoverExited);
        interactable.selectEntered.RemoveListener(OnSelectEntered);
    }

    private void OnHoverEntered(HoverEnterEventArgs args)
    {
        xriHoverActive = true;
        RefreshColor();

        Debug.Log("Hover 到 " + name);
    }

    private void OnHoverExited(HoverExitEventArgs args)
    {
        xriHoverActive = false;
        RefreshColor();

        Debug.Log("离开 " + name);
    }

    private void OnSelectEntered(SelectEnterEventArgs args)
    {
        PulseSelect();

        Debug.Log("点中了 " + name);
    }

    public void SetManualHover(bool active)
    {
        manualHoverActive = active;
        RefreshColor();
    }

    public void PulseSelect()
    {
        selectFlashUntil = Time.unscaledTime + Mathf.Max(0.1f, selectFlashSeconds);
        RefreshColor();
    }

    private void EnsureInteractionManager()
    {
        if (interactable == null || interactable.interactionManager != null)
            return;

        XRInteractionManager manager = FindObjectOfType<XRInteractionManager>(true);
        if (manager == null)
            return;

        interactable.interactionManager = manager;
        Debug.Log("XRClickDebugVisual auto-bound XRInteractionManager for " + name);
    }

    private void RefreshColor()
    {
        if (debugRenderer == null || debugRenderer.material == null)
            return;

        Color targetColor = originalColor;
        if (Time.unscaledTime <= selectFlashUntil)
            targetColor = selectColor;
        else if (manualHoverActive || xriHoverActive)
            targetColor = hoverColor;

        if (debugRenderer.material.color != targetColor)
            debugRenderer.material.color = targetColor;
    }
}
