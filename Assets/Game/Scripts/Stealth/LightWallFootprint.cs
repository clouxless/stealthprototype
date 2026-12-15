using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace StealthProto
{
    /// <summary>
    /// The wall half of a light's crisp overlay (LightFootprintMesh does the floor): where the
    /// light's pool reaches a wall on one of wallLayers (the stairs: flights' sides, rails, the wall
    /// face behind them), a flat overlay is draped over it, bright where the light makes a point Lit,
    /// faint where Dim (StealthLight.TierAt), nothing where Dark or shadowed. Casts a fan of rays from
    /// the light across its width and up and down; only runs while its carrier stands on one of those
    /// layers (a guard on the stairs) and one of those walls is in range.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class LightWallFootprint : MonoBehaviour
    {
        public StealthLight source;
        [Tooltip("Only walls on these layers get the overlay.")]
        public LayerMask wallLayers;
        public int segments = 28;
        public int pitchSteps = 16;
        [Tooltip("Rays fan out this far below and above level.")]
        public float pitchDown = 60f, pitchUp = 40f;
        public float updateInterval = 0.05f;
        [Range(0f, 1f)] public float litAlpha = 0.42f;
        [Range(0f, 1f)] public float dimAlpha = 0.14f;
        public float surfaceOffset = 0.02f;
        [Tooltip("Steeper than this (normal y below it) counts as a wall.")]
        public float maxWallNormalY = 0.6f;

        Mesh mesh;
        Light lightComponent;
        Vector3[] points, normals;
        Collider[] hitColliders;
        LightTier[] tiers;
        bool[] valid;
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> tris = new List<int>();
        float timer;
        bool empty;

        void Awake()
        {
            mesh = new Mesh { name = "PH_LightWallFootprint" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = GetComponent<MeshRenderer>();
            if (mr.sharedMaterial == null) mr.sharedMaterial = FX.LineMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (source != null) lightComponent = source.GetComponent<Light>();
        }

        void LateUpdate()
        {
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
            timer -= Time.deltaTime;
            if (timer > 0f) return;
            timer = updateInterval;
            Rebuild();
        }

        void Clear()
        {
            if (empty) return;
            mesh.Clear();
            empty = true;
        }

        void Rebuild()
        {
            if (source == null || lightComponent == null || !lightComponent.enabled || lightComponent.intensity <= 0f || !source.isActiveAndEnabled) { Clear(); return; }
            // Only while whoever carries it (ignoreRoot) is standing on the stairs themselves, not
            // looking at them from the ledge or the bridge.
            Transform carrier = source.ignoreRoot != null ? source.ignoreRoot : source.transform;
            if (!Occlusion.Raycast(carrier.position + Vector3.up * 0.3f, Vector3.down, 0.8f, carrier, null, out RaycastHit under)
                || (wallLayers.value & (1 << under.collider.gameObject.layer)) == 0) { Clear(); return; }
            float range = lightComponent.range;
            Vector3 origin = source.transform.position;
            // Cheap early out: no stair wall anywhere near this light.
            if (!Physics.CheckSphere(origin, range, wallLayers, QueryTriggerInteraction.Ignore)) { Clear(); return; }

            Vector3 forward = source.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) { Clear(); return; }
            forward.Normalize();
            float half = lightComponent.spotAngle * 0.5f + 2f;
            int cols = segments + 1, rows = pitchSteps + 1, n = cols * rows;
            if (points == null || points.Length != n)
            {
                points = new Vector3[n];
                normals = new Vector3[n];
                hitColliders = new Collider[n];
                tiers = new LightTier[n];
                valid = new bool[n];
            }
            for (int i = 0; i < cols; i++)
            {
                Quaternion yaw = Quaternion.Euler(0f, Mathf.Lerp(-half, half, i / (float)segments), 0f);
                Vector3 flat = yaw * forward;
                Vector3 side = Vector3.Cross(Vector3.up, flat);
                for (int j = 0; j < rows; j++)
                {
                    int v = i * rows + j;
                    valid[v] = false;
                    float pitch = Mathf.Lerp(-pitchDown, pitchUp, j / (float)pitchSteps);
                    Vector3 dir = Quaternion.AngleAxis(-pitch, side) * flat;
                    if (!Occlusion.Raycast(origin, dir, range, source.ignoreRoot, null, out RaycastHit hit)) continue;
                    if (Mathf.Abs(hit.normal.y) > maxWallNormalY) continue;
                    if ((wallLayers.value & (1 << hit.collider.gameObject.layer)) == 0) continue;
                    points[v] = hit.point + hit.normal * surfaceOffset;
                    normals[v] = hit.normal;
                    hitColliders[v] = hit.collider;
                    tiers[v] = source.TierAt(hit.point + hit.normal * 0.05f, null);
                    valid[v] = tiers[v] != LightTier.Dark;
                }
            }

            verts.Clear();
            colors.Clear();
            tris.Clear();
            Color tint = lightComponent.color;
            for (int i = 0; i < segments; i++)
                for (int j = 0; j < pitchSteps; j++)
                {
                    int a = i * rows + j, b = (i + 1) * rows + j, c = (i + 1) * rows + j + 1, d = i * rows + j + 1;
                    if (!(valid[a] && valid[b] && valid[c] && valid[d])) continue;
                    // One flat face only, so a cell never bridges a corner or a gap.
                    if (hitColliders[b] != hitColliders[a] || hitColliders[c] != hitColliders[a] || hitColliders[d] != hitColliders[a]) continue;
                    if (Vector3.Dot(normals[a], normals[b]) < 0.95f || Vector3.Dot(normals[a], normals[c]) < 0.95f || Vector3.Dot(normals[a], normals[d]) < 0.95f) continue;
                    // Binary per cell: the weakest corner decides, so edges stay crisp.
                    LightTier t = tiers[a];
                    if (tiers[b] < t) t = tiers[b];
                    if (tiers[c] < t) t = tiers[c];
                    if (tiers[d] < t) t = tiers[d];
                    Color col = tint;
                    col.a = t == LightTier.Lit ? litAlpha : dimAlpha;
                    int k = verts.Count;
                    verts.Add(points[a]); verts.Add(points[b]); verts.Add(points[c]); verts.Add(points[d]);
                    colors.Add(col); colors.Add(col); colors.Add(col); colors.Add(col);
                    // Both windings, so it shows whichever way the cell faces the camera.
                    tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
                    tris.Add(k); tris.Add(k + 2); tris.Add(k + 3);
                    tris.Add(k); tris.Add(k + 2); tris.Add(k + 1);
                    tris.Add(k); tris.Add(k + 3); tris.Add(k + 2);
                }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            empty = verts.Count == 0;
        }
    }
}
