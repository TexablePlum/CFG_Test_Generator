using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.ControlFlow;

internal static class ControlFlowGraphBuilder
{
    public static Result<ControlFlowGraph> Build(MethodDeclarationSyntax method)
    {
        var body = method.Body;
        if (body is null)
        {
            return new GraphBuildError("The CFG builder currently requires a block body.");
        }

        var entry = new ControlFlowNode(0, ControlFlowNodeKind.Entry);
        var nodes = new List<ControlFlowNode> { entry };
        var edges = new List<ControlFlowEdge>();
        var previousNode = entry;

        foreach (var statement in body.Statements)
        {
            var isReturn = statement is ReturnStatementSyntax;
            var isSupportedStatement = isReturn || statement is LocalDeclarationStatementSyntax || statement is ExpressionStatementSyntax;

            if (!isSupportedStatement)
            {
                return new GraphBuildError($"Unsupported statement for CFG construction: {statement.Kind()}.");
            }

            foreach (var node in statement.DescendantNodes())
            {
                if (node.IsKind(SyntaxKind.LogicalAndExpression) || node.IsKind(SyntaxKind.LogicalOrExpression))
                {
                    return new GraphBuildError("The CFG builder does not yet support short-circuit expressions.");
                }
            }

            var nodeKind = ControlFlowNodeKind.Statement;
            if (isReturn)
            {
                nodeKind = ControlFlowNodeKind.Return;
            }

            var currentNode = new ControlFlowNode(nodes.Count, nodeKind, statement);
            nodes.Add(currentNode);
            edges.Add(new ControlFlowEdge(previousNode.Id, currentNode.Id, ControlFlowEdgeKind.Next));

            if (isReturn)
            {
                var exit = new ControlFlowNode(nodes.Count, ControlFlowNodeKind.Exit);
                nodes.Add(exit);
                edges.Add(new ControlFlowEdge(currentNode.Id, exit.Id, ControlFlowEdgeKind.Return));
                return new ControlFlowGraph(nodes.AsReadOnly(), edges.AsReadOnly());
            }

            previousNode = currentNode;
        }

        return new GraphBuildError("The CFG builder currently requires a return statement.");
    }
}
