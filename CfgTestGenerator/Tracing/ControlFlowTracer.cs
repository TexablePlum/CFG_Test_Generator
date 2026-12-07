using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Tracing;

/// <summary>Wynik wykonania metody i ślad przejścia po grafie.</summary>
/// <param name="Outcome">Wartość zwrotna lub typ zgłoszonego wyjątku.</param>
/// <param name="Edges">Odwiedzone krawędzie w kolejności przejścia.</param>
internal sealed record ControlFlowTrace(ExecutionOutcome Outcome, IReadOnlyList<ControlFlowEdge> Edges);

/// <summary>Zestaw argumentów wraz z przebiegiem uzyskanym dla tych wartości.</summary>
/// <param name="Arguments">Wartości w kolejności parametrów metody.</param>
/// <param name="Trace">Wynik metody i odwiedzone krawędzie.</param>
internal sealed record TracedInput(IReadOnlyList<object> Arguments, ControlFlowTrace Trace);

/// <summary>Interpretuje przebieg metody dla konkretnych argumentów na podstawie jej grafu.</summary>
internal static class ControlFlowTracer
{
    /// <summary>Sprawdza argumenty i wykonuje przebieg od wejścia do wyniku lub przekroczenia limitu.</summary>
    public static Result<ControlFlowTrace> Trace(
        MethodDeclarationSyntax method,
        SemanticModel model,
        ControlFlowGraph graph,
        IReadOnlyList<object> arguments,
        int stepLimit = 10_000)
    {
        if (model.GetDeclaredSymbol(method) is not IMethodSymbol symbol ||
            arguments.Count != symbol.Parameters.Length)
        {
            return new TraceError("Tracing requires one argument for each method parameter.");
        }

        for (var index = 0; index < arguments.Count; index++)
        {
            var parameter = symbol.Parameters[index];
            if (arguments[index].GetType() != PrimitiveTypes.RuntimeType(parameter.Type.SpecialType))
            {
                return new TraceError($"Argument '{parameter.Name}' must have type {parameter.Type}.");
            }
        }

        var evaluator = new ExpressionEvaluator(model, symbol, arguments);
        try
        {
            return FollowGraph(graph, evaluator, model, symbol.ReturnType.SpecialType, stepLimit);
        }
        catch (TraceEvaluationException exception)
        {
            return new TraceError(exception.Message);
        }
    }

    /// <summary>Wykonuje węzły, wybiera kolejne krawędzie i zapisuje je do chwili zakończenia przebiegu.</summary>
    private static Result<ControlFlowTrace> FollowGraph(
        ControlFlowGraph graph,
        ExpressionEvaluator evaluator,
        SemanticModel model,
        SpecialType returnType,
        int stepLimit)
    {
        var outgoingEdges = graph.Edges.ToLookup(edge => edge.FromId);
        var visitedEdges = new List<ControlFlowEdge>();
        var node = graph.Nodes[0];

        try
        {
            for (var step = 0; step < stepLimit; step++)
            {
                if (node.Kind is ControlFlowNodeKind.Return or ControlFlowNodeKind.Throw)
                {
                    var outcome = EvaluateExit(node, evaluator, model, returnType);
                    var exitKind = node.Kind == ControlFlowNodeKind.Return
                        ? ControlFlowEdgeKind.Return
                        : ControlFlowEdgeKind.Throw;
                    var exitEdge = outgoingEdges[node.Id].Single(edge => edge.Kind == exitKind);
                    visitedEdges.Add(exitEdge);
                    return new ControlFlowTrace(outcome, visitedEdges.AsReadOnly());
                }

                var edgeKind = ExecuteNode(node, evaluator);
                var nextEdge = outgoingEdges[node.Id].SingleOrDefault(edge => edge.Kind == edgeKind);
                if (nextEdge is null)
                {
                    return new TraceError($"Node {node.Id} has no {edgeKind} edge.");
                }

                visitedEdges.Add(nextEdge);
                node = graph.Nodes[nextEdge.ToId];
            }
        }
        catch (ArithmeticException exception)
        {
            // Ślad obejmuje krawędzie odwiedzone przed błędem arytmetycznym.
            var outcome = new ExecutionOutcome.Threw(exception.GetType().FullName!);
            return new ControlFlowTrace(outcome, visitedEdges.AsReadOnly());
        }

        return new TraceLimitError(stepLimit);
    }

    /// <summary>Oblicza wartość zwrotną w typie wyniku metody albo odczytuje typ jawnie rzuconego wyjątku.</summary>
    private static ExecutionOutcome EvaluateExit(
        ControlFlowNode node,
        ExpressionEvaluator evaluator,
        SemanticModel model,
        SpecialType returnType)
    {
        if (node.Syntax is ThrowStatementSyntax { Expression: { } thrown } &&
            model.GetTypeInfo(thrown).Type is INamedTypeSymbol exceptionType)
        {
            return new ExecutionOutcome.Threw(PrimitiveTypes.MetadataName(exceptionType));
        }

        var expression = node.Syntax as ExpressionSyntax;
        if (node.Syntax is ReturnStatementSyntax statement)
        {
            expression = statement.Expression;
        }

        if (expression is null)
        {
            throw new TraceEvaluationException($"Exit node {node.Id} has no supported expression.");
        }

        var value = evaluator.Evaluate(expression, node.Inputs);
        return new ExecutionOutcome.Returned(ExpressionEvaluator.ConvertValue(value, returnType));
    }

    /// <summary>Wykonuje operację węzła i zwraca rodzaj krawędzi do przejścia.</summary>
    private static ControlFlowEdgeKind ExecuteNode(ControlFlowNode node, ExpressionEvaluator evaluator)
    {
        switch (node.Kind)
        {
            case ControlFlowNodeKind.Entry:
            case ControlFlowNodeKind.LoopHeader:
                return ControlFlowEdgeKind.Next;
            case ControlFlowNodeKind.Condition when node.Syntax is ExpressionSyntax condition:
                return (bool)evaluator.Evaluate(condition, node.Inputs)
                    ? ControlFlowEdgeKind.True
                    : ControlFlowEdgeKind.False;
            case ControlFlowNodeKind.Statement when node.Syntax is not null:
                evaluator.ExecuteStatement(node.Syntax, node.Inputs);
                return ControlFlowEdgeKind.Next;
            case ControlFlowNodeKind.CaptureValue when node.ResultSlot is int slot && node.Syntax is ExpressionSyntax expression:
                evaluator.Capture(slot, expression, node.Inputs);
                return ControlFlowEdgeKind.Next;
            case ControlFlowNodeKind.Break:
                return ControlFlowEdgeKind.Break;
            case ControlFlowNodeKind.Continue:
                return ControlFlowEdgeKind.Continue;
            default:
                throw new TraceEvaluationException($"Tracing a {node.Kind} node is unsupported.");
        }
    }
}
