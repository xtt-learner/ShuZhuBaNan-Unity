using UnityEngine;

public class LegacyMovingCameraTest : MonoBehaviour
{
    private void Update()
    {
        Move();
    }

    private void Move()
    {
        transform.position += Vector3.forward * 10 * Time.deltaTime;
    }
}
