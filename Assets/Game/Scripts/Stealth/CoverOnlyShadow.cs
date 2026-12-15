using UnityEngine;

namespace StealthProto
{
    /// <summary>
    /// Marks something (crates) whose shadow from a guard-held searchlight (a StealthLight with
    /// occlusionFrom set) only hides you while you're clinging to cover (Shift, PlayerCover.InCover).
    /// Standing or crouching in its shadow without clinging, the searchlight still catches you. The
    /// drawn pool shows the shadow either way. Other lights treat it as ordinary solid geometry.
    /// </summary>
    public class CoverOnlyShadow : MonoBehaviour
    {
        static readonly RaycastHit[] Hits = new RaycastHit[32];

        /// <summary>
        /// Is the segment from -> to blocked, counting CoverOnlyShadow blockers only when
        /// target is in cover? Ignores anything under ignoreA / ignoreB, and triggers.
        /// </summary>
        public static bool Blocked(Vector3 from, Vector3 to, Transform target, Transform ignore)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.001f) return false;
            bool clinging = target != null && target.GetComponent<PlayerCover>() is PlayerCover c && c.InCover;
            int count = Physics.RaycastNonAlloc(from, delta / distance, Hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform t = Hits[i].collider.transform;
                if (target != null && t.IsChildOf(target)) continue;
                if (ignore != null && t.IsChildOf(ignore)) continue;
                if (target != null && !clinging && Hits[i].collider.GetComponentInParent<CoverOnlyShadow>() != null) continue;
                return true;
            }
            return false;
        }
    }
}
