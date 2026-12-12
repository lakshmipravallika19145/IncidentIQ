namespace IncidentIQ.Monitoring;

public static class DependencyGraph
{
    /// <summary>Would making <paramref name="serviceId"/> depend on <paramref name="newDependsOn"/> create a cycle?</summary>
    public static bool WouldCreateCycle(IEnumerable<(Guid Service, Guid DependsOn)> existing, Guid serviceId, IEnumerable<Guid> newDependsOn)
    {
        var adjacency = existing.Where(e => e.Service != serviceId)
            .GroupBy(e => e.Service)
            .ToDictionary(g => g.Key, g => g.Select(x => x.DependsOn).ToList());

        foreach (var dep in newDependsOn)
        {
            if (dep == serviceId) return true;
            var seen = new HashSet<Guid>();
            var stack = new Stack<Guid>();
            stack.Push(dep);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                if (node == serviceId) return true;
                if (!seen.Add(node)) continue;
                if (adjacency.TryGetValue(node, out var next))
                    foreach (var n in next) stack.Push(n);
            }
        }
        return false;
    }

    /// <summary>All nodes reachable from <paramref name="start"/> following From -> To edges (start excluded).</summary>
    public static HashSet<Guid> Reachable(IEnumerable<(Guid From, Guid To)> edges, Guid start)
    {
        var adjacency = edges.GroupBy(e => e.From).ToDictionary(g => g.Key, g => g.Select(x => x.To).ToList());
        var seen = new HashSet<Guid>();
        var queue = new Queue<Guid>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (!adjacency.TryGetValue(node, out var next)) continue;
            foreach (var n in next)
                if (n != start && seen.Add(n)) queue.Enqueue(n);
        }
        return seen;
    }
}
