using UnityEngine;
using UnityEngine.SceneManagement;

namespace StealthProto
{
    /// <summary>
    /// Respawn checkpoint. Walk into its box and it's saved; when the scene restarts (you went down)
    /// you start here instead of at the level's start, facing yaw. Scripted beats you've already
    /// passed (skipCues) jump straight to their end, so e.g. guard W is already off on his beat.
    /// The saved checkpoint lasts for the play session (cleared when play mode starts).
    /// </summary>
    public class Checkpoint : MonoBehaviour
    {
        public Vector3 size = new Vector3(2f, 3f, 2f);
        [Tooltip("Which way you face when you respawn here.")]
        public float yaw;
        [Tooltip("Scripted beats already behind you when you're here: skipped on respawn.")]
        public PatrolOnCue[] skipCues;
        [Tooltip("On respawn here, these guards start at the first point of the matching route in placeRoutes, on that route (e.g. the ledge shift change already done).")]
        public GuardBrain[] placeGuards;
        public PatrolRoute[] placeRoutes;
        [Tooltip("Optional, per placed guard: his head sweep half-angle there (degrees; below 0 leaves it).")]
        public float[] placeSweepAngles;
        [Tooltip("On respawn here, these are switched off (e.g. a shift change that's already behind you).")]
        public Behaviour[] disableOnRespawn;

        static string savedScene, savedName;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { savedScene = null; savedName = null; }

        /// <summary>Forget the saved checkpoint: the next restart starts at the level's beginning.</summary>
        public static void Clear() { savedScene = null; savedName = null; }

        Transform player;
        bool reached;

        void Awake()
        {
            var motor = FindFirstObjectByType<PlayerMotor>();
            if (motor == null) return;
            player = motor.transform;
            if (savedScene != SceneManager.GetActiveScene().name || savedName != name) return;

            // Respawn: move the player here before anything (the camera) reads their position.
            reached = true;
            var cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.SetPositionAndRotation(transform.position, Quaternion.Euler(0f, yaw, 0f));
            if (cc != null) cc.enabled = true;
            // Skip the beats now, before any guard's Start or first look: a guard still at his old
            // post (W, right by the stair top) would spot you in the first frame.
            if (skipCues != null)
                foreach (var cue in skipCues)
                    if (cue != null) cue.SkipToEnd();
            if (disableOnRespawn != null)
                foreach (var b in disableOnRespawn)
                    if (b != null) b.enabled = false;
            if (placeGuards != null && placeRoutes != null)
                for (int i = 0; i < placeGuards.Length && i < placeRoutes.Length; i++)
                {
                    var guard = placeGuards[i];
                    var route = placeRoutes[i];
                    if (guard == null || route == null || route.Count == 0) continue;
                    // Before the guard's Start: his agent binds where he's put and he takes up the route.
                    Transform at = route.GetPoint(0);
                    guard.transform.SetPositionAndRotation(at.position, at.rotation);
                    guard.route = route;
                    if (placeSweepAngles != null && i < placeSweepAngles.Length && placeSweepAngles[i] >= 0f)
                    {
                        guard.sweepAngle = placeSweepAngles[i];
                        guard.sweepSpeed = Mathf.PI / 8f;
                    }
                }
        }

        void Update()
        {
            if (reached || player == null) return;
            Vector3 local = transform.InverseTransformPoint(player.position);
            if (Mathf.Abs(local.x) > size.x * 0.5f || local.y < -0.5f || local.y > size.y || Mathf.Abs(local.z) > size.z * 0.5f) return;
            reached = true;
            savedScene = SceneManager.GetActiveScene().name;
            savedName = name;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.4f, 1f, 0.5f, 0.6f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.up * size.y * 0.5f, size);
        }
    }
}
