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
        var edgesToExit = new List<OpenEdge>();
        var entryEdges = new List<OpenEdge> { new(entry.Id, ControlFlowEdgeKind.Next) };

        var bodyResult = BuildStatement(body, entryEdges);
        if (bodyResult is Result<List<OpenEdge>>.Failure bodyFailure)
        {
            return bodyFailure.Error;
        }

        if (edgesToExit.Count == 0)
        {
            return new GraphBuildError("The CFG builder currently requires a return statement.");
        }

        edgesToExit.AddRange((List<OpenEdge>)bodyResult);
        AddNode(ControlFlowNodeKind.Exit, null, edgesToExit);
        return new ControlFlowGraph(nodes.AsReadOnly(), edges.AsReadOnly());

        Result<List<OpenEdge>> BuildStatement(StatementSyntax statement, List<OpenEdge> incomingEdges)
        {
            if (statement is BlockSyntax block)
            {
                var openEdges = incomingEdges;
                foreach (var childStatement in block.Statements)
                {
                    if (openEdges.Count == 0)
                    {
                        break;
                    }

                    var childResult = BuildStatement(childStatement, openEdges);
                    if (childResult is Result<List<OpenEdge>>.Failure)
                    {
                        return childResult;
                    }

                    openEdges = (List<OpenEdge>)childResult;
                }

                return openEdges;
            }

            if (statement is EmptyStatementSyntax)
            {
                return incomingEdges;
            }

            var ifStatement = statement as IfStatementSyntax;
            var nodeKind = ControlFlowNodeKind.Statement;
            SyntaxNode nodeSyntax = statement;
            if (ifStatement is not null)
            {
                nodeKind = ControlFlowNodeKind.Condition;
                nodeSyntax = ifStatement.Condition;
            }
            else if (statement is ReturnStatementSyntax)
            {
                nodeKind = ControlFlowNodeKind.Return;
            }
            else if (statement is not LocalDeclarationStatementSyntax && statement is not ExpressionStatementSyntax)
            {
                return new GraphBuildError($"Unsupported statement for CFG construction: {statement.Kind()}.");
            }

            foreach (var part in nodeSyntax.DescendantNodesAndSelf())
            {
                if (part.IsKind(SyntaxKind.LogicalAndExpression) || part.IsKind(SyntaxKind.LogicalOrExpression))
                {
                    return new GraphBuildError("The CFG builder does not yet support short-circuit expressions.");
                }
            }

            var nodeId = AddNode(nodeKind, nodeSyntax, incomingEdges);
            if (nodeKind == ControlFlowNodeKind.Return)
            {
                edgesToExit.Add(new OpenEdge(nodeId, ControlFlowEdgeKind.Return));
                return new List<OpenEdge>();
            }

            if (ifStatement is null)
            {
                return new List<OpenEdge> { new(nodeId, ControlFlowEdgeKind.Next) };
            }

            var trueEdges = new List<OpenEdge> { new(nodeId, ControlFlowEdgeKind.True) };
            var trueResult = BuildStatement(ifStatement.Statement, trueEdges);
            if (trueResult is Result<List<OpenEdge>>.Failure)
            {
                return trueResult;
            }

            var edgesAfterIf = new List<OpenEdge>((List<OpenEdge>)trueResult);
            var falseEdge = new OpenEdge(nodeId, ControlFlowEdgeKind.False);
            var elseStatement = ifStatement.Else?.Statement;
            if (elseStatement is null)
            {
                edgesAfterIf.Add(falseEdge);
                return edgesAfterIf;
            }

            var falseEdges = new List<OpenEdge> { falseEdge };
            var falseResult = BuildStatement(elseStatement, falseEdges);
            if (falseResult is Result<List<OpenEdge>>.Failure)
            {
                return falseResult;
            }

            edgesAfterIf.AddRange((List<OpenEdge>)falseResult);
            return edgesAfterIf;
        }

        int AddNode(ControlFlowNodeKind kind, SyntaxNode? syntax, List<OpenEdge> incomingEdges)
        {
            var node = new ControlFlowNode(nodes.Count, kind, syntax);
            nodes.Add(node);
            foreach (var edge in incomingEdges)
            {
                edges.Add(new ControlFlowEdge(edge.FromId, node.Id, edge.Kind));
            }

            return node.Id;
        }
    }

    private sealed record OpenEdge(int FromId, ControlFlowEdgeKind Kind);
}
