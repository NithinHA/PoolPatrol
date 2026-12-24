using PTL.Framework;
using PTL.Framework.Services;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Dresses the Game scene for the selected arena: spawns its <see cref="ArenaEnvironment"/> prefab, sets the
/// pool's shape and swaps in the prefab's pool materials. Arenas without one keep the scene's default pool.
/// The Arena Editor window calls <see cref="Apply"/> too, so its preview matches the game.
/// </summary>
[DefaultExecutionOrder(-500)] // Before anything asks PoolArea where the pool is.
public class ArenaEnvironmentLoader : MonoBehaviour
{
    [SerializeField] private PoolEnvironment m_Pool;
    [SerializeField] private Renderer m_FloorRenderer;
    [SerializeField] private Renderer m_SurfaceRenderer;
    [SerializeField] private Renderer m_DeckRenderer;
    [SerializeField] private CinemachineConfiner2D m_CameraConfiner;

    // Awake, so the materials are in place before RippleEffect instances the surface material in Start.
    private void Awake()
    {
        if (m_Pool != null) PoolArea.SetShape(PoolArea.DefaultSize, m_Pool.CornerRadius);

        // No services when the Game scene is played directly: keep the default pool.
        ArenaEnvironment prefab = ServiceLocator.GetProgressionService()?
            .GetArenaDefinition(GameSession.SelectedArenaIndex)?.Environment;
        if (prefab == null) return;

        ArenaEnvironment environment = Instantiate(prefab, Vector3.zero, Quaternion.identity);
        Apply(environment);
    }

    /// <summary>Fits the pool, its materials and the camera limits to an arena.</summary>
    public void Apply(ArenaEnvironment environment)
    {
        SwapMaterial(m_FloorRenderer, environment.FloorMaterial);
        SwapMaterial(m_SurfaceRenderer, environment.SurfaceMaterial);
        SwapMaterial(m_DeckRenderer, environment.DeckMaterial);

        if (m_Pool != null)
        {
            m_Pool.SetLook(environment.FloorMaterial, environment.CornerRadius, environment.PoolSize);
            PoolArea.SetShape(environment.PoolSize, m_Pool.CornerRadius);
        }
        else Debug.LogError("[ArenaEnvironmentLoader] No PoolEnvironment assigned; the pool keeps its default shape.");
        CoverPool(m_FloorRenderer, environment.PoolSize);

        if (environment.CameraBounds != null && m_CameraConfiner != null)
        {
            m_CameraConfiner.BoundingShape2D = environment.CameraBounds;
            m_CameraConfiner.InvalidateBoundingShapeCache();
        }
    }

    // The floor is a 1x1 quad; stretch it if a bigger pool would run past its edges.
    private static void CoverPool(Renderer floor, Vector2 poolSize)
    {
        if (floor == null) return;
        Vector3 scale = floor.transform.localScale;
        scale.x = Mathf.Max(scale.x, poolSize.x + 2f);
        scale.y = Mathf.Max(scale.y, poolSize.y + 2f);
        floor.transform.localScale = scale;
    }

    private static void SwapMaterial(Renderer target, Material material)
    {
        if (target != null && material != null) target.sharedMaterial = material;
    }
}
