using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.ControlFlow;

/// <summary>Punkt wejścia do budowy grafu przepływu sterowania metody.</summary>
internal static class ControlFlowGraphBuilder
{
    /// <summary>Buduje graf na podstawie składni metody albo zwraca błąd budowy.</summary>
    public static Result<ControlFlowGraph> Build(MethodDeclarationSyntax method)
    {
        var graph = new GraphConstruction();
        var statements = new StatementFlowBuilder(graph);
        var entryEdges = new List<OpenEdge> { new(GraphConstruction.EntryId, ControlFlowEdgeKind.Next) };

        var bodyResult = statements.BuildBody(method, entryEdges);
        if (bodyResult is Result<List<OpenEdge>>.Failure bodyFailure)
        {
            return bodyFailure.Error;
        }

        return graph.Complete((List<OpenEdge>)bodyResult);
    }
}
