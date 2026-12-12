using UnityEngine;

namespace SpawningLogic
{
    /// <summary>
    /// A scripted lesson inside an arena's timeline (Training Ground). The <see cref="ArenaDirector"/>
    /// hands it to its <see cref="ITutorialRunner"/> and waits for the lesson to finish, filling this
    /// section's slice of the progress bar as the lesson reports progress. The lesson itself (what
    /// the coach says, which ducks appear, what the player must do) lives in code, keyed by
    /// <see cref="LessonId"/>. The inherited enemy bucket is unused.
    /// If no runner is present (the FTUE director is missing) the lesson is skipped.
    /// </summary>
    [CreateAssetMenu(menuName = "PoolPatrol/Spawning/Tutorial Section", fileName = "TutorialSection")]
    public class TutorialSectionSO : SpawnSectionSO
    {
        [Tooltip("Which scripted lesson runs here (see Ftue.FtueLessons).")]
        public string LessonId;

        [Tooltip("Share of the progress bar this lesson fills, on the same scale as cooldown sections.")]
        [Min(0.01f)] public float ProgressWeight = 5f;
    }

    /// <summary>Runs the scripted lessons named by <see cref="TutorialSectionSO"/>.</summary>
    public interface ITutorialRunner
    {
        /// <summary>
        /// Plays the lesson. <paramref name="reportProgress"/> takes 0..1 within the section.
        /// The enumerator ends when the lesson is over.
        /// </summary>
        System.Collections.IEnumerator RunLesson(TutorialSectionSO section, System.Action<float> reportProgress);
    }
}
