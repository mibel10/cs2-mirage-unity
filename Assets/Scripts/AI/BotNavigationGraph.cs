using System;
using System.Collections.Generic;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using UnityEngine;

namespace CS2Prototype.AI
{
    /// <summary>Hard shared work limits; a changed destination never creates another token.</summary>
    public sealed class BotPathBudget
    {
        private readonly int maxPlans, maxGeometry;
        private int frame = int.MinValue;
        public int PlansUsed { get; private set; }
        public int GeometryUsed { get; private set; }
        public BotPathBudget(int plans, int geometry) { maxPlans = Mathf.Max(0, plans); maxGeometry = Mathf.Max(0, geometry); }
        private void BeginFrame(int value)
        {
            if (value == frame) return;
            frame = value; PlansUsed = GeometryUsed = 0;
        }
        public bool TryPlan(int value)
        {
            BeginFrame(value);
            if (PlansUsed >= maxPlans) return false;
            PlansUsed++; return true;
        }
        public bool TryGeometry(int value)
        {
            BeginFrame(value);
            if (GeometryUsed >= maxGeometry) return false;
            GeometryUsed++; return true;
        }
    }

    /// <summary>Small A* over authored routes. Geometry checks are shared and bounded, not a per-frame scene scan.</summary>
    public sealed class BotNavigationGraph
    {
        private static Transform[] cachedWaypoints;
        private static BotNavigationGraph cachedGraph;
        private static readonly RaycastHit[] Hits = new RaycastHit[96];
        public const int MaxNodes = 64, MaxPlansPerFrame = 2, MaxGeometryPerFrame = 64, MaxGeometryPerPlan = 48;
        private static readonly BotPathBudget FrameBudget = new BotPathBudget(MaxPlansPerFrame, MaxGeometryPerFrame);
        private readonly Vector3[] points;
        private readonly float[,] checkedAt;
        private readonly bool[,] clear;
        private readonly List<int> pathIndices = new List<int>(MaxNodes);
        private readonly float[] costs, penalties;
        private readonly int[] parents, nearestCandidates = new int[8];
        private readonly bool[] closed;
        private bool bounded;
        public bool LastPlanDeferred { get; private set; }
        public int LastGeometryChecks { get; private set; }

        public static BotNavigationGraph For(Transform[] waypoints)
        {
            if (waypoints == null || waypoints.Length == 0) return null;
            if (ReferenceEquals(cachedWaypoints, waypoints)) return cachedGraph;
            cachedWaypoints = waypoints;
            var positions = new List<Vector3>(Mathf.Min(waypoints.Length, MaxNodes));
            for (int i = 0; i < Mathf.Min(waypoints.Length, MaxNodes); i++)
                if (waypoints[i] != null && BotTeamRules.Finite(waypoints[i].position)) positions.Add(waypoints[i].position);
            return cachedGraph = new BotNavigationGraph(positions.ToArray());
        }

        private BotNavigationGraph(Vector3[] positions)
        {
            points = positions;
            checkedAt = new float[points.Length, points.Length];
            clear = new bool[points.Length, points.Length];
            costs = new float[points.Length]; penalties = new float[points.Length];
            parents = new int[points.Length]; closed = new bool[points.Length];
            for (int i=0;i<points.Length;i++)
                for(int j=0;j<points.Length;j++) checkedAt[i,j]=float.NegativeInfinity;
        }

        public bool Plan(Vector3 from, Vector3 target, List<Vector3> route, Func<Vector3,float> pressure)
            => PlanInternal(from, target, route, pressure, false, 0);

        public bool PlanForAgent(Vector3 from, Vector3 target, List<Vector3> route, Func<Vector3,float> pressure, int lane)
            => PlanInternal(from, target, route, pressure, true, lane);

        private bool PlanInternal(Vector3 from, Vector3 target, List<Vector3> route, Func<Vector3,float> pressure, bool limit, int lane)
        {
            if (route == null) return false;
            route.Clear();
            LastPlanDeferred = false; LastGeometryChecks = 0; bounded = limit;
            if (!BotTeamRules.Finite(from) || !BotTeamRules.Finite(target)) return false;
            if (limit && !FrameBudget.TryPlan(Time.frameCount)) { LastPlanDeferred = true; return false; }
            int start = NearestVisible(from), end = NearestVisible(target);
            if (start < 0 || end < 0) return false;
            Vector3 side = Vector3.Cross(Vector3.up, (target - from).normalized);
            for (int i = 0; i < points.Length; i++)
            {
                float value = pressure?.Invoke(points[i]) ?? 0;
                penalties[i] = BotTeamRules.Finite(value) ? Mathf.Max(0, value) : float.PositiveInfinity;
                if (limit) penalties[i] += Mathf.Abs(Vector3.Dot(points[i] - from, side) - (lane % 3 - 1) * 5f) * .12f;
            }
            if (!Search(points, start, end, EdgeOpen, i => penalties[i], pathIndices, costs, parents, closed)) return false;
            foreach(int i in pathIndices) route.Add(points[i]);
            // NearestVisible already checked this undirected segment. Don't spend physics twice.
            if ((points[end] - target).sqrMagnitude > .01f) route.Add(target);
            return route.Count > 0;
        }

        private int NearestVisible(Vector3 from)
        {
            int count = Mathf.Min(points.Length, nearestCandidates.Length);
            for (int i = 0; i < count; i++) nearestCandidates[i] = -1;
            for (int i = 0; i < points.Length; i++)
            {
                float distance = (points[i] - from).sqrMagnitude;
                for (int j = 0; j < count; j++)
                    if (nearestCandidates[j] < 0 || distance < (points[nearestCandidates[j]] - from).sqrMagnitude)
                    {
                        for (int k = count - 1; k > j; k--) nearestCandidates[k] = nearestCandidates[k - 1];
                        nearestCandidates[j] = i; break;
                    }
            }
            for (int i = 0; i < count; i++)
                if (nearestCandidates[i] >= 0 && CheckWalkable(from, points[nearestCandidates[i]])) return nearestCandidates[i];
            return -1;
        }

        private bool CheckWalkable(Vector3 from, Vector3 to)
        {
            if (!bounded) return Walkable(from, to);
            int checks = LastGeometryChecks;
            bool result = WalkableBounded(from, to, ref checks);
            LastGeometryChecks = checks;
            if (checks >= MaxGeometryPerPlan || FrameBudget.GeometryUsed >= MaxGeometryPerFrame)
                LastPlanDeferred = true;
            return result;
        }

        public static bool TryWalkableForAgent(Vector3 from, Vector3 to, out bool walkable)
        {
            walkable = false;
            int checks = 0;
            walkable = WalkableBounded(from, to, ref checks);
            return checks > 0;
        }

        public static bool TryWorldClearForAgent(Vector3 from, Vector3 to, float radius, out bool clear)
        {
            int checks = 0;
            clear = WorldClearBounded(from, to, radius, ref checks);
            return checks > 0;
        }

        private bool EdgeOpen(int a,int b)
        {
            Vector3 delta=points[a]-points[b];
            if(delta.sqrMagnitude>26f*26f)return false;
            if(Time.time-checkedAt[a,b]>3f)
            {
                bool open = CheckWalkable(points[a], points[b]);
                if (LastPlanDeferred) return false;
                checkedAt[a,b]=checkedAt[b,a]=Time.time;
                clear[a,b]=clear[b,a]=open;
            }
            return clear[a,b];
        }

        public static bool FindPath(Vector3[] nodes,int start,int end,Func<int,int,bool> connects,
            Func<int,float> penalty,List<int> result)
        {
            if (result == null) return false;
            result.Clear();
            if(nodes==null || nodes.Length > MaxNodes || start<0 || end<0 || start>=nodes.Length || end>=nodes.Length || connects == null)return false;
            int count=nodes.Length;
            var cost=new float[count];var parent=new int[count];var closed=new bool[count];
            return Search(nodes, start, end, connects, penalty, result, cost, parent, closed);
        }

        private static bool Search(Vector3[] nodes, int start, int end, Func<int,int,bool> connects,
            Func<int,float> penalty, List<int> result, float[] cost, int[] parent, bool[] closed)
        {
            result.Clear(); int count = nodes.Length;
            for (int i = 0; i < count; i++) { if (!BotTeamRules.Finite(nodes[i])) return false; closed[i] = false; }
            for(int i=0;i<count;i++){cost[i]=float.PositiveInfinity;parent[i]=-1;}
            cost[start]=0;
            for(int step=0;step<count;step++)
            {
                int current=-1;float score=float.PositiveInfinity;
                for(int i=0;i<count;i++)
                {
                    float f=cost[i]+Vector3.Distance(nodes[i],nodes[end]);
                    if(!closed[i]&&f<score){current=i;score=f;}
                }
                if(current<0)return false;
                if(current==end)
                {
                    for(int i=end;i>=0;i=parent[i])result.Add(i);
                    result.Reverse();return true;
                }
                closed[current]=true;
                for(int i=0;i<count;i++)
                {
                    if(i==current||closed[i]||!connects(current,i))continue;
                    float extra=Mathf.Max(0,penalty?.Invoke(i)??0);
                    if(float.IsNaN(extra)||float.IsInfinity(extra))continue;
                    float candidate=cost[current]+Vector3.Distance(nodes[current],nodes[i])+extra;
                    if(candidate>=cost[i])continue;
                    cost[i]=candidate;parent[i]=current;
                }
            }
            return false;
        }

        // Closest upward-facing world hit is the support; a low obstacle top must not pass as the floor.
        private static bool HasExpectedSupport(Vector3 p,int found)
        {
            float nearest=float.PositiveInfinity,supportY=0f; bool has=false;
            for(int h=0;h<found;h++)
            {
                RaycastHit hit=Hits[h];
                if(!IsWorld(hit.collider)||hit.normal.y<=.55f||hit.distance>=nearest)continue;
                nearest=hit.distance; supportY=hit.point.y; has=true;
            }
            return has&&Mathf.Abs(supportY-p.y)<=.35f;
        }

        public static bool Walkable(Vector3 from,Vector3 to)
        {
            if (!BotTeamRules.Finite(from) || !BotTeamRules.Finite(to)) return false;
            Vector3 delta=to-from;
            float horizontal=new Vector2(delta.x,delta.z).magnitude;
            if(Mathf.Abs(delta.y)>.55f+horizontal*.62f)return false;
            if(!WorldClear(from+Vector3.up*1.05f,to+Vector3.up*1.05f,.28f))return false;
            int samples=Mathf.Clamp(Mathf.CeilToInt(horizontal/3f),1,10);
            for(int i=1;i<=samples;i++)
            {
                Vector3 p=Vector3.Lerp(from,to,i/(float)samples);
                int found=Physics.RaycastNonAlloc(p+Vector3.up*.65f,Vector3.down,Hits,1.6f,~0,QueryTriggerInteraction.Ignore);
                if(found==Hits.Length)return false;
                if(!HasExpectedSupport(p,found))return false;
            }
            return true;
        }

        private static bool WalkableBounded(Vector3 from, Vector3 to, ref int checks)
        {
            if (!BotTeamRules.Finite(from) || !BotTeamRules.Finite(to)) return false;
            Vector3 delta=to-from;
            float horizontal=new Vector2(delta.x,delta.z).magnitude;
            if(Mathf.Abs(delta.y)>.55f+horizontal*.62f)return false; // No vertical floor hopping.
            if(!ConsumeGeometry(ref checks))return false;
            if(!WorldClearRaw(from+Vector3.up*1.05f,to+Vector3.up*1.05f,.28f))return false;
            int samples=Mathf.Clamp(Mathf.CeilToInt(horizontal/3f),1,10);
            for(int i=1;i<=samples;i++)
            {
                if(!ConsumeGeometry(ref checks))return false;
                Vector3 p=Vector3.Lerp(from,to,i/(float)samples);
                int found=Physics.RaycastNonAlloc(p+Vector3.up*.65f,Vector3.down,Hits,1.6f,~0,QueryTriggerInteraction.Ignore);
                if(found==Hits.Length)return false;
                if(!HasExpectedSupport(p,found))return false;
            }
            return true;
        }

        private static bool ConsumeGeometry(ref int checks)
        {
            if (checks >= MaxGeometryPerPlan || !FrameBudget.TryGeometry(Time.frameCount)) return false;
            checks++; return true;
        }

        private static bool WorldClearBounded(Vector3 from, Vector3 to, float radius, ref int checks)
        {
            if (!BotTeamRules.Finite(from) || !BotTeamRules.Finite(to) || !BotTeamRules.Finite(radius) || radius < 0)
                return false;
            Vector3 ray = to - from;
            if (ray.sqrMagnitude < .001f) return true;
            if (!ConsumeGeometry(ref checks)) return false;
            return WorldClearRaw(from, to, radius);
        }

        private static bool WorldClearRaw(Vector3 from, Vector3 to, float radius)
        {
            if (!BotTeamRules.Finite(from) || !BotTeamRules.Finite(to) || !BotTeamRules.Finite(radius) || radius < 0)
                return false;
            Vector3 ray = to - from;
            if (ray.sqrMagnitude < .001f) return true;
            int count = radius > 0
                ? Physics.SphereCastNonAlloc(from, radius, ray.normalized, Hits, Mathf.Max(0, ray.magnitude - .1f), ~0, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(from, ray.normalized, Hits, Mathf.Max(0, ray.magnitude - .1f), ~0, QueryTriggerInteraction.Ignore);
            if (count == Hits.Length) return false;
            for (int i = 0; i < count; i++) if (IsWorld(Hits[i].collider)) return false;
            return true;
        }

        public static bool WorldClear(Vector3 from,Vector3 to,float radius=0)
        {
            return WorldClearRaw(from, to, radius);
        }
        private static bool IsWorld(Collider c)=>c!=null&&!(c is CharacterController)&&
            c.GetComponentInParent<BotAI>()==null&&c.GetComponentInParent<RemotePlayerAvatar>()==null&&
            c.GetComponentInParent<PlayerMovement>()==null;
    }
}
