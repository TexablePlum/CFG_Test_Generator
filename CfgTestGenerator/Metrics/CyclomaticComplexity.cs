using CfgTestGenerator.ControlFlow;

namespace CfgTestGenerator.Metrics;

/// <summary>Oblicza złożoność cyklomatyczną McCabe'a dla grafu jednej metody.</summary>
internal static class CyclomaticComplexity
{
    /// <summary>Stosuje wzór <c>E - N + 2</c> do części grafu osiągalnej z wejścia.</summary>
    public static int Measure(ControlFlowGraph graph)
    {
        var entry = graph.Nodes.Single(node => node.Kind == ControlFlowNodeKind.Entry);
        var outgoingEdges = graph.Edges.ToLookup(edge => edge.FromId);
        var visitedNodes = new HashSet<int> { entry.Id };
        var pendingNodes = new Queue<int>();
        pendingNodes.Enqueue(entry.Id);
        var reachableEdgeCount = 0;

        // Przejście z wejścia pomija odłączony Exit w metodzie bez wyjścia.
        while (pendingNodes.TryDequeue(out var nodeId))
        {
            foreach (var edge in outgoingEdges[nodeId])
            {
                reachableEdgeCount++;
                if (visitedNodes.Add(edge.ToId))
                {
                    pendingNodes.Enqueue(edge.ToId);
                }
            }
        }

        return reachableEdgeCount - visitedNodes.Count + 2;
    }
}
