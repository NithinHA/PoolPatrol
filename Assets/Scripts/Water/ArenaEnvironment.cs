using UnityEngine;

/// <summary>
/// Root of an arena's environment prefab: the props around the pool, plus the arena's own water, floor
/// and deck materials. Referenced by <see cref="SpawningLogic.ArenaDefinitionSO.Environment"/> and
/// spawned by <see cref="ArenaEnvironmentLoader"/>. Anything left empty keeps the Game scene's default.
/// </summary>
public class ArenaEnvironment : MonoBehaviour
{
    [Header("Pool Look (empty = scene default)")]
    [SerializeField] private Material m_FloorMaterial;
    [SerializeField] private Material m_SurfaceMaterial;
    [SerializeField] private Material m_DeckMaterial;

    [Header("Pool Shape")]
    [Tooltip("Width and height of the water, in world units, centred on the origin. Walls, movement and " +
             "spawning follow it. A side left at zero keeps the default pool's (26.86 x 16.92). Keep it under 38 wide: " +
             "ripples aren't simulated further out.")]
    [SerializeField] private Vector2 m_PoolSize = Vector2.zero;
    [Tooltip("Rounding of the pool's corners, in world units. Walls and movement follow it. Negative keeps the scene default.")]
    [SerializeField] private float m_CornerRadius = -1f;

    [Header("Camera (empty = scene default)")]
    [Tooltip("How far the camera may see. Use a trigger box on the Ignore Raycast layer, inside this prefab.")]
    [SerializeField] private Collider2D m_CameraBounds;

    public Collider2D CameraBounds => m_CameraBounds;
    public Material FloorMaterial => m_FloorMaterial;
    public Material SurfaceMaterial => m_SurfaceMaterial;
    public Material DeckMaterial => m_DeckMaterial;
    /// <summary>The water's size; the default pool's if this arena doesn't set one.</summary>
    public Vector2 PoolSize => PoolArea.Resolve(m_PoolSize);
    public float CornerRadius => m_CornerRadius;
}
