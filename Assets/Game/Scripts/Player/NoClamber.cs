using UnityEngine;

namespace StealthProto
{
    /// <summary>
    /// Marks a collider (or everything under this object) as somewhere you can't clamber up from:
    /// while you're standing on it you can't clamber, jump-clamber, or jump to catch an edge, so
    /// the way off it upward is on foot. Clambering onto it from elsewhere is fine. Used on the
    /// stairs: you can clamber from the ledge onto a flight, but not from a flight up onto the
    /// ledge or the bridge.
    /// </summary>
    public class NoClamber : MonoBehaviour
    {
        public static bool On(Collider c) => c != null && c.GetComponentInParent<NoClamber>() != null;

        /// <summary>Is whatever is under these feet marked NoClamber?</summary>
        public static bool Under(Vector3 feet, Transform ignore)
            => Occlusion.Raycast(feet + Vector3.up * 0.3f, Vector3.down, 0.6f, ignore, null, out RaycastHit hit) && On(hit.collider);

        /// <summary>Is this collider marked NoClimbOnto (you can't get up onto it at all)?</summary>
        public static bool Onto(Collider c) => c != null && c.GetComponentInParent<NoClimbOnto>() != null;
    }
}
