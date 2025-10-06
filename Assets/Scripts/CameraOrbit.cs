using UnityEngine;

public class CameraOrbit : MonoBehaviour
{
    public float distance = 20f;
    public float zoomSpeed = 2f;
    public float minDistance = 5f;
    public float maxDistance = 100f;
    public float orbitSpeed = 5f;
    public float panSpeed = 0.5f;
    public float arrowKeyOrbitSpeed = 60f; // degrees per second

    private float yaw = 0f;
    private float pitch = 20f;

    void Start()
    {
        Vector3 dir = transform.position - Vector3.zero;
        distance = dir.magnitude;
        yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        pitch = Mathf.Asin(dir.y / distance) * Mathf.Rad2Deg;
    }

    void LateUpdate()
    {
        // Orbit with mouse
        if (Input.GetMouseButton(1))
        {
            yaw += Input.GetAxis("Mouse X") * orbitSpeed;
            pitch -= Input.GetAxis("Mouse Y") * orbitSpeed;
            pitch = Mathf.Clamp(pitch, -89f, 89f);
        }

        // Orbit with arrow keys
        float arrowDelta = arrowKeyOrbitSpeed * Time.deltaTime;
        if (Input.GetKey(KeyCode.LeftArrow))
            yaw -= arrowDelta;
        if (Input.GetKey(KeyCode.RightArrow))
            yaw += arrowDelta;
        if (Input.GetKey(KeyCode.UpArrow))
            pitch += arrowDelta;
        if (Input.GetKey(KeyCode.DownArrow))
            pitch -= arrowDelta;
        pitch = Mathf.Clamp(pitch, -89f, 89f);

        // Zoom
        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(scroll) > 0.01f)
        {
            distance -= scroll * zoomSpeed * distance * 0.1f;
            distance = Mathf.Clamp(distance, minDistance, maxDistance);
        }

        // Pan
        if (Input.GetMouseButton(2) || (Input.GetKey(KeyCode.LeftAlt) && Input.GetMouseButton(0)))
        {
            float panX = -Input.GetAxis("Mouse X") * panSpeed;
            float panY = -Input.GetAxis("Mouse Y") * panSpeed;
            Vector3 right = transform.right;
            Vector3 up = transform.up;
            Vector3 pan = right * panX + up * panY;
            transform.position += pan;
        }

        // Calculate new position
        Quaternion rot = Quaternion.Euler(pitch, yaw, 0);
        Vector3 target = Vector3.zero;
        transform.position = target + rot * new Vector3(0, 0, -distance);
        transform.LookAt(target);
    }
}