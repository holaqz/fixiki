using System.Collections.Generic;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Grounded multi-floor waypoint graph inside the Giant PC case.
    /// Keeps Floor 1 (Main Floor / Motherboard / PSU Room) and Floor 2 (GPU Balcony) strictly disconnected
    /// so ground-bound saboteur micro-bots never fly vertically or clip through walls/doors.
    /// </summary>
    public class VRSaboteurWaypointGraph : MonoBehaviour
    {
        public struct GraphNode
        {
            public int id;
            public Vector3 position;
            public int floorIndex; // 0 = Main floor / PSU, 1 = GPU Balcony
            public bool requiresNorth;
            public bool requiresPsu;
            public bool isPsuRoom;
            public List<int> neighbors;
        }

        private readonly List<GraphNode> _nodes = new List<GraphNode>();
        private readonly RaycastHit[] _groundHits = new RaycastHit[16];
        private int _walkableMask;
        private bool _built;

        // Safe interior bounds verified against SampleScene.unity colliders
        private const float MainMinX = -19.2f, MainMaxX = 20.0f;
        private const float MainMinZ = -24.2f, MainMaxZ = 22.8f;
        private const float PsuMinX = -19.8f, PsuMaxX = -7.6f;
        private const float PsuMinZ = -37.2f, PsuMaxZ = -26.5f;
        // GPU_Balcony_Walkway world bounds: X[-19.875, +8.625], Z[-6.375, -0.875], Y=9.8875
        private const float BalconyMinX = -18.2f, BalconyMaxX = 7.8f;
        private const float BalconyMinZ = -5.8f, BalconyMaxZ = -1.4f;

        public int WalkableMask
        {
            get
            {
                if (_walkableMask == 0)
                {
                    _walkableMask = ~((1 << LayerMask.NameToLayer("Ignore Raycast")) | (1 << LayerMask.NameToLayer("UI")));
                }
                return _walkableMask;
            }
        }

        public bool IsBuilt => _built;
        public int NodeCount => _nodes.Count;

        public void BuildGraph()
        {
            _nodes.Clear();
            int mask = WalkableMask;

            // --- FLOOR 0: SOUTH ZONE (always open; strictly clear of ICs, Expansion, Storage, Southbridge & Supply Capsule) ---
            int sW0 = AddNode(new Vector3(-18.6f, 0.05f, -24.2f), 0, false, false, false, mask);
            int sW1 = AddNode(new Vector3(-18.6f, 0.05f, -19.5f), 0, false, false, false, mask);
            int sW2 = AddNode(new Vector3(-18.6f, 0.05f, -12.0f), 0, false, false, false, mask);
            int wMid = AddNode(new Vector3(-18.6f, 0.05f, -2.0f), 0, false, false, false, mask);
            int sS0 = AddNode(new Vector3(-12.5f, 0.05f, -24.2f), 0, false, false, false, mask);
            int sSMid = AddNode(new Vector3(-1.2f, 0.05f, -24.2f), 0, false, false, false, mask);
            int sC1 = AddNode(new Vector3(-1.2f, 0.05f, -21.0f), 0, false, false, false, mask);
            int sC2 = AddNode(new Vector3(1.8f, 0.05f, -21.5f), 0, false, false, false, mask);
            int sS1 = AddNode(new Vector3(2.8f, 0.05f, -24.2f), 0, false, false, false, mask);
            int sS2 = AddNode(new Vector3(18.5f, 0.05f, -24.2f), 0, false, false, false, mask);
            int sE1 = AddNode(new Vector3(18.5f, 0.05f, -17.5f), 0, false, false, false, mask);
            int sE2 = AddNode(new Vector3(18.5f, 0.05f, -13.2f), 0, false, false, false, mask);

            Connect(sW0, sW1);
            Connect(sW0, sS0);
            Connect(sW1, sW2);
            Connect(sW2, wMid);
            Connect(sSMid, sC1);
            Connect(sSMid, sS1);
            Connect(sC1, sC2);
            Connect(sC2, sS1);
            Connect(sS1, sS2);
            Connect(sS2, sE1);
            Connect(sE1, sE2);

            // --- FLOOR 0: PSU DOOR BRIDGE + PSU ROOM (requires PSU door open) ---
            int psuOutside = AddNode(new Vector3(-9.5f, 0.05f, -24.2f), 0, false, false, false, mask);
            int psuDoor = AddNode(new Vector3(-9.5f, 0.08f, -26.8f), 0, false, true, true, mask);
            int psuEast1 = AddNode(new Vector3(-9.2f, 0.08f, -30.5f), 0, false, true, true, mask);
            int psuEast2 = AddNode(new Vector3(-9.6f, 0.08f, -34.8f), 0, false, true, true, mask);
            int psuFuse = AddNode(new Vector3(-12.5f, 0.08f, -35.6f), 0, false, true, true, mask);
            int psuWest2 = AddNode(new Vector3(-15.5f, 0.08f, -35.0f), 0, false, true, true, mask);
            int psuNorthW = AddNode(new Vector3(-13.2f, 0.08f, -27.6f), 0, false, true, true, mask);

            Connect(sS0, psuOutside);
            Connect(psuOutside, sSMid);
            Connect(psuOutside, psuDoor);
            Connect(psuDoor, psuEast1);
            Connect(psuDoor, psuNorthW);
            Connect(psuEast1, psuEast2);
            Connect(psuEast2, psuFuse);
            Connect(psuFuse, psuWest2);

            // --- FLOOR 0: UNDER-GPU BRIDGE + NORTH / MOTHERBOARD (requires cobweb barrier cleared) ---
            int nWestGate = AddNode(new Vector3(-18.6f, 0.05f, 2.0f), 0, true, false, false, mask);
            int nGate = AddNode(new Vector3(13.6f, 0.05f, -1.8f), 0, true, false, false, mask);
            int nEast = AddNode(new Vector3(5.2f, 0.05f, 0.6f), 0, true, false, false, mask);
            int nMidE = AddNode(new Vector3(3.8f, 0.05f, 0.6f), 0, true, false, false, mask);
            int nMidGap = AddNode(new Vector3(1.2f, 0.05f, 0.4f), 0, true, false, false, mask);
            int nNbS = AddNode(new Vector3(-2.5f, 0.05f, 0.4f), 0, true, false, false, mask);
            int nNbW = AddNode(new Vector3(-7.2f, 0.05f, 0.4f), 0, true, false, false, mask);
            int nMidW = AddNode(new Vector3(-7.2f, 0.05f, 2.2f), 0, true, false, false, mask);
            int nCap = AddNode(new Vector3(-9.8f, 0.05f, 2.2f), 0, true, false, false, mask);
            int nCable = AddNode(new Vector3(-12.8f, 0.05f, 0.9f), 0, true, false, false, mask);
            int nSpare = AddNode(new Vector3(-15.5f, 0.05f, 5.2f), 0, true, false, false, mask);
            int nNorthW = AddNode(new Vector3(-15.5f, 0.05f, 12.8f), 0, true, false, false, mask);
            int nNorthC = AddNode(new Vector3(3.6f, 0.05f, 12.8f), 0, true, false, false, mask);
            int nNorthC2 = AddNode(new Vector3(5.2f, 0.05f, 12.8f), 0, true, false, false, mask);

            Connect(wMid, nWestGate);
            Connect(nWestGate, nCable);
            Connect(nGate, nEast);
            Connect(nEast, nMidE);
            Connect(nMidE, nMidGap);
            Connect(nMidE, nNorthC);
            Connect(nEast, nNorthC2);
            Connect(nNorthC, nNorthC2);
            Connect(nMidW, nCap);
            Connect(nCap, nCable);
            Connect(nCable, nSpare);
            Connect(nSpare, nNorthW);
            Connect(nMidGap, nNbS);
            Connect(nNbS, nNbW);
            Connect(nNbW, nMidW);

            // --- FLOOR 1: GPU BALCONY (strictly inside GPU_Balcony_Walkway X[-19.875..+8.625], Z[-6.375..-0.875]) ---
            int b1 = AddNode(new Vector3(3.8f, 9.89f, -3.8f), 1, false, false, false, mask);
            int b2 = AddNode(new Vector3(7.2f, 9.89f, -3.8f), 1, false, false, false, mask);
            int b3 = AddNode(new Vector3(7.2f, 9.89f, -2.4f), 1, false, false, false, mask);
            int b4 = AddNode(new Vector3(3.8f, 9.89f, -2.4f), 1, false, false, false, mask);
            Connect(b1, b2);
            Connect(b2, b3);
            Connect(b3, b4);
            Connect(b4, b1);

            _built = true;
        }

        private int AddNode(Vector3 rawPos, int floorIndex, bool reqNorth, bool reqPsu, bool isPsuRoom, int mask)
        {
            Vector3 pos = rawPos;
            // Sample ground CLOSEST to expected rawPos.y (never snap up onto tall props!)
            if (TrySampleGround(rawPos + Vector3.up * 2.2f, 5.0f, mask, null, out Vector3 ground, rawPos.y, 0.55f))
            {
                pos.y = ground.y;
            }

            int id = _nodes.Count;
            _nodes.Add(new GraphNode
            {
                id = id,
                position = pos,
                floorIndex = floorIndex,
                requiresNorth = reqNorth,
                requiresPsu = reqPsu,
                isPsuRoom = isPsuRoom,
                neighbors = new List<int>()
            });
            return id;
        }

        private void Connect(int a, int b)
        {
            if (a == b || a < 0 || b < 0 || a >= _nodes.Count || b >= _nodes.Count) return;
            if (!_nodes[a].neighbors.Contains(b)) _nodes[a].neighbors.Add(b);
            if (!_nodes[b].neighbors.Contains(a)) _nodes[b].neighbors.Add(a);
        }

        public bool IsNodeAllowed(in GraphNode n, int floorIndex, bool allowNorth, bool allowPsu)
        {
            if (n.floorIndex != floorIndex) return false;
            if (n.requiresNorth && !allowNorth) return false;
            if (n.requiresPsu && !allowPsu) return false;
            return true;
        }

        public bool IsPositionInPsuRoom(Vector3 p)
        {
            // PSU_Wall_N sits at Z=-25.6; keep strict interior margin so outside door isn't treated as inside
            return p.x >= PsuMinX - 0.6f && p.x <= PsuMaxX + 0.6f &&
                   p.z >= PsuMinZ - 0.6f && p.z <= -25.8f &&
                   p.y < 4.0f;
        }

        public bool IsGoalReachable(Vector3 start, Vector3 goal, int floorIndex, bool allowNorth, bool allowPsu)
        {
            if (!_built) BuildGraph();
            int startId = FindNearestNode(start, floorIndex, allowNorth, allowPsu, out float startDist);
            int goalId = FindNearestNode(goal, floorIndex, allowNorth, allowPsu, out float goalDist);
            if (startId < 0 || goalId < 0) return false;
            if (Mathf.Abs(start.y - goal.y) > 2.8f) return false;
            if (goalDist > 6.5f) return false;
            if (startDist > 12.0f) return false;

            return AreConnected(startId, goalId, floorIndex, allowNorth, allowPsu);
        }

        public bool FindPath(Vector3 start, Vector3 goal, int floorIndex, bool allowNorth, bool allowPsu, List<Vector3> outPath)
        {
            outPath.Clear();
            if (!_built) BuildGraph();

            int startId = FindNearestNode(start, floorIndex, allowNorth, allowPsu, out _);
            int goalId = FindNearestNode(goal, floorIndex, allowNorth, allowPsu, out float goalDist);
            if (startId < 0 || goalId < 0 || goalDist > 8.5f) return false;

            int nCount = _nodes.Count;
            float[] dist = new float[nCount];
            int[] prev = new int[nCount];
            bool[] visited = new bool[nCount];

            for (int i = 0; i < nCount; i++)
            {
                dist[i] = float.MaxValue;
                prev[i] = -1;
            }
            dist[startId] = 0f;

            for (int iter = 0; iter < nCount; iter++)
            {
                int u = -1;
                float best = float.MaxValue;
                for (int i = 0; i < nCount; i++)
                {
                    if (!visited[i] && dist[i] < best)
                    {
                        best = dist[i];
                        u = i;
                    }
                }
                if (u < 0 || u == goalId) break;
                visited[u] = true;

                GraphNode nodeU = _nodes[u];
                for (int e = 0; e < nodeU.neighbors.Count; e++)
                {
                    int v = nodeU.neighbors[e];
                    GraphNode nodeV = _nodes[v];
                    if (!IsNodeAllowed(nodeV, floorIndex, allowNorth, allowPsu)) continue;
                    float dy = Mathf.Abs(nodeU.position.y - nodeV.position.y);
                    if (dy > 2.5f) continue;

                    float alt = dist[u] + Vector3.Distance(nodeU.position, nodeV.position) + dy * 10f;
                    if (alt < dist[v])
                    {
                        dist[v] = alt;
                        prev[v] = u;
                    }
                }
            }

            if (prev[goalId] < 0 && startId != goalId) return false;

            var rev = new List<Vector3>();
            int cur = goalId;
            int guard = 0;
            while (cur >= 0 && guard++ < nCount + 2)
            {
                rev.Add(_nodes[cur].position);
                if (cur == startId) break;
                cur = prev[cur];
            }
            rev.Reverse();
            outPath.AddRange(rev);

            // Replace/append exact grounded goal point if safe
            Vector3 finalGoal = goal;
            if (TrySampleGround(goal + Vector3.up * 1.6f, 3.6f, WalkableMask, null, out Vector3 gHit, start.y, 0.9f))
            {
                finalGoal.y = gHit.y;
            }
            if (outPath.Count == 0 || Vector3.Distance(outPath[outPath.Count - 1], finalGoal) > 0.4f)
            {
                outPath.Add(finalGoal);
            }
            return true;
        }

        public Vector3 GetRandomPatrolPoint(int floorIndex, bool allowNorth, bool allowPsu, Vector3 avoidPos, float minDist)
        {
            if (!_built) BuildGraph();
            var candidates = new List<Vector3>();
            for (int i = 0; i < _nodes.Count; i++)
            {
                GraphNode n = _nodes[i];
                if (!IsNodeAllowed(n, floorIndex, allowNorth, allowPsu)) continue;
                if (Vector3.Distance(n.position, avoidPos) >= minDist)
                {
                    candidates.Add(n.position);
                }
            }
            if (candidates.Count == 0)
            {
                for (int i = 0; i < _nodes.Count; i++)
                {
                    if (IsNodeAllowed(_nodes[i], floorIndex, allowNorth, allowPsu))
                    {
                        candidates.Add(_nodes[i].position);
                    }
                }
            }
            return candidates.Count > 0 ? candidates[Random.Range(0, candidates.Count)] : avoidPos;
        }

        public Vector3 SampleSpawnPoint(int floorIndex, bool allowNorth, bool allowPsu, Vector3 avoidPlayerPos, float minPlayerDist)
        {
            return GetRandomPatrolPoint(floorIndex, allowNorth, allowPsu, avoidPlayerPos, minPlayerDist);
        }

        /// <summary>
        /// Samples a grounded, wall-free drop position strictly within [minDist, maxDist] (capped <= 14.2m)
        /// inside the bot's current room/zone so stolen items never clip out-of-bounds or into locked rooms.
        /// </summary>
        public Vector3 SampleSafeDropPoint(Vector3 origin, float minDist, float maxDist, int floorIndex, bool inPsuRoom, bool allowNorth, Transform ignoreRoot = null)
        {
            float clampedMax = Mathf.Min(maxDist, 14.2f);
            float clampedMin = Mathf.Min(minDist, clampedMax * 0.6f);
            int mask = WalkableMask;

            for (int attempt = 0; attempt < 20; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float r = Random.Range(clampedMin, clampedMax);
                Vector3 candidate = origin + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);

                if (floorIndex == 1)
                {
                    candidate.x = Mathf.Clamp(candidate.x, BalconyMinX, BalconyMaxX);
                    candidate.z = Mathf.Clamp(candidate.z, BalconyMinZ, BalconyMaxZ);
                }
                else if (inPsuRoom)
                {
                    candidate.x = Mathf.Clamp(candidate.x, PsuMinX, PsuMaxX);
                    candidate.z = Mathf.Clamp(candidate.z, PsuMinZ, PsuMaxZ);
                }
                else
                {
                    candidate.x = Mathf.Clamp(candidate.x, MainMinX, MainMaxX);
                    float maxZ = allowNorth ? MainMaxZ : -6.2f;
                    candidate.z = Mathf.Clamp(candidate.z, MainMinZ, maxZ);
                    // Avoid accidentally landing in PSU room footprint when outside
                    if (candidate.z < -25.0f) candidate.z = -23.0f;
                }

                if (Vector3.Distance(origin, candidate) > 13.5f) continue;

                // Ensure valid walkable ground closest to origin.y (avoid tall prop roofs)
                if (!TrySampleGround(candidate + Vector3.up * 1.8f, 4.2f, mask, ignoreRoot, out Vector3 ground, origin.y, 0.75f))
                {
                    continue;
                }

                // Prevent dropping across a solid wall
                Vector3 rayFrom = origin + Vector3.up * 0.45f;
                Vector3 rayTo = ground + Vector3.up * 0.45f;
                if (Physics.Linecast(rayFrom, rayTo, out RaycastHit wallHit, mask, QueryTriggerInteraction.Ignore))
                {
                    if (!IsIgnoredWalkCollider(wallHit.transform) && wallHit.normal.y < 0.55f)
                    {
                        continue;
                    }
                }

                // Avoid spawning inside walls
                Vector3 probeCenter = ground + Vector3.up * 0.45f;
                if (Physics.CheckSphere(probeCenter, 0.32f, mask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                return ground;
            }

            // Guaranteed safe fallback directly near origin
            if (TrySampleGround(origin + Vector3.up * 1.2f, 3.2f, mask, ignoreRoot, out Vector3 fallbackGround, origin.y, 0.75f))
            {
                return fallbackGround;
            }
            return origin;
        }

        public bool TrySampleGround(Vector3 castOrigin, float castDistance, int mask, Transform ignoreRoot, out Vector3 groundPoint)
        {
            return TrySampleGround(castOrigin, castDistance, mask, ignoreRoot, out groundPoint, castOrigin.y - castDistance * 0.5f, castDistance);
        }

        public bool TrySampleGround(Vector3 castOrigin, float castDistance, int mask, Transform ignoreRoot, out Vector3 groundPoint, float expectedY, float maxDeltaY)
        {
            groundPoint = Vector3.zero;
            int count = Physics.RaycastNonAlloc(castOrigin, Vector3.down, _groundHits, castDistance, mask, QueryTriggerInteraction.Ignore);
            float bestDelta = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                var hit = _groundHits[i];
                if (hit.collider == null) continue;
                Transform tr = hit.transform;
                if (ignoreRoot != null && (tr == ignoreRoot || tr.IsChildOf(ignoreRoot))) continue;
                if (IsIgnoredWalkCollider(tr)) continue;
                if (hit.normal.y < 0.55f) continue;

                float delta = Mathf.Abs(hit.point.y - expectedY);
                if (delta > maxDeltaY) continue;
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    groundPoint = hit.point;
                    found = true;
                }
            }

            return found;
        }

        private static readonly Dictionary<int, bool> _ignoredColliderCache = new Dictionary<int, bool>(256);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache()
        {
            _ignoredColliderCache.Clear();
        }

        public static bool IsIgnoredWalkCollider(Transform tr)
        {
            if (tr == null) return true;
            int id = tr.GetInstanceID();
            if (_ignoredColliderCache.TryGetValue(id, out bool cached))
            {
                return cached;
            }
            bool ignored =
                tr.GetComponentInParent<BNG.BNGPlayerController>() != null ||
                tr.GetComponentInParent<BNG.Grabbable>() != null ||
                tr.GetComponentInParent<VRSaboteurBot>() != null ||
                tr.GetComponentInParent<VRGrappleAnchor>() != null ||
                tr.GetComponentInParent<DustPile>() != null;
            if (_ignoredColliderCache.Count > 1024) _ignoredColliderCache.Clear();
            _ignoredColliderCache[id] = ignored;
            return ignored;
        }

        private bool HasClearWalkLine(Vector3 a, Vector3 b, int mask)
        {
            Vector3 from = a + Vector3.up * 0.38f;
            Vector3 to = b + Vector3.up * 0.38f;
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist < 0.05f) return true;
            if (Physics.Linecast(from, to, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore))
            {
                if (IsIgnoredWalkCollider(hit.transform)) return true;
                if (hit.normal.y >= 0.55f) return true;
                return false;
            }
            return true;
        }

        private int FindNearestNode(Vector3 pos, int floorIndex, bool allowNorth, bool allowPsu, out float bestHorizDist)
        {
            int bestVisibleId = -1;
            float bestVisibleScore = float.MaxValue;
            float bestVisibleHoriz = float.MaxValue;

            int bestAnyId = -1;
            float bestAnyScore = float.MaxValue;
            float bestAnyHoriz = float.MaxValue;

            int mask = WalkableMask;

            for (int i = 0; i < _nodes.Count; i++)
            {
                GraphNode n = _nodes[i];
                if (!IsNodeAllowed(n, floorIndex, allowNorth, allowPsu)) continue;

                float dx = n.position.x - pos.x;
                float dz = n.position.z - pos.z;
                float dy = n.position.y - pos.y;
                float horizSq = dx * dx + dz * dz;
                // Strict vertical penalty prevents attaching to another floor
                float score = horizSq + dy * dy * 28f;

                if (score < bestAnyScore)
                {
                    bestAnyScore = score;
                    bestAnyId = i;
                    bestAnyHoriz = Mathf.Sqrt(horizSq);
                }

                // Prefer a waypoint with unobstructed line-of-sight so bots never attach across solid walls/PCIe slots
                if (score < bestVisibleScore && Mathf.Abs(dy) <= 1.2f && HasClearWalkLine(pos, n.position, mask))
                {
                    bestVisibleScore = score;
                    bestVisibleId = i;
                    bestVisibleHoriz = Mathf.Sqrt(horizSq);
                }
            }

            if (bestVisibleId >= 0)
            {
                bestHorizDist = bestVisibleHoriz;
                return bestVisibleId;
            }

            bestHorizDist = bestAnyHoriz;
            return bestAnyId;
        }

        private bool AreConnected(int startId, int goalId, int floorIndex, bool allowNorth, bool allowPsu)
        {
            if (startId == goalId) return true;
            var visited = new bool[_nodes.Count];
            var queue = new Queue<int>();
            visited[startId] = true;
            queue.Enqueue(startId);

            while (queue.Count > 0)
            {
                int u = queue.Dequeue();
                GraphNode nu = _nodes[u];
                for (int i = 0; i < nu.neighbors.Count; i++)
                {
                    int v = nu.neighbors[i];
                    if (visited[v]) continue;
                    if (!IsNodeAllowed(_nodes[v], floorIndex, allowNorth, allowPsu)) continue;
                    if (Mathf.Abs(nu.position.y - _nodes[v].position.y) > 2.5f) continue;
                    if (v == goalId) return true;
                    visited[v] = true;
                    queue.Enqueue(v);
                }
            }
            return false;
        }
    }
}
