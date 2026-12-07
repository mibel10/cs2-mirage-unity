using System;
using System.Collections.Generic;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using UnityEngine;

namespace CS2Prototype.AI
{
    /// <summary>Small A* over authored routes. Geometry checks are shared and bounded, not a per-frame scene scan.</summary>
    public sealed class BotNavigationGraph
    {
        private static Transform[] cachedWaypoints;
        private static BotNavigationGraph cachedGraph;
        private static readonly RaycastHit[] Hits = new RaycastHit[96];
        private readonly Vector3[] points;
        private readonly float[,] checkedAt;
        private readonly bool[,] clear;

        public static BotNavigationGraph For(Transform[] waypoints)
        {
            if (waypoints == null || waypoints.Length == 0) return null;
            if (ReferenceEquals(cachedWaypoints, waypoints)) return cachedGraph;
            cachedWaypoints = waypoints;
            var positions = new List<Vector3>(Mathf.Min(waypoints.Length, 64));
            foreach (Transform waypoint in waypoints)
                if (waypoint != null && positions.Count < 64) positions.Add(waypoint.position);
            return cachedGraph = new BotNavigationGraph(positions.ToArray());
        }

        private BotNavigationGraph(Vector3[] positions)
        {
            points = positions;
            checkedAt = new float[points.Length, points.Length];
            clear = new bool[points.Length, points.Length];
            for (int i=0;i<points.Length;i++)
                for(int j=0;j<points.Length;j++) checkedAt[i,j]=float.NegativeInfinity;
        }

        public bool Plan(Vector3 from, Vector3 target, List<Vector3> route, Func<Vector3,float> pressure)
        {
            route.Clear();
            int start = NearestVisible(from), end = NearestVisible(target);
            if (start < 0 || end < 0) return false;
            var indices = new List<int>(points.Length);
            if (!FindPath(points, start, end, EdgeOpen, i => Mathf.Max(0, pressure?.Invoke(points[i]) ?? 0), indices)) return false;
            foreach(int i in indices) route.Add(points[i]);
            if (Walkable(points[end], target)) route.Add(target);
            return route.Count > 0;
        }

        private int NearestVisible(Vector3 from)
        {
            int best = -1; float distance = float.PositiveInfinity;
            for(int i=0;i<points.Length;i++)
            {
                float d=(points[i]-from).sqrMagnitude;
                if(d>=distance || !Walkable(from,points[i]))continue;
                distance=d;best=i;
            }
            return best;
        }

        private bool EdgeOpen(int a,int b)
        {
            Vector3 delta=points[a]-points[b];
            if(delta.sqrMagnitude>26f*26f)return false;
            if(Time.time-checkedAt[a,b]>.85f)
            {
                checkedAt[a,b]=checkedAt[b,a]=Time.time;
                clear[a,b]=clear[b,a]=Walkable(points[a],points[b]);
            }
            return clear[a,b];
        }

        public static bool FindPath(Vector3[] nodes,int start,int end,Func<int,int,bool> connects,
            Func<int,float> penalty,List<int> result)
        {
            result.Clear();
            if(nodes==null || start<0 || end<0 || start>=nodes.Length || end>=nodes.Length)return false;
            int count=nodes.Length;
            var cost=new float[count];var parent=new int[count];var closed=new bool[count];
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

        public static bool Walkable(Vector3 from,Vector3 to)
        {
            Vector3 delta=to-from;
            float horizontal=new Vector2(delta.x,delta.z).magnitude;
            if(Mathf.Abs(delta.y)>.55f+horizontal*.62f)return false; // No vertical floor hopping.
            if(!WorldClear(from+Vector3.up*1.05f,to+Vector3.up*1.05f,.28f))return false;
            int samples=Mathf.Clamp(Mathf.CeilToInt(horizontal/3f),1,10);
            for(int i=1;i<=samples;i++)
            {
                Vector3 p=Vector3.Lerp(from,to,i/(float)samples);
                int found=Physics.RaycastNonAlloc(p+Vector3.up*.65f,Vector3.down,Hits,1.6f,~0,QueryTriggerInteraction.Ignore);
                if(found==Hits.Length)return false;
                bool support=false;
                for(int h=0;h<found;h++)
                    if(IsWorld(Hits[h].collider)&&Hits[h].normal.y>.55f){support=true;break;}
                if(!support)return false;
            }
            return true;
        }

        public static bool WorldClear(Vector3 from,Vector3 to,float radius=0)
        {
            Vector3 ray=to-from;
            if(ray.sqrMagnitude<.001f)return true;
            int count=radius>0 ? Physics.SphereCastNonAlloc(from,radius,ray.normalized,Hits,Mathf.Max(0,ray.magnitude-.1f),~0,QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(from,ray.normalized,Hits,Mathf.Max(0,ray.magnitude-.1f),~0,QueryTriggerInteraction.Ignore);
            if(count==Hits.Length)return false;
            for(int i=0;i<count;i++)if(IsWorld(Hits[i].collider))return false;
            return true;
        }
        private static bool IsWorld(Collider c)=>c!=null&&!(c is CharacterController)&&
            c.GetComponentInParent<BotAI>()==null&&c.GetComponentInParent<RemotePlayerAvatar>()==null&&
            c.GetComponentInParent<PlayerMovement>()==null;
    }
}
