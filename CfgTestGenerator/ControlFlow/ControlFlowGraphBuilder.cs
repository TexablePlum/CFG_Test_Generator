using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.ControlFlow;

internal static class ControlFlowGraphBuilder
{
    public static Result<ControlFlowGraph> Build(MethodDeclarationSyntax method)
    {
        var entry = new ControlFlowNode(0, ControlFlowNodeKind.Entry);
        var nodes = new List<ControlFlowNode> { entry };
        var edges = new List<ControlFlowEdge>();
        var edgesToExit = new List<OpenEdge>();
        var entryEdges = new List<OpenEdge> { new(entry.Id, ControlFlowEdgeKind.Next) };

        Result<List<OpenEdge>> bodyResult;
        if (method.Body is BlockSyntax body)
        {
            bodyResult = BuildStatement(body, entryEdges);
        }
        else if (method.ExpressionBody is ArrowExpressionClauseSyntax expressionBody)
        {
            bodyResult = BuildSimpleStatement(expressionBody, entryEdges);
        }
        else
        {
            return new GraphBuildError("The CFG builder requires a method body.");
        }

        if (bodyResult is Result<List<OpenEdge>>.Failure bodyFailure)
        {
            return bodyFailure.Error;
        }

        edgesToExit.AddRange((List<OpenEdge>)bodyResult);
        AddNode(ControlFlowNodeKind.Exit, null, edgesToExit);
        return new ControlFlowGraph(nodes.AsReadOnly(), edges.AsReadOnly());

        Result<List<OpenEdge>> BuildStatement(
            StatementSyntax statement,
            List<OpenEdge> incomingEdges,
            LoopJumps? currentLoop = null)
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

                    var childResult = BuildStatement(childStatement, openEdges, currentLoop);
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

            if (statement is WhileStatementSyntax whileStatement)
            {
                return BuildPreTestLoop(whileStatement.Statement, whileStatement.Condition, incomingEdges);
            }

            if (statement is ForStatementSyntax forStatement)
            {
                Result<List<OpenEdge>> initializerResult;
                if (forStatement.Declaration is not null)
                {
                    initializerResult = BuildSimpleStatement(forStatement.Declaration, incomingEdges);
                }
                else
                {
                    initializerResult = BuildHeaderExpressions(forStatement.Initializers, incomingEdges);
                }

                if (initializerResult is Result<List<OpenEdge>>.Failure)
                {
                    return initializerResult;
                }

                return BuildPreTestLoop(
                    forStatement.Statement,
                    forStatement.Condition,
                    (List<OpenEdge>)initializerResult,
                    forStatement.Incrementors);
            }

            if (statement is DoStatementSyntax doStatement)
            {
                // With an empty body, the condition itself starts the loop.
                var loopStartId = nodes.Count;
                var loopJumps = new LoopJumps();
                var loopBodyResult = BuildStatement(doStatement.Statement, incomingEdges, loopJumps);
                if (loopBodyResult is Result<List<OpenEdge>>.Failure)
                {
                    return loopBodyResult;
                }

                var edgesToCondition = (List<OpenEdge>)loopBodyResult;
                edgesToCondition.AddRange(loopJumps.ContinueEdges);
                if (edgesToCondition.Count == 0)
                {
                    return loopJumps.BreakEdges;
                }

                var loopConditionResult = BuildCondition(doStatement.Condition, edgesToCondition);
                if (loopConditionResult is Result<ConditionBranches>.Failure loopConditionFailure)
                {
                    return loopConditionFailure.Error;
                }

                var loopBranches = (ConditionBranches)loopConditionResult;
                ConnectEdges(loopBranches.TrueEdges, loopStartId);

                var edgesAfterLoop = loopBranches.FalseEdges;
                edgesAfterLoop.AddRange(loopJumps.BreakEdges);
                return edgesAfterLoop;
            }

            if (statement is BreakStatementSyntax || statement is ContinueStatementSyntax)
            {
                if (currentLoop is null)
                {
                    return new GraphBuildError($"{statement.Kind()} requires an enclosing loop.");
                }

                if (statement is BreakStatementSyntax)
                {
                    var breakId = AddNode(ControlFlowNodeKind.Break, statement, incomingEdges);
                    currentLoop.BreakEdges.Add(new OpenEdge(breakId, ControlFlowEdgeKind.Break));
                }
                else
                {
                    var continueId = AddNode(ControlFlowNodeKind.Continue, statement, incomingEdges);
                    currentLoop.ContinueEdges.Add(new OpenEdge(continueId, ControlFlowEdgeKind.Continue));
                }

                return new List<OpenEdge>();
            }

            if (statement is not IfStatementSyntax ifStatement)
            {
                if (statement is not ReturnStatementSyntax &&
                    statement is not ThrowStatementSyntax &&
                    statement is not LocalDeclarationStatementSyntax &&
                    statement is not ExpressionStatementSyntax)
                {
                    return new GraphBuildError($"Unsupported statement for CFG construction: {statement.Kind()}.");
                }

                return BuildSimpleStatement(statement, incomingEdges);
            }

            var conditionResult = BuildCondition(ifStatement.Condition, incomingEdges);
            if (conditionResult is Result<ConditionBranches>.Failure conditionFailure)
            {
                return conditionFailure.Error;
            }

            var branches = (ConditionBranches)conditionResult;
            var trueResult = BuildStatement(ifStatement.Statement, branches.TrueEdges, currentLoop);
            if (trueResult is Result<List<OpenEdge>>.Failure)
            {
                return trueResult;
            }

            var edgesAfterIf = new List<OpenEdge>((List<OpenEdge>)trueResult);
            var elseStatement = ifStatement.Else?.Statement;
            if (elseStatement is null)
            {
                edgesAfterIf.AddRange(branches.FalseEdges);
                return edgesAfterIf;
            }

            var falseResult = BuildStatement(elseStatement, branches.FalseEdges, currentLoop);
            if (falseResult is Result<List<OpenEdge>>.Failure)
            {
                return falseResult;
            }

            edgesAfterIf.AddRange((List<OpenEdge>)falseResult);
            return edgesAfterIf;
        }

        Result<List<OpenEdge>> BuildPreTestLoop(
            StatementSyntax loopBody,
            ExpressionSyntax? condition,
            List<OpenEdge> incomingEdges,
            SeparatedSyntaxList<ExpressionSyntax> incrementors = default)
        {
            // Start the next iteration at the first operand or the unconditional loop header.
            var loopStartId = nodes.Count;
            List<OpenEdge> edgesToBody;
            List<OpenEdge> edgesAfterLoop;
            if (condition is null)
            {
                var headerId = AddNode(ControlFlowNodeKind.LoopHeader, null, incomingEdges);
                edgesToBody = new List<OpenEdge> { new(headerId, ControlFlowEdgeKind.Next) };
                edgesAfterLoop = new List<OpenEdge>();
            }
            else
            {
                var conditionResult = BuildCondition(condition, incomingEdges);
                if (conditionResult is Result<ConditionBranches>.Failure conditionFailure)
                {
                    return conditionFailure.Error;
                }

                var branches = (ConditionBranches)conditionResult;
                edgesToBody = branches.TrueEdges;
                edgesAfterLoop = branches.FalseEdges;
            }

            var loopJumps = new LoopJumps();
            var loopBodyResult = BuildStatement(loopBody, edgesToBody, loopJumps);
            if (loopBodyResult is Result<List<OpenEdge>>.Failure)
            {
                return loopBodyResult;
            }

            var edgesToNextIteration = (List<OpenEdge>)loopBodyResult;
            edgesToNextIteration.AddRange(loopJumps.ContinueEdges);
            if (edgesToNextIteration.Count > 0)
            {
                var incrementResult = BuildHeaderExpressions(incrementors, edgesToNextIteration);
                if (incrementResult is Result<List<OpenEdge>>.Failure)
                {
                    return incrementResult;
                }

                ConnectEdges((List<OpenEdge>)incrementResult, loopStartId);
            }

            edgesAfterLoop.AddRange(loopJumps.BreakEdges);
            return edgesAfterLoop;
        }

        Result<List<OpenEdge>> BuildHeaderExpressions(
            SeparatedSyntaxList<ExpressionSyntax> expressions,
            List<OpenEdge> incomingEdges)
        {
            var openEdges = incomingEdges;
            foreach (var expression in expressions)
            {
                var expressionResult = BuildSimpleStatement(expression, openEdges);
                if (expressionResult is Result<List<OpenEdge>>.Failure)
                {
                    return expressionResult;
                }

                openEdges = (List<OpenEdge>)expressionResult;
            }

            return openEdges;
        }

        Result<List<OpenEdge>> BuildSimpleStatement(SyntaxNode syntax, List<OpenEdge> incomingEdges)
        {
            if (ContainsShortCircuit(syntax))
            {
                return new GraphBuildError("Unsupported short-circuit expression when computing a value.");
            }

            if (syntax is ReturnStatementSyntax || syntax is ArrowExpressionClauseSyntax)
            {
                var returnSyntax = syntax;
                if (syntax is ArrowExpressionClauseSyntax arrowBody)
                {
                    returnSyntax = arrowBody.Expression;
                }

                var returnId = AddNode(ControlFlowNodeKind.Return, returnSyntax, incomingEdges);
                edgesToExit.Add(new OpenEdge(returnId, ControlFlowEdgeKind.Return));
                return new List<OpenEdge>();
            }

            if (syntax is ThrowStatementSyntax)
            {
                var throwId = AddNode(ControlFlowNodeKind.Throw, syntax, incomingEdges);
                edgesToExit.Add(new OpenEdge(throwId, ControlFlowEdgeKind.Throw));
                return new List<OpenEdge>();
            }

            var statementId = AddNode(ControlFlowNodeKind.Statement, syntax, incomingEdges);
            return new List<OpenEdge> { new(statementId, ControlFlowEdgeKind.Next) };
        }

        Result<ConditionBranches> BuildCondition(ExpressionSyntax condition, List<OpenEdge> incomingEdges)
        {
            var unwrappedCondition = condition;
            while (unwrappedCondition is ParenthesizedExpressionSyntax parenthesized)
            {
                unwrappedCondition = parenthesized.Expression;
            }

            if (unwrappedCondition is BinaryExpressionSyntax binary && IsShortCircuitExpression(binary))
            {
                var leftResult = BuildCondition(binary.Left, incomingEdges);
                if (leftResult is Result<ConditionBranches>.Failure)
                {
                    return leftResult;
                }

                var left = (ConditionBranches)leftResult;
                var isAnd = binary.IsKind(SyntaxKind.LogicalAndExpression);
                var edgesToRight = left.FalseEdges;
                if (isAnd)
                {
                    edgesToRight = left.TrueEdges;
                }

                var rightResult = BuildCondition(binary.Right, edgesToRight);
                if (rightResult is Result<ConditionBranches>.Failure)
                {
                    return rightResult;
                }

                var right = (ConditionBranches)rightResult;
                if (isAnd)
                {
                    left.FalseEdges.AddRange(right.FalseEdges);
                    return new ConditionBranches(right.TrueEdges, left.FalseEdges);
                }

                left.TrueEdges.AddRange(right.TrueEdges);
                return new ConditionBranches(left.TrueEdges, right.FalseEdges);
            }

            if (ContainsShortCircuit(condition))
            {
                if (unwrappedCondition is PrefixUnaryExpressionSyntax negation &&
                    negation.IsKind(SyntaxKind.LogicalNotExpression))
                {
                    var operandResult = BuildCondition(negation.Operand, incomingEdges);
                    if (operandResult is Result<ConditionBranches>.Failure)
                    {
                        return operandResult;
                    }

                    var operandBranches = (ConditionBranches)operandResult;
                    return new ConditionBranches(
                        TrueEdges: operandBranches.FalseEdges,
                        FalseEdges: operandBranches.TrueEdges);
                }

                return new GraphBuildError("Unsupported short-circuit expression in a condition.");
            }

            var nodeId = AddNode(ControlFlowNodeKind.Condition, condition, incomingEdges);
            var trueEdges = new List<OpenEdge> { new(nodeId, ControlFlowEdgeKind.True) };
            var falseEdges = new List<OpenEdge> { new(nodeId, ControlFlowEdgeKind.False) };
            return new ConditionBranches(trueEdges, falseEdges);
        }

        int AddNode(ControlFlowNodeKind kind, SyntaxNode? syntax, List<OpenEdge> incomingEdges)
        {
            var node = new ControlFlowNode(nodes.Count, kind, syntax);
            nodes.Add(node);
            ConnectEdges(incomingEdges, node.Id);
            return node.Id;
        }

        void ConnectEdges(List<OpenEdge> incomingEdges, int targetId)
        {
            foreach (var edge in incomingEdges)
            {
                edges.Add(new ControlFlowEdge(edge.FromId, targetId, edge.Kind));
            }
        }
    }

    private static bool ContainsShortCircuit(SyntaxNode syntax)
    {
        foreach (var part in syntax.DescendantNodesAndSelf())
        {
            if (IsShortCircuitExpression(part))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsShortCircuitExpression(SyntaxNode syntax)
    {
        return syntax.IsKind(SyntaxKind.LogicalAndExpression) || syntax.IsKind(SyntaxKind.LogicalOrExpression);
    }

    private sealed record OpenEdge(int FromId, ControlFlowEdgeKind Kind);
    private sealed record ConditionBranches(List<OpenEdge> TrueEdges, List<OpenEdge> FalseEdges);

    private sealed class LoopJumps
    {
        public List<OpenEdge> BreakEdges { get; } = new();
        public List<OpenEdge> ContinueEdges { get; } = new();
    }
}
