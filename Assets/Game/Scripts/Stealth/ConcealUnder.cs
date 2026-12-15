using UnityEngine;

namespace StealthProto
{
    /// <summary>
    /// Marks something you can hide under (a flatbed trailer): while you're underneath it, guards
    /// can't spot you, by eye or by searchlight. A guard who has already spotted you (alert) keeps
    /// seeing you there. Checked by GuardVision.
    /// </summary>
    public class ConcealUnder : MonoBehaviour
    {
        /// <summary>Is the target standing, crouching or crawling under something marked ConcealUnder?</summary>
        public static bool Covers(Transform target)
        {
            if (target == null) return false;
            return Occlusion.Raycast(target.position + Vector3.up * 0.2f, Vector3.up, 1.6f, target, null, out RaycastHit hit)
                   && hit.collider.GetComponentInParent<ConcealUnder>() != null;
        }
    }
}
