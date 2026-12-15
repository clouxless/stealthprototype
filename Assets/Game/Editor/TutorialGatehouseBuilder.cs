using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using G = StealthProto.EditorTools.GrayboxBuilder;

namespace StealthProto.EditorTools
{
    /// <summary>
    /// Builds the tutorial's first stretch from map A (design/tutorial-gatehouse/versions/map-A-labeled):
    /// the guide wall, the two zig-zag stairs up the lowest lock head, the H6 bridge and the
    /// gatehouse on the pier deck. Geometry, lamps, the road layout from the planner, and the guards.
    ///
    /// Coordinates are the map's, in metres: x = east, z = north (upriver). y is height.
    /// Heights follow the real lowest head, measured from the guide wall top: ledge +6.4, bridge and
    /// deck +16, about 15 m of real climb from wall top to bridge. See
    /// design/tutorial-gatehouse/real-heights.md in the project files for how that was estimated.
    /// Flight counts follow photo 29: 4 short flights on the lower stair, 7 on the upper one.
    /// Everything it makes is a placeholder (Assets/_Placeholder, PH_*).
    /// </summary>
    public static class TutorialGatehouseBuilder
    {
        const string ScenePath = G.Root + "/Scenes/PH_TutorialGatehouse.unity";

        // Elevations (top surfaces).
        const float WallTop = 0f;
        const float LedgeTop = WallTop + 6.4f;
        const float DeckTop = LedgeTop + 9.6f;      // 16
        const int LowerFlights = 4;
        const int UpperFlights = 7;
        const float LowerRise = (LedgeTop - WallTop) / LowerFlights;   // 1.6 m
        const float UpperRise = (DeckTop - LedgeTop) / UpperFlights;   // 1.37 m
        const float Base = -8f;           // where the concrete meets the water (well under the surface)
        const float HideStepTop = WallTop - 1.4f, HideStepWidth = 1.6f;
        const float HideStepZ = -19f;     // the last buttress: z -19..-16
        const float WaterY = -5f;         // visual only
        const float HazardY = -12f;       // falling in the water kills you

        // Stairs (photo 29): short flights zig-zagging up a wall face in two 1.3 m lanes, 2.6 m deep.
        // Flights alternate lanes (outer, inner, outer...), so each one runs directly over the flight
        // two below it, with a turn landing across both lanes at each end. The lowest flight in each
        // lane is solid down to the floor; everything above is a 0.3 m slab, leaving 2.4-2.9 m of
        // headroom. Rails on the outer edge and between the lanes, so you never step off a flight.
        const float Lane = 1.3f;          // flight width
        const float LandingDepth = 1.5f;  // landing at each end: room to turn round
        const float SlabThick = 0.3f;
        const float LowerRun = 4f, UpperRun = 3.4f;                        // about 22 degrees
        const float LowerLength = LandingDepth * 2f + LowerRun;           // 7 m along the wall
        const float UpperLength = LandingDepth * 2f + UpperRun;           // 6.4 m

        // The ledge (top of the lower block) is 22 x 11 m, from the block front up to the pier face
        // under the bridge. Lower stairs on the
        // block's front face, from where the guide wall lands; upper stairs against the pier face at
        // the ledge's east end, topping out by the bridge lamp.
        const float PierFace = 7f;
        const float LedgeDepth = 11f;
        const float BlockFront = PierFace - LedgeDepth;          // -4
        const float LowerX0 = 3f;
        const float UpperX0 = 20f - UpperLength;                 // 13.6 (1.9 m clear east of it, to the ledge's east rail)
        const float LowerZ0 = BlockFront - 2f * Lane;            // -6.6..-4
        const float UpperZ0 = PierFace - 2f * Lane;              // 4.4..7

        // The road: four 3.9 m lanes (z 7..22.6). The pier deck north of it is laid out from its
        // original 20 m north edge, shifted by DeckShift.
        const float RoadLane = 3.9f;
        const float RoadZ0 = PierFace, RoadZ1 = RoadZ0 + 4f * RoadLane;
        const float DeckShift = RoadZ1 - 20f;                    // 2.6

        const float RailHeight = 1.1f;
        const float RailThick = 0.1f;
        const float ParapetThick = 0.3f;

        static Transform root;

        [MenuItem("Stealth Prototype/Build Tutorial Gatehouse Scene", priority = 2)]
        public static void Build()
        {
            if (Shader.Find("Universal Render Pipeline/Lit") == null)
            {
                EditorUtility.DisplayDialog("URP not found",
                    "This builder expects a URP project (Unity Hub 'Universal 3D' template). See README.md.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            UrpSetup.EnsureActive();

            G.EnsureFolder(G.Root + "/Materials");
            G.EnsureFolder(G.Root + "/Textures");
            G.EnsureFolder(G.Root + "/Scenes");
            G.MeshCache.Clear();
            G.CreateMaterials();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            G.SetupLighting();

            var level = new GameObject("PH_Level");
            root = level.transform;
            BuildGuideWall(G.Group(root, "PH_GuideWall"));
            BuildLowerBlock(G.Group(root, "PH_LowerBlock"));
            BuildLowerStairs(G.Group(root, "PH_LowerStairs"));
            BuildUpperStairs(G.Group(root, "PH_UpperStairs"));
            BuildBridge(G.Group(root, "PH_Bridge"));
            BuildPierDeck(G.Group(root, "PH_PierDeck"));
            BuildRoadLayout(G.Group(root, "PH_RoadLayout"));
            var surface = level.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~(1 << G.NavIgnoreLayer); // guards duck under the road boom gates
            // Finer voxels so the 1.4-1.5 m stair lanes and the 1.5 m parapet gap stay walkable for guards.
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.08f;
            level.AddComponent<RuntimeNavMeshBaker>();

            BuildLamps(G.Group(root, "PH_Lamps"));
            BuildWater();        // outside PH_Level: visual only
            BuildFallHazard();   // outside PH_Level so the NavMesh never sees it
            BuildGoal();
            BuildCameraZones();

            // Start on the first buttress (z -118..-115), below the walkway: clamber up to begin.
            var player = G.BuildPlayer(new Vector3(3f + HideStepWidth * 0.5f, HideStepTop, -116.5f));
            player.transform.rotation = Quaternion.identity; // facing north, up the wall
            player.GetComponent<Health>().maxHealth = 1;     // tutorial rule: one shot kills
            player.GetComponent<PlayerMotor>().dashNoiseRadius = 0f; // tutorial rule: silent dash (for now)
            player.GetComponent<PlayerCombat>().allowGun = false;               // tutorial rule: no gun
            player.GetComponent<PlayerContextActions>().allowTakedown = false;  // tutorial rule: no takedowns
            G.BuildCamera(player);
            LookSetup.Apply(Camera.main);
            BuildGuards(player.transform);

            StarkLights();

            new GameObject("PH_DebugHUD").AddComponent<DebugHUD>();
            new GameObject("PH_LastKnownMarker").AddComponent<LastKnownMarker>();
            var layers = new GameObject("HeightLayers").AddComponent<HeightLayers>();
            layers.boundaries = new[] { 3f, 11f };
            layers.names = new[] { "Guide wall", "Ledge", "Bridge" };

            EditorSceneManager.SaveScene(scene, ScenePath);
            G.AddToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PH] Tutorial gatehouse built at {ScenePath}. Press Play.");
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>A solid box from corner to corner (map x, height y, map z).</summary>
        static GameObject Box(Transform parent, string name, float x0, float x1, float y0, float y1, float z0, float z1)
            => G.Block(parent, name,
                new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f),
                new Vector3(x1 - x0, y1 - y0, z1 - z0));

        /// <summary>A landing whose top is at y, solid down to floorY.</summary>
        static void Landing(Transform parent, string name, float x0, float x1, float z0, float z1, float y, float floorY)
            => Box(parent, name, x0, x1, floorY, y, z0, z1);

        /// <summary>A straight railing (or parapet) standing on a surface at height y.</summary>
        static void RailX(Transform parent, float x0, float x1, float z, float y, float thick = RailThick, float height = RailHeight)
            => Box(parent, "PH_Rail", x0, x1, y, y + height, z - thick * 0.5f, z + thick * 0.5f);

        static void RailZ(Transform parent, float z0, float z1, float x, float y, float thick = RailThick, float height = RailHeight)
            => Box(parent, "PH_Rail", x - thick * 0.5f, x + thick * 0.5f, y, y + height, z0, z1);

        /// <summary>A railing that follows a flight: a and b are points on the walking surface.</summary>
        static void SlopedRail(Transform parent, Vector3 a, Vector3 b)
        {
            Vector3 dir = b - a;
            Quaternion rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            Vector3 centre = (a + b) * 0.5f + rot * Vector3.up * (RailHeight * 0.5f + 0.05f);
            G.Block(parent, "PH_Rail", centre, new Vector3(RailThick, RailHeight, dir.magnitude), rot);
        }

        /// <summary>
        /// One flight along x in a lane (z0..z1), climbing from (xFrom, yFrom) to (xTo, yTo),
        /// solid underneath down to floorY. railZ is the side that gets a railing (NaN for none).
        /// </summary>
        static void Flight(Transform parent, string name, float xFrom, float xTo, float yFrom, float yTo,
            float floorY, float z0, float z1, float railZ)
        {
            Wedge(parent, name, xFrom, xTo, yFrom, yTo, floorY, z0, z1);
            if (!float.IsNaN(railZ))
                SlopedRail(parent, new Vector3(xFrom, yFrom, railZ), new Vector3(xTo, yTo, railZ));
        }

        /// <summary>
        /// A solid block with a sloped top: flat bottom at floorY, top rising from yFrom at xFrom to yTo
        /// at xTo, across z0..z1. Convex mesh collider, grid material, UVs in metres.
        /// </summary>
        static GameObject Wedge(Transform parent, string name, float xFrom, float xTo, float yFrom, float yTo,
            float floorY, float z0, float z1)
        {
            float xa = Mathf.Min(xFrom, xTo), xb = Mathf.Max(xFrom, xTo);
            float ya = xFrom < xTo ? yFrom : yTo, yb = xFrom < xTo ? yTo : yFrom;
            var centre = new Vector3((xa + xb) * 0.5f, floorY, (z0 + z1) * 0.5f);
            Vector3 P(float x, float y, float z) => new Vector3(x, y, z) - centre;

            // Corners: bottom (b) and top (t) at the low-x (a) and high-x (b) ends, near (z0) and far (z1).
            Vector3 ba0 = P(xa, floorY, z0), bb0 = P(xb, floorY, z0), ba1 = P(xa, floorY, z1), bb1 = P(xb, floorY, z1);
            Vector3 ta0 = P(xa, ya, z0), tb0 = P(xb, yb, z0), ta1 = P(xa, ya, z1), tb1 = P(xb, yb, z1);

            var verts = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();
            Vector3 mid = P((xa + xb) * 0.5f, (floorY + (ya + yb) * 0.5f) * 0.5f, (z0 + z1) * 0.5f);

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-6f) return; // degenerate (a zero-height end)
                if (Vector3.Dot(n, (a + c) * 0.5f - mid) < 0f) { var t = b; b = d; d = t; n = -n; }
                n.Normalize();
                // Planar UVs on the face's dominant axis, in metres, so the grid tiles at 1 m.
                Vector2 UV(Vector3 v)
                {
                    Vector3 w = v + centre;
                    float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                    if (ay >= ax && ay >= az) return new Vector2(w.x, w.z);
                    if (ax >= az) return new Vector2(w.z, w.y);
                    return new Vector2(w.x, w.y);
                }
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                uvs.Add(UV(a)); uvs.Add(UV(b)); uvs.Add(UV(c)); uvs.Add(UV(d));
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            Quad(ta0, tb0, tb1, ta1); // sloped top
            Quad(ba0, ba1, bb1, bb0); // bottom
            Quad(ba0, bb0, tb0, ta0); // z0 side
            Quad(ba1, ta1, tb1, bb1); // z1 side
            Quad(ba0, ta0, ta1, ba1); // low-x end
            Quad(bb0, bb1, tb1, tb0); // high-x end

            var mesh = new Mesh { name = $"PH_Wedge_{name}" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = centre;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = G.gridMat;
            var col = go.AddComponent<MeshCollider>();
            col.sharedMesh = mesh;
            col.convex = true;
            return go;
        }

        // ---------------------------------------------------------------- level

        /// <summary>
        /// The right-side guide wall: a 3 m walkway, 120 m long, with the shipping channel to the west.
        /// Box buttresses under the walkway on the east side (away from the channel, as in photo 29),
        /// and the mooring dolphins carrying on downstream in the water.
        /// </summary>
        static void BuildGuideWall(Transform parent)
        {
            Box(parent, "PH_GuideWall", 0f, 3f, Base, WallTop, -120f, BlockFront);
            for (float z = -118f; z + 3f <= LowerZ0 - 1f; z += 9f)
            {
                // Buttresses, every 9 m: steps 1.6 m wide and 1.4 m below the walkway. You start on
                // the first one, so you learn straight away that they're walkable and that you climb
                // back up (clamber). They're hiding steps: lie prone against the wall face and the
                // walkway's edge hides you from a guard walking past above; lie out at the outer edge
                // and he can see you. The last one (HideStepZ), 12 m short of the stairs, is where
                // guard W meets a player who walks straight up the wall.
                Box(parent, "PH_Buttress", 3f, 3f + HideStepWidth, Base, HideStepTop, z, z + 3f);
            }

            // No railings: the edge rules stop you walking off (you hang instead), and the open tip
            // lets you dash-jump out to the dolphins. A low concrete lip marks each edge from above.
            var lips = G.Group(parent, "PH_EdgeLips");
            G.Visual(PrimitiveType.Cube, lips, "PH_EdgeLip", new Vector3(0.075f, WallTop + 0.075f, (-120f + BlockFront) * 0.5f),
                new Vector3(0.15f, 0.15f, BlockFront + 120f), G.gridMat);
            float eastLipEnd = LowerZ0;
            G.Visual(PrimitiveType.Cube, lips, "PH_EdgeLip", new Vector3(2.925f, WallTop + 0.075f, (-120f + eastLipEnd) * 0.5f),
                new Vector3(0.15f, 0.15f, eastLipEnd + 120f), G.gridMat);

            // Mooring dolphins: round concrete posts downstream of the tip, 0.5 m below the wall top.
            // Gaps: 3.6 m from the tip, then 3.2, 3.2, and 4.2 to the last one, where a short jump ends
            // in a ledge catch. The last one will hold a hidden item.
            var dolphins = G.Group(parent, "PH_Dolphins");
            float h = WallTop - 0.5f - WaterY;
            float[] centres = { -125f, -131f, -137f, -144f };
            foreach (float z in centres)
            {
                var d = G.Visual(PrimitiveType.Cylinder, dolphins, "PH_Dolphin",
                    new Vector3(1.5f, WaterY + h * 0.5f, z), new Vector3(DolphinDiameter, h * 0.5f, DolphinDiameter), G.gridMat);
                var col = d.AddComponent<MeshCollider>(); // flat top, unlike the primitive's capsule
                col.sharedMesh = d.GetComponent<MeshFilter>().sharedMesh;
                col.convex = true;
            }
            var item = G.Visual(PrimitiveType.Cube, dolphins, "PH_ItemMarker",
                new Vector3(1.5f, WallTop - 0.5f + 0.25f, centres[centres.Length - 1]), new Vector3(0.4f, 0.4f, 0.4f), G.noseMat);
            item.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
        }

        const float DolphinDiameter = 2.8f;

        /// <summary>The lower block of the lock head: its top is the ledge (22 x 11 m), with a small hut.</summary>
        static void BuildLowerBlock(Transform parent)
        {
            Box(parent, "PH_LowerBlock", 0f, 22f, Base, LedgeTop, BlockFront, PierFace);

            // Ledge railings: the front edge (gap at the top of the lower stairs), the west and east ends.
            float gap0 = LowerTopX0, gap1 = LowerTopX0 + LandingDepth;
            RailX(parent, 0f, gap0, BlockFront + 0.05f, LedgeTop);
            RailX(parent, gap1, 22f, BlockFront + 0.05f, LedgeTop);
            RailZ(parent, BlockFront, PierFace, 0.05f, LedgeTop);
            RailZ(parent, BlockFront, PierFace, 21.95f, LedgeTop);

            // Hut near the top of the lower stairs: natural cover.
            Box(parent, "PH_Hut", 0.6f, 4.6f, LedgeTop, LedgeTop + 2.5f, 3.6f, 6.6f);
        }

        /// <summary>The upper stair's first flight climbs east from the foot at the west end.</summary>
        const bool UpperFirstEast = true;

        /// <summary>West end of the upper stair's top landing (the gap in the bridge parapet).</summary>
        static float UpperTopX0 => (UpperFlights % 2 == 1) == UpperFirstEast ? UpperX0 + UpperLength - LandingDepth : UpperX0;

        /// <summary>West end of the lower stair's top landing (where it opens onto the ledge).</summary>
        static float LowerTopX0 => LowerFlights % 2 == 0 ? LowerX0 : LowerX0 + LowerLength - LandingDepth;

        /// <summary>
        /// Lower stairs: a strip on the block's front face (x 3..10, z -6.6..-4), four flights of 1.6 m.
        /// Step east off the end of the guide wall onto the bottom landing; the top landing (west end)
        /// opens north onto the ledge.
        /// </summary>
        static void BuildLowerStairs(Transform parent)
        {
            StackedStair(parent, LowerX0, LowerZ0, LowerFlights, LowerRise, LowerRun, WallTop, true, Base);
            parent.gameObject.AddComponent<NoClamber>(); // you can clamber onto it, not up off it
            StairWallFace(parent, LowerX0, LowerX0 + LowerLength, WallTop, LedgeTop, BlockFront);
        }

        /// <summary>
        /// Upper stairs: seven flights of 1.37 m against the pier face (x 13.6..20, z 4.4..7). The foot is
        /// at the west end; the top landing at the east end opens north onto the bridge through a gap
        /// in its south parapet (x 18.5..20). Solid under the first two flights (the crawl-in hiding
        /// space was removed after playtest). The foot is watched by guard S1 and L's searchlight.
        /// 1.9 m clear between its east end and the ledge's east rail.
        /// </summary>
        static void BuildUpperStairs(Transform parent)
        {
            StackedStair(parent, UpperX0, UpperZ0, UpperFlights, UpperRise, UpperRun, LedgeTop, UpperFirstEast, LedgeTop);
            parent.gameObject.AddComponent<NoClamber>(); // you can clamber onto it, not up off it
            StairWallFace(parent, UpperX0, UpperX0 + UpperLength, LedgeTop, DeckTop, PierFace);
        }

        /// <summary>
        /// The wall face behind a stair, as a thin skin just in front of it, and the whole stair put on
        /// the stair-light layer: guard flashlights draw their crisp overlay on its walls (the flights'
        /// sides, rails, dividers and this face), so you can see a guard on the stairs by his light.
        /// </summary>
        static void StairWallFace(Transform stair, float x0, float x1, float y0, float y1, float wallZ)
        {
            var face = G.Visual(PrimitiveType.Cube, stair, "PH_StairWallFace", new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, wallZ - 0.015f),
                new Vector3(x1 - x0, y1 - y0, 0.02f), G.gridMat);
            face.AddComponent<BoxCollider>(); // so the flashlights' wall overlay finds it (unit cube, scaled)
            G.SetLayerRecursively(stair, G.StairLightLayer);
        }

        /// <summary>
        /// A zig-zag stair up a wall face, two lanes deep (z0 outer, z0 + Lane inner, wall at z0 + 2 Lane).
        /// Flight i is in the outer lane when i is even, the inner one when odd, and climbs `rise` over
        /// `run`, with LandingDepth landings across both lanes at each end. So flight i + 2 runs straight
        /// over flight i. The bottom landing, the first two flights and the first turn are solid down to
        /// floorY (nothing is under them); the rest are slabs.
        ///
        /// hollowUnder: a hiding space in the inner lane under flight 2. Flight 2 is a slab; the first
        /// turn is solid only in the outer lane (a slab over the inner one, so the hiding space opens
        /// under it at that end, crawl height); a wall on the lane divider closes it off from the
        /// stair, and a wall at the foot end closes that end.
        /// </summary>
        static void StackedStair(Transform parent, float x0, float z0, int flights, float rise, float run,
            float yBottom, bool firstEast, float floorY, bool hollowUnder = false)
        {
            float x1 = x0 + LandingDepth * 2f + run;
            float fx0 = x0 + LandingDepth, fx1 = x1 - LandingDepth;
            float zMid = z0 + Lane, zWall = z0 + 2f * Lane;

            if (yBottom > floorY + 0.01f)
                Landing(parent, "PH_Landing_Bottom", firstEast ? x0 : fx1, firstEast ? fx0 : x1, z0, zWall, yBottom, floorY);

            for (int i = 0; i < flights; i++)
            {
                bool east = (i % 2 == 0) == firstEast;
                bool outer = i % 2 == 0;
                float za = outer ? z0 : zMid, zb = za + Lane;
                float ya = yBottom + i * rise, yb = ya + rise;
                float from = east ? fx0 : fx1, to = east ? fx1 : fx0;
                string name = $"PH_Flight_{i + 1}";
                if (i == 0 || (i == 1 && !hollowUnder)) Wedge(parent, name, from, to, ya, yb, floorY, za, zb);
                else SlopedSlab(parent, name, from, to, ya, yb, za, zb);
                // Rails: the outer edge (outer lane) and the lane divider (every flight).
                if (outer) SlopedRail(parent, new Vector3(from, ya, z0 + 0.05f), new Vector3(to, yb, z0 + 0.05f));
                SlopedRail(parent, new Vector3(from, ya, zMid), new Vector3(to, yb, zMid));

                // The landing at this flight's top end, across both lanes: a turn, or the top.
                bool top = i == flights - 1;
                float lx0 = east ? fx1 : x0, lx1 = east ? x1 : fx0;
                string lname = top ? "PH_Landing_Top" : $"PH_Landing_Turn{i + 1}";
                if (i == 0 && hollowUnder)
                {
                    Landing(parent, lname, lx0, lx1, z0, zMid, yb, floorY);
                    Box(parent, lname + "_Over", lx0, lx1, yb - SlabThick, yb, zMid, zWall);
                }
                else if (i == 0) Landing(parent, lname, lx0, lx1, z0, zWall, yb, floorY);
                else Box(parent, lname, lx0, lx1, yb - SlabThick, yb, z0, zWall);
                // Rails on its open sides: the far end and the outer (south) edge.
                RailZ(parent, z0, zWall, east ? x1 - 0.05f : x0 + 0.05f, yb);
                RailX(parent, lx0, lx1, z0 + 0.05f, yb);
            }

            if (hollowUnder && flights > 1)
            {
                // Under flight 2 (from the first turn's end back to the foot end): the divider wall up
                // into the slab's underside, then the same under the second turn, and a wall across
                // the inner lane at the foot end.
                const float Wall = 0.15f, Bury = 0.1f;
                bool firstGoesEast = firstEast;
                float turnEdge = firstGoesEast ? fx1 : fx0;   // flight 2 starts here, low
                float footEdge = firstGoesEast ? fx0 : fx1;   // and ends here, high
                float footEnd = firstGoesEast ? x0 : x1;
                float lowTop = yBottom + rise - SlabThick + Bury, highTop = yBottom + 2f * rise - SlabThick + Bury;
                Wedge(parent, "PH_HideWall_Divider", turnEdge, footEdge, lowTop, highTop, floorY, zMid, zMid + Wall);
                Box(parent, "PH_HideWall_Divider", Mathf.Min(footEdge, footEnd), Mathf.Max(footEdge, footEnd), floorY, highTop, zMid, zMid + Wall);
                float capA = firstGoesEast ? footEnd : footEnd - Wall;
                Box(parent, "PH_HideWall_End", capA, capA + Wall, floorY, highTop, zMid, zWall);
            }
        }

        /// <summary>A 0.3 m slab whose top runs from (xFrom, yFrom) to (xTo, yTo), across z0..z1.</summary>
        static void SlopedSlab(Transform parent, string name, float xFrom, float xTo, float yFrom, float yTo, float z0, float z1)
        {
            float zc = (z0 + z1) * 0.5f;
            Vector3 a = new Vector3(xFrom, yFrom, zc), b = new Vector3(xTo, yTo, zc);
            Vector3 dir = b - a;
            Quaternion rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            Vector3 centre = (a + b) * 0.5f - rot * Vector3.up * (SlabThick * 0.5f);
            G.Block(parent, name, centre, new Vector3(z1 - z0, SlabThick, dir.magnitude), rot);
        }

        /// <summary>
        /// The H6 bridge: a 15.6 m, four-lane road (z 7..22.6) from x -40 to 66 over chamber 1 (x -34..0, centre -17),
        /// the pier and onto the east bank. Walled off at both ends.
        /// </summary>
        static void BuildBridge(Transform parent)
        {
            const float z0 = RoadZ0, z1 = RoadZ1;

            // The pier under the bridge and the deck: solid from the water up (x 0..36, z 7..46.6).
            Box(parent, "PH_Pier", 0f, 36f, Base, DeckTop, z0, 44f + DeckShift);
            // Road slabs either side of the pier: over chamber 1 to the west, onto the bank to the east.
            Box(parent, "PH_Road_West", -40f, 0f, DeckTop - 1.5f, DeckTop, z0, z1);
            Box(parent, "PH_Road_East", 36f, 66f, DeckTop - 1.5f, DeckTop, z0, z1);
            // Chamber 1's far (west) wall under the bridge, and the walls framing the chamber.
            Box(parent, "PH_ChamberWall_West", -40f, -34f, Base, DeckTop - 1.5f, z0 - 4f, z1 + 4f);

            // Parapets. South: all along, with a gap at the top of the upper stairs.
            float pz = z0 + ParapetThick * 0.5f;
            RailX(parent, -40f, UpperTopX0, pz, DeckTop, ParapetThick);
            RailX(parent, UpperTopX0 + LandingDepth, 66f, pz, DeckTop, ParapetThick);
            // North: only where there's no pier deck beyond.
            float nz = z1 - ParapetThick * 0.5f;
            RailX(parent, -40f, 0f, nz, DeckTop, ParapetThick);
            RailX(parent, 36f, 66f, nz, DeckTop, ParapetThick);

            // Dead ends: tall walls past the climb limit at both ends.
            Box(parent, "PH_EndWall_West", -41f, -40f, DeckTop, DeckTop + 8f, z0, z1);
            Box(parent, "PH_EndWall_East", 66f, 67f, DeckTop, DeckTop + 8f, z0, z1);

            // Four lanes (3.9 m each): a double yellow centre line and dashed white lane lines.
            var yellow = G.MakeLitMaterial("PH_RoadYellow", null, new Color(0.85f, 0.7f, 0.15f));
            var white = G.MakeLitMaterial("PH_RoadWhite", null, new Color(0.85f, 0.85f, 0.82f));
            var marks = G.Group(parent, "PH_RoadMarkings");
            void Mark(Material m, float xa, float xb, float mz, float w)
            {
                var v = G.Visual(PrimitiveType.Cube, marks, "PH_RoadMark",
                    new Vector3((xa + xb) * 0.5f, DeckTop + 0.01f, mz), new Vector3(xb - xa, 0.02f, w), m);
                v.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            float zc = (z0 + z1) * 0.5f;
            Mark(yellow, -40f, 66f, zc - 0.12f, 0.12f);
            Mark(yellow, -40f, 66f, zc + 0.12f, 0.12f);
            foreach (float lz in new[] { z0 + RoadLane, z1 - RoadLane })
                for (float x = -38f; x < 66f; x += 9f)
                    Mark(white, x, Mathf.Min(x + 3f, 66f), lz, 0.12f);

            // Vehicles and cover on the road: BuildRoadLayout.
        }

        /// <summary>
        /// The pier deck north of the bridge (x 0..36, z 22.6..46.6): the gatehouse against the chamber edge,
        /// a small box between it and the bridge, open deck to the east, and an outbuilding further north.
        /// </summary>
        /// <summary>The chamber wall top running north off the deck's north-west corner: x 0..8, to z 53.</summary>
        const float WallTopX1 = 8f, WallTopZ1 = 53f;

        static void BuildPierDeck(Transform parent)
        {
            // Edges: a railed strip along the chamber (west), parapets east and north.
            const float s = DeckShift;
            RailZ(parent, 20f + s, 44f + s, 0.3f, DeckTop);
            RailZ(parent, 20f + s, 44f + s, 36f - ParapetThick * 0.5f, DeckTop, ParapetThick);
            RailX(parent, WallTopX1, 36f, 44f + s - ParapetThick * 0.5f, DeckTop, ParapetThick);

            // North-west corner: the chamber wall top carries on north along chamber 1 to the next
            // lock head (photos 29, 08). Here it's a short stub ending at a tall wall past the climb
            // limit; the level's goal is on it (BuildGoal).
            Box(parent, "PH_ChamberWallTop", 0f, WallTopX1, Base, DeckTop, 44f + s, WallTopZ1);
            RailZ(parent, 44f + s, WallTopZ1, 0.3f, DeckTop);
            RailZ(parent, 44f + s - ParapetThick, WallTopZ1, WallTopX1 + ParapetThick * 0.5f, DeckTop, ParapetThick);
            Box(parent, "PH_WallTopEnd", 0f, WallTopX1 + ParapetThick, DeckTop, DeckTop + 8f, WallTopZ1, WallTopZ1 + 1f);

            // Gatehouse: 15 x 13 m, 4 m tall. Door on its south face (x 13..15.5).
            var gatehouse = Box(parent, "PH_Gatehouse", 2.5f, 17.5f, DeckTop, DeckTop + 4f, 26f + s, 39f + s);
            var door = G.Visual(PrimitiveType.Cube, gatehouse.transform, "PH_GatehouseDoor",
                new Vector3(14.25f - 10f, 1.1f - 2f, -6.5f - 0.03f), new Vector3(2.5f, 2.2f, 0.06f), G.noseMat);
            door.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            Box(parent, "PH_SmallBox", 5f, 11f, DeckTop, DeckTop + 2.5f, 21.5f + s, 24.5f + s);
            Box(parent, "PH_Outbuilding", 24f, 32f, DeckTop, DeckTop + 3.5f, 35f + s, 41f + s);
        }

        /// <summary>
        /// Lamps from the road layout planner (blank planner, v345): (x, z, pool radius). Lampposts
        /// 5 m up on the road, 4 m up on the pier deck; the cone is set so the pool on the floor has
        /// that radius (Lit core, Dim outer ring, as the planner draws it).
        /// </summary>
        static readonly (float x, float z, float r)[] LayoutLamps =
        {
            (24f, 17f, 3f),      // work light at the median's west end
            (18f, 26f, 3.5f),
            (14f, 28.5f, 2.5f),  // over the gatehouse door
            (17.5f, 32.5f, 3.5f),
            (17.5f, 39.5f, 3.5f),
            (28f, 37.5f, 3.5f),
            (29f, 22.5f, 2.5f),  // road's north edge, by the deck's south-east crates (planner v440)
        };

        static void BuildLamps(Transform parent)
        {
            foreach (var (x, z, r) in LayoutLamps)
            {
                bool road = z <= RoadZ1;
                float h = road ? 5f : 4f;
                float angle = 2f * Mathf.Atan(r / h) * Mathf.Rad2Deg;
                G.SpotLamp(parent, "PH_Lamp", new Vector3(x, DeckTop + h, z), new Vector3(x, DeckTop, z), angle, 1.3f * Mathf.Sqrt(r * r + h * h));
                G.Visual(PrimitiveType.Cylinder, parent, "PH_LampPost",
                    new Vector3(x, DeckTop + h * 0.5f, z), new Vector3(0.15f, h * 0.5f, 0.15f), G.gridMat);
            }
        }

        // ---------------------------------------------------------------- road layout (planner)

        /// <summary>
        /// Props from the road layout planner, exactly as placed: type, centre (x, z), yaw (degrees
        /// clockwise from the piece's long axis pointing east; front = east at yaw 0), stack height.
        /// Source: the blank road layout planner, version 444 (boom gates merged in v105) (v359 nudged apart where pieces
        /// overlapped, written back, then edited). See design/tutorial-gatehouse/road/road-layout-v4.json.
        /// </summary>
        static readonly (string type, float x, float z, float yaw, int stack)[] LayoutProps =
        {
            // Boom gates across the deck, north of the gatehouse front.
            // (v105: two equal 7.85 m gates, posts at the gatehouse and by the east container, arms
            // meeting mid-deck; they used to be three 6 m ones, the east one clipping the container.)
            ("boomDeck", 21.425f, 30f, 0f, 1),
            ("boomDeck", 29.275f, 30f, 180f, 1),
            // South lanes, east half: the container corridor along the parapet.
            ("container40", 29.8f, 11f, 13f, 1),
            ("container40", 42.4f, 11f, 350f, 1),
            ("humvee", R4HumveeX, R4HumveeZ, 64f, 1),  // R4's
            // Trucks: west one just north of L and L2 (a 20 ft container on its trailer), east one diagonal.
            ("trailer", 0.7f, 13.5f, 10f, 1),
            ("cab", 7.9f, 13f, 341f, 1),
            ("container20", -0.8f, 13.5f, 11f, 1),     // on the trailer
            ("cab", TruckAX, TruckAZ, 141f, 1),        // Truck A: its headlights are T2's eyes
            ("trailer", 17.5f, 14f, 2f, 1),
            // West light wall: two Humvees behind a checkpoint boom gate, one long arm per
            // carriageway, posts at the road edges, meeting at the median. The arms are at about
            // 1 m, so the headlights shine under them down the road.
            ("humvee", -29f, 11.5f, 0f, 1),
            ("humvee", -29f, 18.5f, 0f, 1),
            ("boomRoad", -23.5f, 11f, 270f, 1),
            ("boomRoad", -23.5f, 18.55f, 90f, 1),
            // West zigzag.
            ("cab", -14.1f, 9.9f, 177f, 1),
            ("trailer", -12f, 16f, 91f, 1),
            ("container20", -12f, 19.5f, 92f, 1),      // on the trailer
            ("car", -7.5f, 12f, 215f, 1),
            ("container20", 0.5f, 10f, 352f, 1),
            ("humvee", -6.5f, 17.5f, 0f, 1),           // H1's
            ("car", CarAX, CarAZ, 23f, 1),            // Car A: headlights on (planner), G1 and G2's eyes
            // North lanes, middle.
            ("container20", 32.5f, 21.5f, 0f, 1),
            ("container40", 20.5f, 19.3f, 334f, 1),
            ("jersey", 27.95f, 20.5f, 0f, 1),
            ("container20", 38f, 17f, 70f, 1),
            ("car", 47.5f, 17.5f, 282f, 1),
            // East end: container yard.
            ("container20", 51.3f, 11.5f, 48f, 1),
            ("container20", 52f, 19f, 66f, 1),
            ("container40", 59f, 13.5f, 297f, 1),
            ("container20", 57f, 19.5f, 39f, 1),
            ("container40", 64.5f, 16f, 88f, 1),
            // Pier deck, front: crates in the north-west corner, a car, crates and a container
            // along the boom-gate approach.
            ("crate", 0.5f, 23.5f, 0f, 1),
            ("crate", 1.8f, 24.5f, 0f, 1),
            ("car", 15f, 22f, 351f, 1),
            ("crate", 13f, 26f, 0f, 1),
            ("container20", 22.5f, 25.5f, 300f, 1),
            ("crate", 25f, 25f, 0f, 1),
            ("crate", 27f, 26.5f, 0f, 1),
            ("crate", 30f, 26.5f, 352f, 1),
            // Planner v440 additions: a container at the deck's east edge (P2 turns back short of it),
            // and two crates on the road by L.
            ("container20", 34.5f, 30.5f, 90f, 1),
            ("crate", 11f, 8f, 0f, 1),
            ("crate", 9.5f, 10f, 0f, 1),
        };

        /// <summary>Is (x, z) on the footprint of a trailer in LayoutProps? (Containers and crates there sit on its deck.)</summary>
        static bool OnTrailer(float x, float z)
        {
            foreach (var (type, tx, tz, yaw, _) in LayoutProps)
            {
                if (type != "trailer") continue;
                Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * new Vector3(x - tx, 0f, z - tz);
                if (Mathf.Abs(local.x) <= 6.25f && Mathf.Abs(local.z) <= 1.25f) return true;
            }
            return false;
        }

        const float TrailerDeckTop = 1.4f;
        const float CabChassisTop = 0.95f; // under a trailer deck's 1.0 m underside, so a coupled nose doesn't clip

        /// <summary>Truck A (the planner's note): the cab whose headlights cover the gap between it and the south parapet.</summary>
        const float TruckAX = 20.6f, TruckAZ = 11.3f;

        /// <summary>Car A (planner: headlights on): its beam covers "highlighted spot A" (12.5, 17), and it's G1 and G2's eyes.</summary>
        const float CarAX = 2.5f, CarAZ = 20f;
        static StealthLight carAHeadlights;

        /// <summary>R4's Humvee (he rides in its bed); its blocks don't shade his searchlight.</summary>
        const float R4HumveeX = 41.5f, R4HumveeZ = 19.5f;
        static Transform r4Humvee;

        /// <summary>Truck A's headlights, set by BuildRoadLayout; BuildGuards hands them to T2 (standing in them = spotted).</summary>
        static StealthLight truckAHeadlights;

        /// <summary>Is (x, z) over a cab's chassis in LayoutProps? (A trailer leaves its landing legs out there.)</summary>
        static bool OverCabChassis(float x, float z)
        {
            foreach (var (type, cx, cz, yaw, _) in LayoutProps)
            {
                if (type != "cab") continue;
                Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * new Vector3(x - cx, 0f, z - cz);
                if (local.x >= -3.2f && local.x <= -0.4f && Mathf.Abs(local.z) <= 1.35f) return true;
            }
            return false;
        }

        const float HumveeBedFloor = 0.9f;

        /// <summary>The middle of a Humvee's open bed, on its floor (for a guard riding in the back).</summary>
        static Vector3 HumveeBed(float x, float z, float yaw)
            => new Vector3(x, DeckTop, z) + Quaternion.Euler(0f, yaw, 0f) * new Vector3(-1.43f, HumveeBedFloor, 0f);

        /// <summary>
        /// The road's vehicles and cover. Sizes match the planner. Trucks are a cab plus a flatbed
        /// trailer whose deck sits 1 m up, so you can crawl underneath. Humvees and cabs have headlights
        /// (the planner's light cones).
        /// Trucks (cab, trailer, anything on a trailer) are NoClimbOnto: you go round or under them,
        /// never over the top. Truck A also has headlights that are a guard's eyes (see BuildGuards).
        /// </summary>
        static void BuildRoadLayout(Transform parent)
        {
            var lights = G.Group(root, "PH_RoadLayoutLights");
            truckAHeadlights = null;
            carAHeadlights = null;
            r4Humvee = null;
            foreach (var (type, x, z, yaw, stack) in LayoutProps)
            {
                Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
                // Containers and crates placed on a trailer sit on its deck (the planner's rule).
                bool raised = (type.StartsWith("container") || type == "crate") && OnTrailer(x, z);
                Vector3 c = new Vector3(x, DeckTop + (raised ? TrailerDeckTop : 0f), z);
                // Trucks and their loads go in their own group, marked so you can't climb onto them.
                Transform into = parent;
                if (type == "cab" || type == "trailer" || raised)
                {
                    into = G.Group(parent, type == "cab" ? "PH_Truck_Cab" : type == "trailer" ? "PH_Truck_Trailer" : "PH_Truck_Load");
                    into.gameObject.AddComponent<NoClimbOnto>();
                    if (type == "trailer") into.gameObject.AddComponent<ConcealUnder>(); // hide underneath it
                }
                else if (type == "car") into = G.Group(parent, "PH_Car");
                else if (type == "humvee")
                {
                    into = G.Group(parent, "PH_Humvee");
                    if (Mathf.Abs(x - R4HumveeX) < 0.01f && Mathf.Abs(z - R4HumveeZ) < 0.01f) r4Humvee = into;
                }
                // Headlights as the planner draws them: a flat 34-degree sector on the floor, 14 m out,
                // starting right at the front bumper (frontX). Inner part Lit, outer ring Dim.
                // The vehicle's own blocks don't shade them.
                StealthLight Headlights(string name, float frontX)
                {
                    Vector3 hlAt = c + rot * new Vector3(frontX + 0.02f, 1f, 0f);
                    var hlBeam = G.SpotLamp(lights, name, hlAt, hlAt + rot * new Vector3(12f, -1f, 0f), 34f, 14f).GetComponent<StealthLight>();
                    hlBeam.flatSector = true;
                    hlBeam.ignoreRoot = into;
                    return hlBeam;
                }
                // A box in the piece's own frame: lx along its length (+ = front), lz across, y up from the deck.
                void Part(string name, float lx0, float lx1, float y0, float y1, float lz0, float lz1)
                {
                    Vector3 local = new Vector3((lx0 + lx1) * 0.5f, (y0 + y1) * 0.5f, (lz0 + lz1) * 0.5f);
                    G.Block(into, name, c + rot * local, new Vector3(lx1 - lx0, y1 - y0, lz1 - lz0), rot);
                }
                switch (type)
                {
                    case "container40": Part("PH_Container40", -6.1f, 6.1f, 0f, 2.6f * stack, -1.22f, 1.22f); break;
                    case "container20": Part("PH_Container20", -3.05f, 3.05f, 0f, 2.6f * stack, -1.22f, 1.22f); break;
                    case "car":
                        Part("PH_Car", -1.9f, 1.9f, 0f, 1.6f, -1.3f, 1.3f);
                        // Cars' headlights are off unless the planner switches them on (only Car A).
                        if (Mathf.Abs(x - CarAX) < 0.01f && Mathf.Abs(z - CarAZ) < 0.01f)
                        {
                            carAHeadlights = Headlights("PH_CarA_Headlights", 1.9f);
                            // The whole wedge counts: anywhere in it, G1 and G2 spot you at once.
                            carAHeadlights.litFraction = 1f;
                            carAHeadlights.litRangeFraction = 1f;
                        }
                        break;
                    case "jersey": Part("PH_JerseyBarrier", -1.5f, 1.5f, 0f, 0.8f, -0.3f, 0.3f); break;
                    case "sandbag": Part("PH_Sandbags", -1.2f, 1.2f, 0f, 1f, -0.4f, 0.4f); break;
                    case "crate": Part("PH_Crate", -0.6f, 0.6f, 0f, 1.2f, -0.6f, 0.6f); break;
                    case "boom":
                        // Post at the west end, arm at about 1 m: crawl under it or clamber over.
                        Part("PH_BoomPost", -3f, -2.6f, 0f, 1.1f, -0.2f, 0.2f);
                        Part("PH_BoomArm", -2.6f, 3f, 0.95f, 1.1f, -0.08f, 0.08f);
                        break;
                    case "boomDeck":
                        // Deck boom gate, 7.85 m: post at one end, arm at about 1 m. Crawl under or clamber over.
                        Part("PH_BoomPost", -3.925f, -3.525f, 0f, 1.1f, -0.2f, 0.2f);
                        Part("PH_BoomArm", -3.525f, 3.925f, 0.95f, 1.1f, -0.08f, 0.08f);
                        break;
                    case "boomRoad":
                        // A road boom gate spanning one carriageway (7.3 m): post at one end, arm at about 1 m.
                        // Guards duck under the arm (it's left out of the NavMesh); you crawl under it.
                        Part("PH_BoomPost", -3.65f, -3.25f, 0f, 1.1f, -0.2f, 0.2f);
                        Part("PH_BoomArm", -3.25f, 3.65f, 0.95f, 1.1f, -0.08f, 0.08f);
                        G.SetLayerRecursively(into.GetChild(into.childCount - 1), G.NavIgnoreLayer);
                        break;
                    case "humvee":
                        // Two-door pickup: hood, cab, and an open bed at the back (floor 0.9 m, sides to 1.3 m).
                        Part("PH_HumveeHood", 1f, 2.45f, 0f, 1.2f, -1.1f, 1.1f);
                        Part("PH_HumveeCab", -0.5f, 1f, 0f, 1.9f, -1.1f, 1.1f);
                        Part("PH_HumveeBedFloor", -2.45f, -0.5f, 0f, HumveeBedFloor, -1.1f, 1.1f);
                        Part("PH_HumveeBedSide", -2.45f, -0.5f, HumveeBedFloor, 1.3f, -1.1f, -1f);
                        Part("PH_HumveeBedSide", -2.45f, -0.5f, HumveeBedFloor, 1.3f, 1f, 1.1f);
                        Part("PH_HumveeTailgate", -2.45f, -2.35f, HumveeBedFloor, 1.3f, -1f, 1f);
                        Headlights("PH_HumveeHeadlight", 2.45f);
                        break;
                    case "cab":
                        // Tractor unit: cab at the front, a low chassis behind it (low enough to sit
                        // under a trailer's nose without clipping it).
                        Part("PH_TruckCab", -0.5f, 3.1f, 0f, 3.2f, -1.25f, 1.25f);
                        Part("PH_TruckChassis", -3.1f, -0.5f, 0f, CabChassisTop, -1.25f, 1.25f);
                        Headlights("PH_TruckHeadlight", 3.1f);
                        if (Mathf.Abs(x - TruckAX) < 0.01f && Mathf.Abs(z - TruckAZ) < 0.01f)
                        {
                            // Truck A also has a wide close beam, every bit of it Lit, from just inside
                            // the cab (so its floor pool starts at the bumper) out to 9 m. It covers the
                            // whole gap between the cab's front and the south parapet: no way past
                            // without crossing it. The cab's own blocks don't shade it.
                            Vector3 srcA = c + rot * new Vector3(2f, 1f, 0f);
                            var beamA = G.SpotLamp(lights, "PH_TruckA_Headlights", srcA, c + rot * new Vector3(8f, 0f, 0f), 70f, 9f);
                            truckAHeadlights = beamA.GetComponent<StealthLight>();
                            truckAHeadlights.litFraction = 1f;
                            truckAHeadlights.litRangeFraction = 1f;
                            truckAHeadlights.ignoreRoot = into;
                            // Headlamp lenses on the grille, so it reads as the truck's lights.
                            foreach (float side in new[] { -0.8f, 0.8f })
                                G.Visual(PrimitiveType.Cube, into, "PH_TruckA_Headlamp", c + rot * new Vector3(3.12f, 1f, side),
                                    new Vector3(0.06f, 0.25f, 0.4f), G.lampMat).transform.rotation = rot;
                        }
                        break;
                    case "trailer":
                        // Deck 1.0..1.4 m up, open underneath for crawling. Wheels at the back, legs at the front.
                        Part("PH_TrailerDeck", -6.25f, 6.25f, 1f, 1.4f, -1.25f, 1.25f);
                        foreach (float side in new[] { -1f, 1f })
                        {
                            Part("PH_TrailerWheels", -5.6f, -3.2f, 0f, 1f, side * 1.25f - (side > 0 ? 0.5f : 0f), side * 1.25f + (side < 0 ? 0.5f : 0f));
                            // Landing legs, unless a cab's chassis is under that spot.
                            Vector3 leg = c + rot * new Vector3(3.7f, 0f, side);
                            if (!OverCabChassis(leg.x, leg.z))
                                Part("PH_TrailerLeg", 3.6f, 3.8f, 0f, 1f, side * 1f - 0.1f, side * 1f + 0.1f);
                        }
                        break;
                }
            }
        }

        /// <summary>
        /// First-pass guards from design/guard-vision/guard-vision-spec.md (map A placement).
        /// Each stands at one point (a one-point route: no back-and-forth) and sweeps its head.
        ///   W  top of the lower stairs; comes down and walks the guide wall toward you when you near
        ///      its end (PatrolOnCue). Teaches: get off his path and lie low (the hiding step).
        ///   L, L2  bridge south parapet, 9.6 m above the ledge, facing south, each with a swivel
        ///          spotlight sweeping the ledge, out of step so a gap opens.
        ///   Road guards (R, G, T): from the road layout planner, see below.
        /// Plus a lamp on the ledge east of the upper stair's foot. Open in the design: which way W and L2 face, and
        /// whether the Humvee light wall gets a guard (it doesn't yet).
        /// </summary>
        static void BuildGuards(Transform player)
        {
            var routes = new GameObject("PH_PatrolRoutes").transform;
            // sweep: total head swivel in degrees (0 = still, < 0 = the default 45 each way);
            // sweepTime: seconds from one side to the other.
            void Post(string id, Vector3 position, float yaw, float sweep = -1f, float sweepTime = 8f)
            {
                var route = G.Route(routes, "PH_Route_" + id, true, 3f, (position, yaw));
                G.BuildGuard("PH_Guard_" + id, position, yaw, route, player);
                if (sweep < 0f) return;
                var brain = GameObject.Find("PH_Guard_" + id).GetComponent<GuardBrain>();
                brain.sweepAngle = sweep * 0.5f;
                brain.sweepSpeed = Mathf.PI / Mathf.Max(1f, sweepTime);
            }
            void Patrol(string id, params Vector3[] points)
            {
                var pts = new (Vector3 pos, float yaw)[points.Length];
                for (int i = 0; i < points.Length; i++)
                {
                    Vector3 to = points[(i + 1) % points.Length] - points[i];
                    pts[i] = (points[i], to.sqrMagnitude > 0.01f ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : 0f);
                }
                var route = G.Route(routes, "PH_Route_" + id, true, 2f, pts);
                G.BuildGuard("PH_Guard_" + id, points[0], pts[0].yaw, route, player);
            }
            Vector3 D(float x, float z) => new Vector3(x, DeckTop, z);

            // W: starts at the top of the lower stairs, on the ledge, facing out over them. When you
            // get near the end of the guide wall he comes down (his flashlight shows him on the
            // flights), then walks south down the walkway toward you, past the hiding step, and
            // on to a beat well down the wall, clear of the stairs (PatrolOnCue).
            Vector3 wTop = new Vector3(LowerX0 + LandingDepth * 0.5f, LedgeTop, BlockFront + 1.2f);
            var wPost = G.Route(routes, "PH_Route_W_Post", true, 3f, (wTop, 180f));
            G.BuildGuard("PH_Guard_W", wTop, 180f, wPost, player);
            var wBrain = GameObject.Find("PH_Guard_W").GetComponent<GuardBrain>();
            wBrain.sweepAngle = 20f; // a small look round while he waits up top
            Vector3 Wk(float x, float z) => new Vector3(x, WallTop, z);
            // Rendezvous: timed so a player walking straight up the wall meets him on the walkway
            // right beside the hiding step (walk point 2). He sets off while you're still in the
            // dam view and paces himself to keep the appointment (PatrolOnCue).
            var wWalk = G.RouteTimed(routes, "PH_Route_W_Walk", 0f,
                (new Vector3(LowerX0 + LandingDepth * 0.5f, WallTop, LowerZ0 + Lane), 225f, 0f), // bottom landing
                (Wk(1.5f, LowerZ0 - 1f), 180f, 0f),
                (Wk(1.5f, HideStepZ + 1.5f), 180f, 0f),                                           // beside the hiding step
                (Wk(1.5f, -38f), 180f, 1f));
            var wBeat = G.Route(routes, "PH_Route_W_Beat", true, 2f, (Wk(1.5f, -62f), 0f), (Wk(1.5f, -38f), 180f));
            var wCue = new GameObject("PH_W_Cue").AddComponent<PatrolOnCue>();
            wCue.guard = wBrain;
            wCue.walk = wWalk;
            wCue.thenRoute = wBeat;
            wCue.player = player;
            wCue.meetIndex = 2;
            // The over-the-shoulder shot ends (top-down again) the moment he's further south than you,
            // or you reach the end of the walkway, whichever comes first.
            wCue.zoneUntilPassed = GameObject.Find("PH_Cam_Approach").GetComponent<CameraZone>();
            wCue.zoneEndZ = BlockFront - 0.5f;
            wCue.cueZone = new Bounds(new Vector3(2.5f, WallTop + 1f, (-120f + HideStepZ) * 0.5f), new Vector3(12f, 6f, HideStepZ + 120f)); // the wall, south of the step

            // Respawn checkpoint: the lower stair's top landing, facing the ledge, at its east side
            // (v85: moved 0.45 m right, off the line of W's old post). Reach it and going down
            // restarts you here, with W already off on his beat down the wall (moved there before
            // he can look, so he can't spot you in the first frame).
            var checkpoint = new GameObject("PH_Checkpoint_LowerStairTop").AddComponent<Checkpoint>();
            checkpoint.transform.position = new Vector3(LowerTopX0 + LandingDepth - 0.3f, LedgeTop + 0.05f, LowerZ0 + Lane);
            checkpoint.size = new Vector3(LandingDepth, 3f, 2f * Lane);
            checkpoint.yaw = 0f;
            checkpoint.skipCues = new[] { wCue };
            Post("L", new Vector3(8f, DeckTop, 7.6f), 180f);
            Post("L2", new Vector3(3f, DeckTop, 7.8f), 180f);

            // Shift change on the ledge (landing planner). S1 stands south of the upper stair's foot,
            // looking north-west across the ledge; S2 stands at the post on the bridge, west of the stair's top. Nothing
            // happens until you step onto the ledge: then S2 comes down the stairs to relieve S1.
            // They meet mid-ledge, swap, and S1 walks back up to the post. Then it repeats every 45 s
            // with roles swapped.
            //
            // (Planner edit, v51: S1 no longer walks a beat, and L's light loops on its own rather than
            // being kept in step with him by StairWatch.) While the relief walks back up, the ledge
            // post is empty: that's your gap to follow S1 up.
            Vector3 Ld(float x, float z) => new Vector3(x, LedgeTop, z);
            // S1 stands by the ledge lamp, in its pool (walk up to him and you're Lit), facing north-west
            // across the ledge toward the upper stair's foot. Crate B shades the foot from his
            // flashlight: the sneak route is crate A -> along the stair's south side -> hide north of B
            // -> onto the stair.
            Vector3 watchPos = Ld(16.6f, 0.9f);
            const float s1Yaw = 320f; // planner v155: turned a little west, so the gap between crates A and B stays dark
            var shiftLoop = G.Route(routes, "PH_Route_Shift_Loop", true, 3f, (watchPos, s1Yaw));
            Vector3 postPos = D(14f, 7.8f);
            var shiftPost = G.Route(routes, "PH_Route_Shift_Post", true, 3f, (postPos, 160f));
            // The relief comes down and stops beside S1 (out of his beam), and S1 stays on his spot
            // facing the entrance until the swap, so the stair is never left unwatched: you can only
            // go up after the swap, behind S1 as he climbs to the post.
            Vector3 meetPos = Ld(15.4f, 0.2f), toS1 = watchPos - meetPos;
            var shiftMeet = G.Route(routes, "PH_Route_Shift_Meet", true, 3f, (meetPos, Mathf.Atan2(toS1.x, toS1.z) * Mathf.Rad2Deg));
            // After the swap the newcomer doesn't take S1's spot: he goes to the ledge's south edge
            // (13.5, -3.5), facing out over the water (landing planner, "S2 endpoint").
            var shiftAfter = G.Route(routes, "PH_Route_Shift_After", true, 3f, (Ld(13.5f, -3.5f), 180f));
            var shiftPartner = G.Route(routes, "PH_Route_Shift_Partner", true, 3f, (watchPos, s1Yaw));
            G.BuildGuard("PH_Guard_S1", watchPos, shiftLoop.GetPoint(0).eulerAngles.y, shiftLoop, player);
            G.BuildGuard("PH_Guard_S2", postPos, 160f, shiftPost, player);
            var s1 = GameObject.Find("PH_Guard_S1").GetComponent<GuardBrain>();
            var s2 = GameObject.Find("PH_Guard_S2").GetComponent<GuardBrain>();
            s1.sweepAngle = s2.sweepAngle = 0f; // heads still: the flashlight stays on what he faces
            // They only walk between posts (up and down the stairs, to the meet): brisk, not a stroll.
            s1.walkSpeed = s2.walkSpeed = 2.4f;
            var shift = new GameObject("PH_ShiftChange").AddComponent<ShiftChange>();
            shift.patrolling = s1;
            shift.onPost = s2;
            shift.patrolRoute = shiftLoop;
            shift.postRoute = shiftPost;
            shift.meetRoute = shiftMeet;
            shift.partnerRoute = shiftPartner;
            shift.reliefInterval = 45f;
            shift.handoverRoute = shiftAfter;
            // And the guard going up doesn't stand at S2's old post by the stair's top (he'd be
            // looking right at you coming up behind him): he goes 3 m further west and faces
            // south-south-west over the parapet, with the stair's exit behind him.
            shift.handoverPostRoute = G.Route(routes, "PH_Route_Shift_PostAfter", true, 3f, (D(11f, 8.2f), 200f));
            // Planner v440: one shift change only. The guard going up doesn't stay by the stair's top:
            // he walks west along the bottom (south side) of the road, under the boom gate, to the
            // light wall's south end ("guard Z", (-29, 9)), and stands there facing east, sweeping 60.
            shift.leaveWalk = G.RouteTimed(routes, "PH_Route_Shift_Leave", 0f,
                (D(UpperTopX0 + LandingDepth * 0.5f, RoadZ0 + 1.2f), 270f, 0f),
                (D(-8f, RoadZ0 + 1f), 270f, 0f),
                (D(-29f, 9f), 90f, 4f));
            shift.leaveFinal = G.Route(routes, "PH_Route_Z", true, 3f, (D(-29f, 9f), 90f));
            shift.leaveSweepAngle = 30f;
            shift.leaveSweepSpeed = Mathf.PI / 8f;
            shift.player = player;
            shift.startZone = new Bounds(new Vector3(11f, LedgeTop + 1.5f, (BlockFront + PierFace) * 0.5f), new Vector3(22f, 3f, LedgeDepth));

            // Respawn checkpoint at the road's entrance: on the bridge just north of the upper stair's
            // exit, facing east along the route. Respawning here, the ledge shift change is already
            // over (S1 at guard Z's spot behind the light wall, S2 at the ledge's south edge) and
            // it's switched off. Clear of Truck A's beam (its Lit edge is 1.5 m west).
            var roadCheckpoint = new GameObject("PH_Checkpoint_RoadEntrance").AddComponent<Checkpoint>();
            roadCheckpoint.transform.position = new Vector3(UpperTopX0 + LandingDepth * 0.5f + 0.25f, DeckTop + 0.05f, RoadZ0 + 1.2f);
            roadCheckpoint.size = new Vector3(LandingDepth + 1f, 3f, 2f);
            roadCheckpoint.yaw = 90f;
            roadCheckpoint.placeGuards = new[] { s1, s2 };
            roadCheckpoint.placeRoutes = new[] { shift.leaveFinal, shiftAfter };
            roadCheckpoint.placeSweepAngles = new[] { shift.leaveSweepAngle, -1f };
            roadCheckpoint.disableOnRespawn = new Behaviour[] { shift };

            // Road guards from the blank road layout planner (v345), along the player's intended
            // route: east along the container corridor, back west down the median, behind L and L2,
            // through the west zigzag, onto the deck, and round the gatehouse to the chamber wall top.
            // Behind the west light wall (planner v440): three, each sweeping 60 degrees. A fourth spot
            // (planner "guard Z", (-29, 9)) is where the shift-change guard from the ledge ends up.
            Post("R1", D(-29f, 16f), 90f, 60f);
            Post("R1b", D(-29f, 13.5f), 90f, 60f);
            Post("R1c", D(-29f, 21f), 90f, 60f);
            Post("R4", HumveeBed(R4HumveeX, R4HumveeZ, 64f), 120f, 120f, 24f); // swivel searchlight, Humvee bed: a slow, even sweep (24 s side to side)
            GameObject.Find("PH_Guard_R4").GetComponent<GuardBrain>().evenSweep = true;
            GameObject.Find("PH_Guard_R4").GetComponent<GuardBrain>().mounted = true; // stays in the Humvee's bed
            Post("T2", D(30f, 19.5f), 206f, 180f);                       // north lanes, sweeping half round
            // Truck A's headlights are T2's eyes: cross the beam between the cab and the south parapet
            // and he spots you at once, wherever he's looking. Otherwise you could walk straight from
            // the start of the route (point 1) to the west half (point 8).
            if (truckAHeadlights != null)
                GameObject.Find("PH_Guard_T2").GetComponent<GuardVision>().searchlights = new[] { truckAHeadlights };
            Post("H1", HumveeBed(-6.5f, 17.5f, 0f), 149f, 130f);         // in the zigzag Humvee's bed
            GameObject.Find("PH_Guard_H1").GetComponent<GuardBrain>().mounted = true; // stays in the Humvee's bed
            Post("G1", D(6.5f, 23f), 180f, 0f);                          // in front of the small box (planner "Guard Y")
            Post("G2", D(9.5f, 23f), 180f, 0f);                          // (planner "Guard X")
            // Car A's headlights are G1 and G2's eyes: step into the beam round "highlighted spot A"
            // (12.5, 17) and they spot you at once. Otherwise you could cut from point 7 to point 23.
            if (carAHeadlights != null)
                foreach (var id in new[] { "PH_Guard_G1", "PH_Guard_G2" })
                    GameObject.Find(id).GetComponent<GuardVision>().searchlights = new[] { carAHeadlights };
            Post("G3", D(15.5f, 28f), 149f, 80f);                        // by the gatehouse door
            Post("G4", D(35f, 24f), 82f, 80f);                           // deck's south-east corner, facing the bank
            Post("B1", D(27f, 31f), 180f, 100f);                         // behind the boom gates
            // Patrols. N1: a short loop in the north lanes at the west end. P1: up and down the
            // strip between the gatehouse and the chamber edge (so you can't slip up it).
            Patrol("N1", D(0f, 21f), D(-5.5f, 20f), D(-10f, 21f), D(-5.5f, 21.5f));
            Patrol("P1", D(2f, 41f), D(2f, 26f), D(0.5f, 26f), D(0.5f, 41f));
            // P3 (planner v440): a loop round the outbuilding's south and west sides.
            Patrol("P3", D(33.5f, 44f), D(32.5f, 36.5f), D(23f, 36.5f), D(23f, 44f));
            // P2: east along the gatehouse's north side to the deck's east edge, where he stops and
            // looks out over the bank, swinging his head through 180 degrees; then back west.
            var p2 = G.RouteTimed(routes, "PH_Route_P2", 0f,
                (D(18.5f, 34f), 90f, 0f),
                (D(35.5f, 34f), 90f, 12f),   // the long look east, at the deck's edge
                (D(35.5f, 35.5f), 270f, 0f),
                (D(19.5f, 35.5f), 180f, 0f));
            G.BuildGuard("PH_Guard_P2", D(18.5f, 34f), 90f, p2, player);
            var p2Brain = GameObject.Find("PH_Guard_P2").GetComponent<GuardBrain>();
            p2Brain.sweepAngle = 90f;
            p2Brain.sweepSpeed = Mathf.PI / 8f;

            // R4's swivel searchlight: a narrow beam from his head (12 m, 20 degrees) that turns with
            // his sweep. Standing in it gets you spotted at once (GuardVision.searchlights).
            {
                var r4 = GameObject.Find("PH_Guard_R4");
                var r4Head = r4.GetComponent<GuardBrain>().head;
                var beam = G.SpotLamp(r4Head, "PH_R4_Searchlight", r4Head.position + r4Head.forward * 0.4f,
                    r4Head.position + r4Head.forward * 12f + Vector3.down * 2.6f, 20f, 14f, 40f);
                var beamStealth = beam.GetComponent<StealthLight>();
                beamStealth.litFraction = 1f;
                beamStealth.litRangeFraction = 1f;
                beamStealth.ignoreRoot = r4.transform;
                beamStealth.alsoIgnore = r4Humvee; // the Humvee he stands in doesn't block it
                r4.GetComponent<GuardVision>().searchlights = new[] { beamStealth };
                beam.cullingMask = 0; // drawn as a crisp footprint, like the other stark lights
                beam.renderingLayerMask = 0;
                beam.shadows = LightShadows.None;
                var fp = new GameObject("PH_R4_SearchlightFootprint");
                fp.AddComponent<MeshFilter>();
                fp.AddComponent<MeshRenderer>().sharedMaterial = G.coneMat;
                fp.AddComponent<LightFootprintMesh>().source = beamStealth;
            }

            // Swivel spotlights for L and L2: in their hands at the parapet, aimed down at the ledge.
            // Each is its guard's eyes: standing in the beam gets you spotted at once (GuardVision.searchlights).
            var lights = G.Group(root, "PH_GuardLights");
            // Each swivels its pool round a looped path over the ledge (landing planner, v51), at
            // about the speeds they had before (L 1.3 m/s, L2 1 m/s), half a lap out of step.
            // L's triangle: east of mid-ledge -> west -> north toward the upper stair's foot.
            // L2's triangle: off the lower stair's top -> north-east -> mid-ledge.
            // L's loop also swings east over crate B and the strip along the upper stair (v77): to get
            // from crate A to the stair you wait, clinging (Shift) to B's east face, in B's shadow,
            // while the pool passes. 17.4 s a lap (the same 1.37 m/s as before).
            var swivelL = Swivel(lights, "PH_Swivel_L", new Vector3(8f, DeckTop, 7.6f), Ld(13.5f, -0.5f), Ld(17.5f, 4.2f), 17.4f, 0f, true, 3.2f, Ld(7.5f, 1f), Ld(11f, 4f));
            var swivelL2 = Swivel(lights, "PH_Swivel_L2", new Vector3(3f, DeckTop, 7.8f), Ld(2f, -3.5f), Ld(7f, 0f), 18f, 0.5f, true, 3f, Ld(4.5f, 4f));
            GameObject.Find("PH_Guard_L").GetComponent<GuardVision>().searchlights = new[] { swivelL };
            GameObject.Find("PH_Guard_L2").GetComponent<GuardVision>().searchlights = new[] { swivelL2 };
            // Neither searchlight (nor the guard working it) can see you anywhere on either stair,
            // landings included: the stairs are safe from them. The pools go dark there too.
            var stairs = new[]
            {
                Box3(LowerX0, LowerX0 + LowerLength, WallTop - 1f, LedgeTop + 3f, LowerZ0, BlockFront),
                Box3(UpperX0, UpperX0 + UpperLength, LedgeTop - 1f, DeckTop + 3f, UpperZ0, PierFace),
            };
            foreach (var beam in new[] { swivelL, swivelL2 }) beam.blindZones = stairs;
            foreach (var id in new[] { "PH_Guard_L", "PH_Guard_L2" }) GameObject.Find(id).GetComponent<GuardVision>().blindZones = stairs;
            // Each light carries its guard's gun: caught in the beam, it locks on, follows you, and
            // fires fully automatic down the beam while he's alert (SearchlightGun).
            void Gun(StealthLight beam, string guard)
            {
                var gun = beam.gameObject.AddComponent<SearchlightGun>();
                gun.beam = beam;
                gun.swivel = beam.GetComponent<SwivelLight>();
                gun.owner = GameObject.Find(guard).GetComponent<GuardBrain>();
                gun.target = player;
                gun.muzzle = GameObject.Find(beam.name + "_Held").transform; // fires from the lamp in his hands
            }
            Gun(swivelL, "PH_Guard_L");
            Gun(swivelL2, "PH_Guard_L2");

            // Ledge lamp, south-west of the upper stair's entrance, over S1: all Lit, no Dim ring
            // (v57), a 4.2 m pool (the Lit core it had before). The cone is set to that radius on
            // the floor and the range reaches past its rim. The south-east corner stays dark.
            const float lampPool = 4.2f, lampHeight = 3.4f;
            Vector3 lampAt = new Vector3(15f, LedgeTop + lampHeight, -0.5f); // planner
            var lamp = G.SpotLamp(lights, "PH_Lamp", lampAt, lampAt + Vector3.down, 2f * Mathf.Atan(lampPool / lampHeight) * Mathf.Rad2Deg,
                1.3f * Mathf.Sqrt(lampPool * lampPool + lampHeight * lampHeight));
            var lampStealth = lamp.GetComponent<StealthLight>();
            lampStealth.litFraction = 1f;       // the whole pool is Lit
            lampStealth.litRangeFraction = 1f;
            G.Visual(PrimitiveType.Cylinder, lights, "PH_LampPost",
                new Vector3(lampAt.x, LedgeTop + 1.7f, lampAt.z), new Vector3(0.15f, 1.7f, 0.15f), G.gridMat);

            // Crates by the ledge's east end (landing planner): 1.2 m cubes, low enough to clamber.
            // A (19, 2) and B (15.5, 3): sneak from A to B along the upper stair's south side in the
            // dark, hide north of B, then step onto the stair. C (4, -2) and D (5, -1): the nook
            // east of C and south of D is in the shadow of L2's light.
            foreach (var (cx, cz) in new[] { (18.5f, -2f), (19.5f, -1f), (19f, 2f), (15.5f, 3f), (4f, -2f), (5f, -1f), (9f, -3.5f) })
                G.Block(root, "PH_Crate", new Vector3(cx, LedgeTop + 0.6f, cz), Vector3.one * 1.2f, Quaternion.identity)
                    .AddComponent<CoverOnlyShadow>(); // hides you from the searchlights only while you cling (Shift)
        }

        /// <summary>
        /// A ledge searchlight in a guard's hands. The pool is a crisp circle (radius) that runs along
        /// a path on the ledge floor (from, any stops, to; looped or back and forth): it's cast by an
        /// unseen light straight above it (a track SwivelLight pointing down, no fixture, no rails),
        /// which also does the Lit test. The guard (holder = his feet) holds the lamp you see, at chest
        /// height reaching out past the parapet, and swivels it to point at the pool
        /// (HeldSearchlight). The whole pool is Lit.
        /// </summary>
        static Bounds Box3(float x0, float x1, float y0, float y1, float z0, float z1)
            => new Bounds(new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, y1 - y0, z1 - z0));

        static StealthLight Swivel(Transform parent, string name, Vector3 holder, Vector3 from, Vector3 to, float sweepTime, float phase, bool loop, float radius, params Vector3[] stops)
        {
            float y = DeckTop + 1.3f, drop = y - LedgeTop;
            Vector3 A(Vector3 p) => new Vector3(p.x, y, p.z);
            float angle = 2f * Mathf.Atan(radius / drop) * Mathf.Rad2Deg;
            var light = G.SpotLamp(parent, name, A(from), new Vector3(from.x, LedgeTop, from.z), angle, drop * 1.25f, 40f);
            var bulb = light.transform.Find("PH_LampBulb");
            if (bulb != null) Object.DestroyImmediate(bulb.gameObject); // the light itself is unseen
            var stealth = light.GetComponent<StealthLight>();
            stealth.litFraction = 1f;       // the whole beam is Lit
            stealth.litRangeFraction = 1f;
            var swivel = light.gameObject.AddComponent<SwivelLight>();
            swivel.useTrack = true;
            swivel.trackFrom = A(from);
            swivel.trackTo = A(to);
            var mid = new Vector3[stops.Length];
            for (int i = 0; i < stops.Length; i++) mid[i] = A(stops[i]);
            swivel.trackStops = mid;
            swivel.trackLoop = loop;
            swivel.sweepTime = sweepTime;
            swivel.phase = phase;

            // The lamp in his hands, held out past the parapet's outer face.
            var held = new GameObject(name + "_Held").transform;
            held.SetParent(parent, false);
            held.position = new Vector3(holder.x, DeckTop + 1.45f, RoadZ0 - 0.2f);
            var lens = G.Visual(PrimitiveType.Cube, held, "PH_HeldLamp", Vector3.zero, new Vector3(0.4f, 0.4f, 0.5f), G.lampMat);
            lens.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var aim = held.gameObject.AddComponent<HeldSearchlight>();
            aim.source = light.transform;
            aim.floorY = LedgeTop;
            // Shadows come from his lamp, not from overhead: crates throw them away from the bridge.
            stealth.occlusionFrom = held;
            return stealth;
        }

        static void BuildWater()
        {
            var mat = G.MakeLitMaterial("PH_Water", null, new Color(0.05f, 0.09f, 0.13f));
            var water = G.Visual(PrimitiveType.Cube, null, "PH_Water",
                new Vector3(10f, WaterY - 0.05f, -60f), new Vector3(260f, 0.1f, 280f), mat);
            water.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>A trigger under the water. Falling off anywhere downs you, which restarts the scene.</summary>
        static void BuildFallHazard()
        {
            var hazard = new GameObject("PH_FallHazard");
            hazard.transform.position = new Vector3(10f, HazardY, -60f);
            var box = hazard.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(260f, 4f, 280f);
            hazard.AddComponent<FallHazard>();
        }

        /// <summary>
        /// Cinematic shots. Guide wall: top-down at the spawn (so you see the dolphins), then the camera
        /// swoops round to your right for the dam view, then settles over your right shoulder looking
        /// up the wall at the lock head (and guard W coming at you) to the wall's end. Each stair has a fixed
        /// camera out over the water, looking at it side-on.
        /// </summary>
        static void BuildCameraZones()
        {
            var zones = new GameObject("PH_CameraZones").transform; // outside PH_Level: triggers stay off the NavMesh

            // Opening shot (the level starts in it, no blend; also out over the dolphins), up to the
            // dam view: straight down from high up, with you in the bottom third
            // of the frame and about half of the first dolphin (8.5 m south of the spawn) at the
            // bottom edge. It holds still until you walk north of the spawn, then follows you up the
            // wall (along the wall only, so climbing onto the walkway doesn't shift it). After the
            // walk's shots (this, the dam view, the over-the-shoulder approach) it's the normal top-down.
            const float openingNorth = -96f, openingSouth = -150f;
            var opening = Zone(zones, "PH_Cam_Opening", CameraZone.Kind.Track,
                new Vector3(1.5f, 0.5f, (openingNorth + openingSouth) * 0.5f), new Vector3(10f, 8f, openingNorth - openingSouth), 1.5f);
            opening.eyeRelativeToPlayer = opening.lookRelativeToPlayer = true;
            opening.railFollow = true;
            opening.railPoint = new Vector3(1.5f, WallTop, 0f);
            opening.holdUntilZ = -116.5f; // the spawn
            // Straight down (north at the top of the screen), 16.9 m up with a 60 degree lens: the
            // frame spans 9.75 m each way from its centre, which is 2.4 m north of you, so you're a
            // little below the middle and the bottom edge is 7.35 m behind you: just past the first
            // dolphin's near edge (7.1 m), so it's barely in frame. The look point is nudged 5 cm
            // north so "up" stays north.
            opening.eyeStart = opening.eyeEnd = new Vector3(0f, 16.9f, 2.4f);
            opening.lookStart = opening.lookEnd = new Vector3(0f, 0f, 2.45f);
            // Off the tip of the wall (z -120) toward the dolphins it follows you again, easing over
            // 4 m into keeping you in the middle of the frame, so a dash-jump out stays in shot.
            opening.followSouthOfZ = -120f;
            opening.southBlend = 4f;
            opening.southCentreOffset = -2.4f;
            opening.fovStart = opening.fovEnd = 60f;
            opening.fixedControls = true;
            opening.controlYaw = 0f;

            // Along the wall (spawn at z -116.5): the opening shot to z -96, the dam view (z -96..-62, 34 m),
            // then the over-the-shoulder approach (z -62 to the wall's end).
            // Dam view: tracks alongside you, 9 m to your right (east), looking west past you over the river.
            var dam = Zone(zones, "PH_Cam_DamView", CameraZone.Kind.Track, new Vector3(1.5f, 0.5f, -79f), new Vector3(10f, 8f, 34f), 1.8f);
            dam.eyeRelativeToPlayer = true;
            dam.eyeStart = dam.eyeEnd = new Vector3(9f, 3.5f, -2f);
            dam.lookStart = dam.lookEnd = new Vector3(-30f, 4f, 8f);
            dam.fovStart = dam.fovEnd = 50f;
            // Up on the stick stays "along the wall" (north) for the whole walk, so stopping or
            // turning round never re-maps the controls to the side-on camera.
            dam.fixedControls = true;
            dam.controlYaw = 0f;

            // Approach: from the end of the dam view to the end of the walkway, one over-the-shoulder
            // shot looking up the wall at the lock head, so you watch W come down the stairs (his
            // flashlight) and walk straight at you. It starts a little high and wide behind your right
            // shoulder and slowly pushes in tight as you close in. Up on the stick stays north.
            var approach = Zone(zones, "PH_Cam_Approach", CameraZone.Kind.Crane,
                new Vector3(2f, 0f, (-62f + BlockFront) * 0.5f), new Vector3(10f, 6f, BlockFront + 62f), 1.5f);
            approach.progressStart = new Vector3(1.5f, 0f, -62f);
            approach.progressEnd = new Vector3(1.5f, 0f, HideStepZ);
            approach.easePower = 1.5f;
            approach.eyeRelativeToPlayer = true;
            approach.eyeStart = new Vector3(4f, 1.5f, -5.5f); // Cloux, tuned in the editor (x, y); z unchanged
            approach.eyeEnd = new Vector3(0.75f, 1.85f, -2.6f);
            approach.lookStart = new Vector3(-0.2f, 2.6f, 16f);
            approach.lookEnd = new Vector3(-0.3f, 1.5f, 8f);
            approach.fovStart = 46f;
            approach.fovEnd = 52f;
            approach.fixedControls = true;
            approach.controlYaw = 0f;

            // Stairs: fixed cameras over the water to the south, turning to keep you in frame. On a
            // stacked stair every flight but the last two has another flight straight over it, which
            // hides you from the top-down camera. So each zone is a box round its stair capped at the
            // turn under the last two flights (feet up to 15 cm above it): the side view lasts exactly
            // while there's stair over your head, and it's top-down from the first step up the
            // second-to-last flight (and back to the side view on the way down at the same point).
            float lx0 = LowerX0, lx1 = LowerX0 + LowerLength;
            float lowY0 = WallTop - 1f, lowY1 = WallTop + (LowerFlights - 2) * LowerRise + 0.15f;
            var lower = Zone(zones, "PH_Cam_LowerStairs", CameraZone.Kind.Fixed,
                new Vector3((lx0 - 0.5f + lx1 + 1f) * 0.5f, (lowY0 + lowY1) * 0.5f, (LowerZ0 - 1f + BlockFront) * 0.5f),
                new Vector3(lx1 + 1f - (lx0 - 0.5f), lowY1 - lowY0, BlockFront - (LowerZ0 - 1f)), 1f);
            lower.priority = 1; // wins over the approach shot where they meet at the walkway's end
            lower.eyeRelativeToPlayer = false;
            lower.eyeStart = lower.eyeEnd = new Vector3((lx0 + lx1) * 0.5f, WallTop + 5f, LowerZ0 - 12f);
            lower.lookStart = lower.lookEnd = new Vector3(0f, 1.2f, 0f);
            lower.fovStart = lower.fovEnd = 45f;

            float ux0 = UpperX0, ux1 = UpperX0 + UpperLength;
            float upY0 = LedgeTop - 1f, upY1 = LedgeTop + (UpperFlights - 2) * UpperRise + 0.15f;
            var upper = Zone(zones, "PH_Cam_UpperStairs", CameraZone.Kind.Fixed,
                new Vector3((ux0 - 0.5f + ux1 + 1f) * 0.5f, (upY0 + upY1) * 0.5f, (UpperZ0 - 0.5f + PierFace) * 0.5f),
                new Vector3(ux1 + 1f - (ux0 - 0.5f), upY1 - upY0, PierFace - (UpperZ0 - 0.5f)), 1f);
            upper.eyeRelativeToPlayer = false;
            upper.eyeStart = upper.eyeEnd = new Vector3((ux0 + ux1) * 0.5f, LedgeTop + 6.5f, BlockFront - 11f);
            upper.lookStart = upper.lookEnd = new Vector3(0f, 1.2f, 0f);
            upper.fovStart = upper.fovEnd = 45f;

        }

        static CameraZone Zone(Transform parent, string name, CameraZone.Kind kind, Vector3 centre, Vector3 size, float blendTime)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = centre;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var zone = go.AddComponent<CameraZone>();
            zone.kind = kind;
            zone.blendTime = blendTime;
            return zone;
        }

        /// <summary>
        /// Every lamp, headlight and searchlight in the level looks like the guard flashlights: the real
        /// light isn't drawn, and its pool is a crisp flat overlay showing exactly where it makes you Lit
        /// or Dim (LightFootprintMesh). Guard flashlights already work this way.
        /// </summary>
        static void StarkLights()
        {
            var group = new GameObject("PH_LightFootprints").transform; // world-space meshes, at the origin
            foreach (var sl in Object.FindObjectsByType<StealthLight>(FindObjectsSortMode.None))
            {
                if (sl.GetComponentInParent<GuardBrain>() != null) continue;
                var light = sl.GetComponent<Light>();
                if (light == null || light.type != LightType.Spot) continue;
                light.cullingMask = 0;
                light.renderingLayerMask = 0;
                light.shadows = LightShadows.None;
                var fp = new GameObject("PH_Footprint_" + sl.name);
                fp.transform.SetParent(group, false);
                fp.AddComponent<MeshFilter>();
                fp.AddComponent<MeshRenderer>().sharedMaterial = G.coneMat;
                fp.AddComponent<LightFootprintMesh>().source = sl;
            }
        }

        /// <summary>The goal: the gatehouse door. The level carries on into the chamber later.</summary>
        static void BuildGoal()
        {
            // The chamber wall top north of the deck (the way on to the rest of the ship lock).
            var goal = new GameObject("PH_WallTopGoal");
            goal.transform.position = new Vector3(WallTopX1 * 0.5f, DeckTop + 1.5f, 49.5f);
            var box = goal.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(WallTopX1 - 0.6f, 3f, 3f);
            goal.AddComponent<SandboxGoal>().objective = "Reach the chamber wall top, north of the gatehouse";

            var strip = G.Visual(PrimitiveType.Cube, goal.transform, "PH_GoalMarker",
                new Vector3(0f, -1.48f, 0f), new Vector3(WallTopX1 - 1f, 0.02f, 2.6f), G.noseMat);
            strip.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
