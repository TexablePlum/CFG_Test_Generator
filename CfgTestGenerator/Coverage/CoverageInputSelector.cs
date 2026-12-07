using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Coverage;

/// <summary>Dobiera zestawy argumentów, które zwiększają pokrycie krawędzi grafu.</summary>
internal static class CoverageInputSelector
{
    /// <summary>Maksymalna liczba zestawów argumentów sprawdzanych dla jednej metody.</summary>
    private const int CandidateLimit = 1024;

    /// <summary>Zachowuje przebiegi pokrywające nowe krawędzie do uzyskania pełnego pokrycia lub wyczerpania prób.</summary>
    public static Result<List<TracedInput>> Select(
        MethodDeclarationSyntax method,
        SemanticModel model,
        ControlFlowGraph graph)
    {
        if (model.GetDeclaredSymbol(method) is not IMethodSymbol symbol)
        {
            return new TraceError("Cannot resolve method parameters for test generation.");
        }

        var uncoveredEdges = graph.Edges.ToHashSet();
        var selectedInputs = new List<TracedInput>();
        TraceArgumentError? limitFailure = null;

        foreach (var arguments in InputCandidates.Enumerate(symbol, model, graph).Take(CandidateLimit))
        {
            var traceResult = ControlFlowTracer.Trace(method, model, graph, arguments);
            if (traceResult is Result<ControlFlowTrace>.Failure failure)
            {
                if (failure.Error is TraceLimitError)
                {
                    // Pierwszy błąd limitu zostaje zapisany na wypadek zakończenia doboru bez przypadków.
                    limitFailure ??= new TraceArgumentError(arguments, failure.Error);
                    continue;
                }

                return new TraceArgumentError(arguments, failure.Error);
            }

            var trace = (ControlFlowTrace)traceResult;
            var previousCount = uncoveredEdges.Count;
            uncoveredEdges.ExceptWith(trace.Edges);
            if (uncoveredEdges.Count < previousCount)
            {
                selectedInputs.Add(new TracedInput(arguments, trace));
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

}
