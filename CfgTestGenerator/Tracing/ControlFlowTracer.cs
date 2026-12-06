using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Tracing;

internal sealed record ControlFlowTrace(int ReturnValue, IReadOnlyList<ControlFlowEdge> Edges);
internal sealed record TracedInput(int Argument, ControlFlowTrace Trace);

internal static class ControlFlowTracer
{
    public static Result<ControlFlowTrace> Trace(
        MethodDeclarationSyntax method,
        SemanticModel model,
        ControlFlowGraph graph,
        int argument,
        int stepLimit = 10_000)
    {
        if (model.GetDeclaredSymbol(method) is not IMethodSymbol symbol ||
            symbol.Parameters.Length != 1 ||
            symbol.Parameters[0].Type.SpecialType != SpecialType.System_Int32 ||
            symbol.ReturnType.SpecialType != SpecialType.System_Int32)
        {
            return new TraceError("Tracing requires one int parameter and an int return value.");
        }

        var evaluator = new ExpressionEvaluator(model, symbol, new object[] { argument });
        try
        {
            return FollowGraph(graph, evaluator, stepLimit);
        }
        catch (TraceEvaluationException exception)
        {
            return new TraceError(exception.Message);
        }
        catch (ArithmeticException exception)
        {
            return new TraceError($"{exception.GetType().Name}: {exception.Message}");
        }
    }

    private static Result<ControlFlowTrace> FollowGraph(
        ControlFlowGraph graph,
        ExpressionEvaluator evaluator,
        int stepLimit)
    {
        var outgoingEdges = graph.Edges.ToLookup(edge => edge.FromId);
        var visitedEdges = new List<ControlFlowEdge>();
        var node = graph.Nodes[0];

        for (var step = 0; step < stepLimit; step++)
        {
            if (node.Kind == ControlFlowNodeKind.Return)
            {
                var expression = node.Syntax as ExpressionSyntax;
                if (node.Syntax is ReturnStatementSyntax statement)
                {
                    expression = statement.Expression;
                }

                if (expression is null)
                {
                    return new TraceError($"Return node {node.Id} has no expression.");
                }

                var value = (int)evaluator.Evaluate(expression, node.Inputs);
                var exitEdge = outgoingEdges[node.Id].SingleOrDefault(edge => edge.Kind == ControlFlowEdgeKind.Return);
                if (exitEdge is null)
                {
                    return new TraceError($"Return node {node.Id} has no edge to the method exit.");
                }

                visitedEdges.Add(exitEdge);
                return new ControlFlowTrace(value, visitedEdges.AsReadOnly());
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

        return new TraceLimitError(stepLimit);
    }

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
