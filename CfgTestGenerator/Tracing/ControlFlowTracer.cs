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
        int argument)
    {
        if (model.GetDeclaredSymbol(method) is not IMethodSymbol symbol ||
            symbol.Parameters.Length != 1 ||
            symbol.Parameters[0].Type.SpecialType != SpecialType.System_Int32 ||
            symbol.ReturnType.SpecialType != SpecialType.System_Int32)
        {
            return new TraceError("Tracing requires one int parameter and an int return value.");
        }

        var evaluator = new IntExpressionEvaluator(model, symbol.Parameters[0], argument);
        var outgoingEdges = graph.Edges.ToLookup(edge => edge.FromId);
        var visitedNodes = new HashSet<int>();
        var visitedEdges = new List<ControlFlowEdge>();
        var node = graph.Nodes[0];

        while (visitedNodes.Add(node.Id))
        {
            if (node.Inputs is { Count: > 0 })
            {
                return new TraceError($"Tracing temporary values at node {node.Id} is unsupported.");
            }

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

                var valueResult = evaluator.EvaluateInteger(expression);
                if (valueResult is Result<int>.Failure valueFailure)
                {
                    return valueFailure.Error;
                }

                var exitEdge = outgoingEdges[node.Id].SingleOrDefault(edge => edge.Kind == ControlFlowEdgeKind.Return);
                if (exitEdge is null)
                {
                    return new TraceError($"Return node {node.Id} has no edge to the method exit.");
                }

                visitedEdges.Add(exitEdge);
                return new ControlFlowTrace((int)valueResult, visitedEdges.AsReadOnly());
            }

            var edgeKind = ControlFlowEdgeKind.Next;
            if (node.Kind == ControlFlowNodeKind.Condition && node.Syntax is ExpressionSyntax condition)
            {
                var conditionResult = evaluator.EvaluateCondition(condition);
                if (conditionResult is Result<bool>.Failure conditionFailure)
                {
                    return conditionFailure.Error;
                }

                edgeKind = (bool)conditionResult ? ControlFlowEdgeKind.True : ControlFlowEdgeKind.False;
            }
            else if (node.Kind != ControlFlowNodeKind.Entry)
            {
                return new TraceError($"Tracing a {node.Kind} node is unsupported.");
            }

            var nextEdge = outgoingEdges[node.Id].SingleOrDefault(edge => edge.Kind == edgeKind);
            if (nextEdge is null)
            {
                return new TraceError($"Node {node.Id} has no {edgeKind} edge.");
            }

            visitedEdges.Add(nextEdge);
            node = graph.Nodes[nextEdge.ToId];
        }

        return new TraceError($"Tracing revisited node {node.Id} with the same argument.");
    }
}
