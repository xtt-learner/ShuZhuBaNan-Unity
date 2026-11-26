using UnityEngine;

public class StartupMenuButtonHitbox : MonoBehaviour
{
    public SceneBootstrapLoader owner;
    public bool startsDefaultContent = true;

    public void Trigger()
    {
        if (owner == null)
            owner = SceneBootstrapLoader.Instance;

        if (owner == null)
            return;

        if (startsDefaultContent)
            owner.StartDefaultContentFromMenu();
        else
            owner.ExitApplicationFromMenu();
    }
}
