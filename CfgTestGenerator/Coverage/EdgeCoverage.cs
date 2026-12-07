using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Tracing;

namespace CfgTestGenerator.Coverage;

/// <summary>Liczba pokrytych krawędzi i wszystkich krawędzi grafu.</summary>
/// <param name="CoveredEdges">Liczba różnych krawędzi odwiedzonych w podanych przebiegach.</param>
/// <param name="TotalEdges">Liczba różnych krawędzi w grafie.</param>
internal sealed record EdgeCoverage(int CoveredEdges, int TotalEdges)
{
    /// <summary>Zlicza różne krawędzie grafu odwiedzone w podanych przebiegach.</summary>
    public static EdgeCoverage Measure(ControlFlowGraph graph, IEnumerable<ControlFlowTrace> traces)
    {
        var uncoveredEdges = graph.Edges.ToHashSet();
        var totalEdges = uncoveredEdges.Count;
        foreach (var trace in traces)
        {
            uncoveredEdges.ExceptWith(trace.Edges);
        }

        return new EdgeCoverage(totalEdges - uncoveredEdges.Count, totalEdges);
    }
}
