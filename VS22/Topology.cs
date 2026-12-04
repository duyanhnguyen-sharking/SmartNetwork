namespace SmartNetwork;

public sealed class Topology
{
    private readonly Dictionary<int,List<int>> neighbors = new();
    public Topology(IEnumerable<Edge> edges)
    {
        foreach(var edge in edges){ Add(edge.A,edge.B); Add(edge.B,edge.A); }
    }
    private void Add(int node,int next)
    {
        if(!neighbors.TryGetValue(node,out var adjacent)) neighbors[node]=adjacent=new();
        adjacent.Add(next);
    }
    public HashSet<int> Reach(int root,int excluded=0)
    {
        HashSet<int> seen=[];
        Queue<int> queue=new();
        if(root==excluded)return seen;
        seen.Add(root);queue.Enqueue(root);
        while(queue.TryDequeue(out var node))
        {
            if(!neighbors.TryGetValue(node,out var adjacent))continue;
            foreach(var next in adjacent)
                if(next!=excluded && seen.Add(next))queue.Enqueue(next);
        }
        return seen;
    }
}