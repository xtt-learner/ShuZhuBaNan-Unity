using UnityEngine;

public class DisplayZoneExpandProxy : MonoBehaviour
{
    public ExhibitDisplayZoneController controller;
    public ExhibitDisplayZoneController.DisplayZoneFullscreenTarget target;

    public void TriggerExpand()
    {
        if (controller == null)
            controller = ExhibitDisplayZoneController.Instance;

        if (controller == null)
            return;

        controller.ToggleFullscreen(target);
        Debug.Log("DisplayZoneExpandProxy triggered. object=" + name + ", target=" + target);
    }
}
