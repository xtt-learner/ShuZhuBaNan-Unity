using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

[RequireComponent(typeof(UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable))]
[RequireComponent(typeof(ExhibitItem))]
public class ExhibitSelectable : MonoBehaviour
{
    private UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable interactable;
    private ExhibitItem exhibitItem;

    private void Awake()
    {
        interactable = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();
        exhibitItem = GetComponent<ExhibitItem>();
        EnsureInteractionManager();
    }

    private void OnEnable()
    {
        EnsureInteractionManager();

        if (interactable != null)
            interactable.selectEntered.AddListener(OnSelected);
    }

    private void OnDisable()
    {
        if (interactable != null)
            interactable.selectEntered.RemoveListener(OnSelected);
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        if (exhibitItem == null)
        {
            Debug.LogWarning("ExhibitSelectable selected but ExhibitItem is missing: " + name);
            return;
        }

        Debug.Log("ExhibitSelectable selected exhibit: " + exhibitItem.exhibitName);

        if (ExhibitViewerManager.Instance != null)
            ExhibitViewerManager.Instance.ShowExhibit(exhibitItem);
        else
            ExhibitDisplayZoneController.ShowFor(exhibitItem);
    }

    private void EnsureInteractionManager()
    {
        if (interactable == null || interactable.interactionManager != null)
            return;

        XRInteractionManager manager = FindObjectOfType<XRInteractionManager>(true);
        if (manager == null)
        {
            Debug.LogWarning("ExhibitSelectable could not find XRInteractionManager for " + name);
            return;
        }

        interactable.interactionManager = manager;
        Debug.Log("ExhibitSelectable auto-bound XRInteractionManager for " + name);
    }
}
