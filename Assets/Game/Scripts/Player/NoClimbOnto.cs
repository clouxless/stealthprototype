using UnityEngine;

namespace StealthProto
{
    /// <summary>
    /// Marks a collider (or everything under this object) as something you can't get up onto at all:
    /// no clambering, jump-clambering or catching its edge. You go round it or under it. Used on the
    /// road's trucks (cabs, trailers and their loads), so they can't be climbed as a shortcut.
    /// Checked by NoClamber.Onto.
    /// </summary>
    public class NoClimbOnto : MonoBehaviour { }
}
