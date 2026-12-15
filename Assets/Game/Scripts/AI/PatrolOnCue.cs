using UnityEngine;
using UnityEngine.AI;

namespace StealthProto
{
    /// <summary>
    /// A scripted walk on a cue: the guard keeps his first route (a post) until the cue, then walks
    /// `walk` point by point. When he reaches its last point he takes up `thenRoute` for good. If
    /// he's busy (suspicious, searching) he picks it up when he's back on patrol. One-shot; stops if
    /// he's down.
    ///
    /// Two kinds of cue:
    /// - cueZone only: the walk starts when the player steps into the box.
    /// - Rendezvous (meetIndex >= 0): timed so that a player walking straight at full speed meets
    ///   him at walk point meetIndex. While the player is in cueZone, the walk starts as soon as
    ///   the player's time to the meet point (straight-line, at their walk speed) is down to his
    ///   (his path along the NavMesh, at paceSpeed). Then, until he gets there, his walking speed
    ///   is re-set every frame to keep the appointment, between minSpeed and maxSpeed: if you stop
    ///   or dawdle he drops to minSpeed and you meet him further on. After the meet point he walks
    ///   at his normal speed.
    /// </summary>
    public class PatrolOnCue : MonoBehaviour
    {
        public GuardBrain guard;
        public PatrolRoute walk;
        public PatrolRoute thenRoute;
        public Transform player;
        [Tooltip("World-space box: the player has to be in it for the cue.")]
        public Bounds cueZone;
        public float cueDelay;

        [Header("Rendezvous")]
        [Tooltip("Walk point where a player walking straight meets him. -1 = no rendezvous (plain cue).")]
        public int meetIndex = -1;
        [Tooltip("His speed for the cue estimate.")]
        public float paceSpeed = 2.6f;
        public float minSpeed = 1.4f;
        public float maxSpeed = 3.2f;
        [Tooltip("The player's walking speed; 0 = read it from PlayerMotor.")]
        public float playerSpeed;

        [Header("Camera")]
        [Tooltip("Optional: switched off for good, so the view goes back to top-down, as soon as he's further south than the player (world z lower), or the player gets north of zoneEndZ, whichever comes first.")]
        public CameraZone zoneUntilPassed;
        [Tooltip("World z: the player reaching this (going north) also ends zoneUntilPassed.")]
        public float zoneEndZ = float.PositiveInfinity;

        enum Phase { Waiting, Delay, Walking, Done }
        Phase phase;
        float timer;
        float normalWalkSpeed;
        float[] legLengths;   // NavMesh length from walk point i-1 to i (index 0 unused)
        NavMeshPath path;

        void Start()
        {
            if (guard != null) normalWalkSpeed = guard.walkSpeed;
            if (playerSpeed <= 0f && player != null)
            {
                var motor = player.GetComponent<PlayerMotor>();
                playerSpeed = motor != null ? motor.moveSpeed : 4.5f;
            }
            path = new NavMeshPath();
            if (walk != null && meetIndex >= 0)
            {
                legLengths = new float[walk.Count];
                for (int i = 1; i < walk.Count; i++)
                    legLengths[i] = PathLength(walk.GetPoint(i - 1).position, walk.GetPoint(i).position);
            }
        }

        float PathLength(Vector3 from, Vector3 to)
        {
            if (NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
            {
                float d = 0f;
                for (int i = 1; i < path.corners.Length; i++) d += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                return d;
            }
            return Vector3.Distance(from, to);
        }

        Vector3 MeetPoint => walk.GetPoint(meetIndex).position;

        /// <summary>The player's seconds to the meet point, walking straight at full speed.</summary>
        float PlayerEta()
        {
            Vector3 d = MeetPoint - player.position;
            d.y = 0f;
            return d.magnitude / Mathf.Max(0.1f, playerSpeed);
        }

        /// <summary>The guard's path length to the meet point: to his next walk point, then the legs after it.</summary>
        float GuardRemaining(int nextIndex)
        {
            float d = PathLength(guard.transform.position, walk.GetPoint(nextIndex).position);
            for (int i = nextIndex + 1; i <= meetIndex; i++) d += legLengths[i];
            return d;
        }

        void Update()
        {
            if (guard == null || walk == null || walk.Count == 0) { enabled = false; return; }
            if (guard.State == GuardState.Down) { DropZone(); Finish(); return; }
            if (zoneUntilPassed != null && player != null && (HasPassedPlayer() || player.position.z >= zoneEndZ)) DropZone();
            if (phase == Phase.Done) return;
            bool rendezvous = meetIndex >= 0 && meetIndex < walk.Count && legLengths != null;
            switch (phase)
            {
                case Phase.Waiting:
                    if (player == null || !cueZone.Contains(player.position)) return;
                    if (rendezvous && guard.State == GuardState.Patrol && PlayerEta() > GuardRemaining(0) / paceSpeed) return;
                    timer = cueDelay;
                    phase = Phase.Delay;
                    break;

                case Phase.Delay:
                    timer -= Time.deltaTime;
                    if (timer > 0f) return;
                    guard.AssignRoute(walk);
                    phase = Phase.Walking;
                    break;

                case Phase.Walking:
                    int last = walk.Count - 1;
                    bool onWalk = guard.route == walk;
                    if (rendezvous && onWalk)
                    {
                        int next = guard.RouteIndex;
                        if (next <= meetIndex && guard.State == GuardState.Patrol)
                        {
                            float eta = Mathf.Max(0.1f, PlayerEta());
                            guard.walkSpeed = Mathf.Clamp(GuardRemaining(next) / eta, minSpeed, maxSpeed);
                        }
                        else guard.walkSpeed = normalWalkSpeed;
                    }
                    if (!onWalk || guard.RouteIndex != last || !guard.StandingAt(walk.GetPoint(last).position, 1.2f)) return;
                    if (thenRoute != null) guard.AssignRoute(thenRoute);
                    Finish();
                    break;
            }
        }

        /// <summary>
        /// Skip the scripted walk: put the guard straight on thenRoute (at its first point, or at the
        /// walk's end if there's none) and drop the camera zone. Used when the player respawns at a
        /// checkpoint past this beat.
        /// </summary>
        public void SkipToEnd()
        {
            if (guard == null) return;
            PatrolRoute to = thenRoute != null ? thenRoute : walk;
            if (to != null && to.Count > 0)
            {
                Vector3 at = thenRoute != null ? to.GetPoint(0).position : to.GetPoint(to.Count - 1).position;
                var agent = guard.GetComponent<NavMeshAgent>();
                if (agent != null && agent.enabled)
                {
                    if (NavMesh.SamplePosition(at, out NavMeshHit hit, 2f, NavMesh.AllAreas)) agent.Warp(hit.position);
                    guard.AssignRoute(to);
                }
                else
                {
                    // Before the guard's Start (a respawn, from Checkpoint.Awake): just put him there
                    // with the new route. Start binds his agent where he stands and sets off along it,
                    // so he never stands at his old post for even a frame.
                    guard.transform.position = at;
                    guard.route = to;
                }
            }
            DropZone();
            Finish();
            enabled = false;
        }

        void Finish()
        {
            if (guard != null && normalWalkSpeed > 0f) guard.walkSpeed = normalWalkSpeed;
            phase = Phase.Done;
            if (zoneUntilPassed == null) enabled = false; // else keep watching for the pass
        }

        /// <summary>He's lower on the map (further south) than the player.</summary>
        bool HasPassedPlayer() => guard.transform.position.z < player.position.z;

        void DropZone()
        {
            if (zoneUntilPassed != null) zoneUntilPassed.gameObject.SetActive(false);
            zoneUntilPassed = null;
            if (phase == Phase.Done) enabled = false;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.3f, 0.5f);
            Gizmos.DrawWireCube(cueZone.center, cueZone.size);
            if (walk != null && meetIndex >= 0 && meetIndex < walk.Count) Gizmos.DrawWireSphere(walk.GetPoint(meetIndex).position, 0.6f);
        }
    }
}
