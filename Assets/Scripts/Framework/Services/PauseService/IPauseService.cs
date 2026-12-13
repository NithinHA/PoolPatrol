using System;

namespace PTL.Framework.Services
{
    /// <summary>
    /// Single owner of "is the gameplay simulation frozen" (doc §2 — touching the Goddess pauses
    /// enemies, projectiles, the player, hazards and every other moving object).
    ///
    /// Pause requests are reference-counted by <i>source</i> object, so two systems can hold the
    /// game paused at once (e.g. the Goddess shop and a settings menu) and the game only resumes
    /// once the last one releases. Nothing outside this service should touch
    /// <c>Time.timeScale</c>.
    /// </summary>
    public interface IPauseService : IService
    {
        /// <summary>True while at least one source holds a pause.</summary>
        bool IsPaused { get; }

        /// <summary>
        /// Time scale the game runs at while nothing holds a pause (1 = normal speed). Effects use
        /// it for short slow-downs such as the hit-stop when the player is hurt, without counting
        /// as a pause: <see cref="IsPaused"/> stays false and input keeps working. A pause still
        /// wins (timescale 0) and resumes back to this value.
        /// </summary>
        float GameplayTimeScale { get; set; }

        /// <summary>Raised whenever the paused state flips. Arg: the new <see cref="IsPaused"/>.</summary>
        event Action<bool> OnPauseChanged;

        /// <summary>
        /// Freezes the simulation on behalf of <paramref name="source"/>. Re-requesting from the
        /// same source is a no-op, so callers never need to track whether they already paused.
        /// </summary>
        void Pause(object source);

        /// <summary>Releases <paramref name="source"/>'s pause. The game resumes once none remain.</summary>
        void Resume(object source);

        /// <summary>Drops every held pause. Call on scene teardown so a stale holder cannot freeze the next run.</summary>
        void ClearAll();
    }
}
