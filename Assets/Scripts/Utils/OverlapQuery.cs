using System.Collections.Generic;
using UnityEngine;

namespace Utils
{
    /// <summary>
    /// Non-allocating 2D overlap queries. Callers own a reusable results list, so nothing is
    /// allocated per call once the list has grown. Triggers follow the project's
    /// <see cref="Physics2D.queriesHitTriggers"/> setting, matching <c>OverlapCircleAll</c>.
    /// </summary>
    public static class OverlapQuery
    {
        public static int Circle(Vector2 center, float radius, LayerMask mask, List<Collider2D> results)
        {
            var filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = mask,
                useTriggers = Physics2D.queriesHitTriggers,
            };
            return Physics2D.OverlapCircle(center, radius, filter, results);
        }
    }
}
