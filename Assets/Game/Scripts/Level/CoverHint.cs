using UnityEngine;

namespace StealthProto
{
    /// <summary>
    /// Tutorial hint for the Shift cling. While the player is inside this box, standing next to
    /// something they could cling to and not already clinging, the HUD shows <see cref="text"/>
    /// over their head (through <see cref="PlayerCover.Prompt"/>). With threats set, it only shows
    /// while one of them (say a searchlight's pool or a guard) is within warnDistance of the player,
    /// so it reads as "this is the moment". Retires after the player has clung timesToLearn times
    /// inside the box.
    /// </summary>
    public class CoverHint : MonoBehaviour
    {
        public Vector3 size = new Vector3(6f, 4f, 6f);
        [TextArea] public string text = "Hold Shift: press into cover";
        [Tooltip("Show only while one of these is within warnDistance (flat) of the player. Empty: always.")]
        public Transform[] threats;
        public float warnDistance = 6f;
        public int timesToLearn = 2;

        int uses;
        PlayerCover player;

        public bool Retired => uses >= timesToLearn;

        public bool Contains(Vector3 p)
        {
            Vector3 local = transform.InverseTransformPoint(p);
            return Mathf.Abs(local.x) <= size.x * 0.5f && Mathf.Abs(local.y) <= size.y * 0.5f && Mathf.Abs(local.z) <= size.z * 0.5f;
        }

        /// <summary>True when the hint should be on for a player standing at p.</summary>
        public bool Wants(Vector3 p)
        {
            if (Retired || !Contains(p)) return false;
            if (threats == null || threats.Length == 0) return true;
            foreach (var t in threats)
            {
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                Vector3 d = t.position - p;
                d.y = 0f;
                if (d.sqrMagnitude <= warnDistance * warnDistance) return true;
            }
            return false;
        }

        public void NoteUsed() => uses++;

        void Update()
        {
            if (player == null) player = FindFirstObjectByType<PlayerCover>();
            if (player == null) return;
            bool inside = Wants(player.transform.position);
            if (inside) player.ActiveHint = this;
            else if (player.ActiveHint == this) player.ActiveHint = null;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.6f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, size);
        }
    }
}
