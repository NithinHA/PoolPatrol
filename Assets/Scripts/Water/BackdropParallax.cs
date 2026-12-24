using UnityEngine;

/// <summary>
/// Moves a distant backdrop partly along with the camera, so it slides slower than the pool and looks
/// far away. Give nearer layers a smaller <see cref="m_Follow"/> than distant ones.
/// </summary>
[DefaultExecutionOrder(1000)] // After Cinemachine has moved the camera, or the layer trails a frame behind.
public class BackdropParallax : MonoBehaviour
{
    [Tooltip("0 = fixed to the pool, 1 = fixed to the screen.")]
    [Range(0f, 1f)]
    [SerializeField] private float m_Follow = 0.5f;
    [Tooltip("Camera position at which the layer sits exactly where it was placed.")]
    [SerializeField] private Vector2 m_CameraAtRest = new Vector2(0f, 7f);

    private Vector3 _rest;
    private Camera _camera;

    private void Awake() => _rest = transform.position;

    private void LateUpdate()
    {
        if (_camera == null) _camera = Camera.main;
        if (_camera == null) return;

        Vector2 moved = (Vector2)_camera.transform.position - m_CameraAtRest;
        transform.position = _rest + (Vector3)(moved * m_Follow);
    }
}
