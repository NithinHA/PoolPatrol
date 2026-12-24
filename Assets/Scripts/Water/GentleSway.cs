using UnityEngine;

/// <summary>
/// Rocks a prop around its pivot as if in a light breeze. For a leaf, put the sprite's pivot at the
/// stem. Two sines of unrelated speed keep the motion from looking like a metronome.
/// </summary>
public class GentleSway : MonoBehaviour
{
    [Tooltip("Largest rotation either way, in degrees.")]
    [SerializeField] private float m_Angle = 2f;
    [Tooltip("Seconds for one back-and-forth.")]
    [SerializeField] private float m_Period = 4f;

    private float _restAngle;
    private float _phase;

    private void Awake()
    {
        _restAngle = transform.localEulerAngles.z;
        // From the position, so neighbours are out of step but every run looks the same.
        Vector3 p = transform.position;
        _phase = p.x * 1.7f + p.y * 2.3f;
    }

    private void Update()
    {
        float t = Time.time * (2f * Mathf.PI) / Mathf.Max(0.1f, m_Period) + _phase;
        float sway = Mathf.Sin(t) * 0.75f + Mathf.Sin(t * 0.43f + 1.3f) * 0.25f;
        transform.localRotation = Quaternion.Euler(0f, 0f, _restAngle + sway * m_Angle);
    }
}
