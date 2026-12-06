using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Coverage;

/// <summary>Dobiera argumenty całkowitoliczbowe, które zwiększają pokrycie krawędzi grafu.</summary>
internal static class CoverageInputSelector
{
    public static Result<List<TracedInput>> Select(
        MethodDeclarationSyntax method,
        SemanticModel model,
        ControlFlowGraph graph)
    {
        var uncoveredEdges = graph.Edges.ToHashSet();
        var triedArguments = new HashSet<int>();
        var selectedInputs = new List<TracedInput>();
        TraceArgumentError? limitFailure = null;

        foreach (var argument in GetCandidates(model, graph))
        {
            if (!triedArguments.Add(argument))
            {
                continue;
            }

            var traceResult = ControlFlowTracer.Trace(method, model, graph, argument);
            if (traceResult is Result<ControlFlowTrace>.Failure failure)
            {
                if (failure.Error is TraceLimitError)
                {
                    limitFailure ??= new TraceArgumentError(argument, failure.Error);
                    continue;
                }

                return new TraceArgumentError(argument, failure.Error);
            }

            var trace = (ControlFlowTrace)traceResult;
            var previousCount = uncoveredEdges.Count;
            uncoveredEdges.ExceptWith(trace.Edges);
            if (uncoveredEdges.Count < previousCount)
            {
                selectedInputs.Add(new TracedInput(argument, trace));
            }

            if (uncoveredEdges.Count == 0)
            {
                break;
            }
        }

        if (selectedInputs.Count == 0 && limitFailure is not null)
        {
            return limitFailure;
        }

        return selectedInputs;
    }

    private static IEnumerable<int> GetCandidates(SemanticModel model, ControlFlowGraph graph)
    {
        yield return 0;
        yield return 1;
        yield return -1;

        foreach (var node in graph.Nodes)
        {
            if (node.Kind != ControlFlowNodeKind.Condition || node.Syntax is not ExpressionSyntax condition)
            {
                continue;
            }

            foreach (var expression in condition.DescendantNodesAndSelf().OfType<ExpressionSyntax>())
            {
                var constant = model.GetConstantValue(expression);
                if (!constant.HasValue || constant.Value is not int threshold)
                {
                    continue;
                }

                yield return threshold;
                if (threshold > int.MinValue)
                {
                    yield return threshold - 1;
                }

                if (threshold < int.MaxValue)
                {
                    yield return threshold + 1;
                }
            }
        }
    }
}
