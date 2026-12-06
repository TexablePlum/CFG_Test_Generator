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
        var nextValueSlot = 0;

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
            if (syntax is ReturnStatementSyntax returnStatement)
            {
                return BuildValueNode(ControlFlowNodeKind.Return, syntax, returnStatement.Expression, incomingEdges);
            }

            if (syntax is ArrowExpressionClauseSyntax arrowBody)
            {
                var expression = arrowBody.Expression;
                return BuildValueNode(ControlFlowNodeKind.Return, expression, expression, incomingEdges);
            }

            if (syntax is ThrowStatementSyntax)
            {
                var throwId = AddNode(ControlFlowNodeKind.Throw, syntax, incomingEdges);
                edgesToExit.Add(new OpenEdge(throwId, ControlFlowEdgeKind.Throw));
                return new List<OpenEdge>();
            }

            var declaration = syntax as VariableDeclarationSyntax;
            if (syntax is LocalDeclarationStatementSyntax localDeclaration)
            {
                declaration = localDeclaration.Declaration;
            }

            if (declaration is not null && ContainsShortCircuit(declaration))
            {
                var openEdges = incomingEdges;
                foreach (var variable in declaration.Variables)
                {
                    var variableResult = BuildValueNode(
                        ControlFlowNodeKind.Statement, variable, variable.Initializer?.Value, openEdges);
                    if (variableResult is Result<List<OpenEdge>>.Failure)
                    {
                        return variableResult;
                    }

                    openEdges = (List<OpenEdge>)variableResult;
                }

                return openEdges;
            }

            if (syntax is ExpressionStatementSyntax statement)
            {
                return BuildValueNode(ControlFlowNodeKind.Statement, syntax, statement.Expression, incomingEdges);
            }

            return BuildValueNode(ControlFlowNodeKind.Statement, syntax, syntax as ExpressionSyntax, incomingEdges);
        }

        Result<List<OpenEdge>> BuildValueNode(
            ControlFlowNodeKind kind,
            SyntaxNode syntax,
            ExpressionSyntax? value,
            List<OpenEdge> incomingEdges)
        {
            var flow = new ExpressionFlow(incomingEdges);
            if (value is not null)
            {
                var result = PrepareExpression(value, incomingEdges);
                if (result is Result<ExpressionFlow>.Failure failure)
                {
                    return failure.Error;
                }

                flow = (ExpressionFlow)result;
            }

            var nodeId = AddNode(kind, syntax, flow.Edges, flow.Inputs);
            if (kind == ControlFlowNodeKind.Return)
            {
                edgesToExit.Add(new OpenEdge(nodeId, ControlFlowEdgeKind.Return));
                return new List<OpenEdge>();
            }

            return new List<OpenEdge> { new(nodeId, ControlFlowEdgeKind.Next) };
        }

        Result<ExpressionFlow> PrepareExpression(ExpressionSyntax expression, List<OpenEdge> incomingEdges)
        {
            if (!ContainsShortCircuit(expression))
            {
                return new ExpressionFlow(incomingEdges);
            }

            var unwrapped = UnwrapParentheses(expression);
            if (IsShortCircuitExpression(unwrapped) || unwrapped.IsKind(SyntaxKind.LogicalNotExpression))
            {
                var conditionResult = BuildCondition(expression, incomingEdges);
                if (conditionResult is Result<ConditionBranches>.Failure failure)
                {
                    return failure.Error;
                }

                var branches = (ConditionBranches)conditionResult;
                var slot = nextValueSlot++;
                var trueId = AddNode(
                    ControlFlowNodeKind.CaptureValue, SyntaxFactory.LiteralExpression(SyntaxKind.TrueLiteralExpression),
                    branches.TrueEdges, resultSlot: slot);
                var falseId = AddNode(
                    ControlFlowNodeKind.CaptureValue, SyntaxFactory.LiteralExpression(SyntaxKind.FalseLiteralExpression),
                    branches.FalseEdges, resultSlot: slot);
                var edgesToConsumer = new List<OpenEdge>
                {
                    new(trueId, ControlFlowEdgeKind.Next),
                    new(falseId, ControlFlowEdgeKind.Next)
                };

                return new ExpressionFlow(edgesToConsumer, new[] { new ControlFlowValueReference(expression, slot) });
            }

            if (unwrapped is AssignmentExpressionSyntax assignment)
            {
                return PrepareExpression(assignment.Right, incomingEdges);
            }

            if (unwrapped is CastExpressionSyntax cast)
            {
                return PrepareExpression(cast.Expression, incomingEdges);
            }

            if (unwrapped is BinaryExpressionSyntax binary)
            {
                var leftResult = PrepareExpression(binary.Left, incomingEdges);
                if (leftResult is Result<ExpressionFlow>.Failure || !ContainsShortCircuit(binary.Right))
                {
                    return leftResult;
                }

                // Evaluate the left operand before entering any of the paths on the right.
                var left = (ExpressionFlow)leftResult;
                var leftSlot = nextValueSlot++;
                var leftId = AddNode(ControlFlowNodeKind.CaptureValue, binary.Left, left.Edges, left.Inputs, leftSlot);
                var edgesToRight = new List<OpenEdge> { new(leftId, ControlFlowEdgeKind.Next) };
                var rightResult = PrepareExpression(binary.Right, edgesToRight);
                if (rightResult is Result<ExpressionFlow>.Failure)
                {
                    return rightResult;
                }

                var right = (ExpressionFlow)rightResult;
                var inputs = new List<ControlFlowValueReference> { new(binary.Left, leftSlot) };
                if (right.Inputs is not null)
                {
                    inputs.AddRange(right.Inputs);
                }

                return new ExpressionFlow(right.Edges, inputs.AsReadOnly());
            }

            return new GraphBuildError($"Unsupported short-circuit expression inside {unwrapped.Kind()}.");
        }

        Result<ConditionBranches> BuildCondition(ExpressionSyntax condition, List<OpenEdge> incomingEdges)
        {
            var unwrappedCondition = UnwrapParentheses(condition);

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

            if (unwrappedCondition is PrefixUnaryExpressionSyntax negation &&
                negation.IsKind(SyntaxKind.LogicalNotExpression) &&
                ContainsShortCircuit(negation.Operand))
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

            var flowResult = PrepareExpression(condition, incomingEdges);
            if (flowResult is Result<ExpressionFlow>.Failure flowFailure)
            {
                return flowFailure.Error;
            }

            var flow = (ExpressionFlow)flowResult;
            var nodeId = AddNode(ControlFlowNodeKind.Condition, condition, flow.Edges, flow.Inputs);
            var trueEdges = new List<OpenEdge> { new(nodeId, ControlFlowEdgeKind.True) };
            var falseEdges = new List<OpenEdge> { new(nodeId, ControlFlowEdgeKind.False) };
            return new ConditionBranches(trueEdges, falseEdges);
        }

        int AddNode(
            ControlFlowNodeKind kind,
            SyntaxNode? syntax,
            List<OpenEdge> incomingEdges,
            IReadOnlyList<ControlFlowValueReference>? inputs = null,
            int? resultSlot = null)
        {
            var node = new ControlFlowNode(nodes.Count, kind, syntax, inputs, resultSlot);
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

    private static ExpressionSyntax UnwrapParentheses(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        return expression;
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
    private sealed record ExpressionFlow(List<OpenEdge> Edges, IReadOnlyList<ControlFlowValueReference>? Inputs = null);

    private sealed class LoopJumps
    {
        public List<OpenEdge> BreakEdges { get; } = new();
        public List<OpenEdge> ContinueEdges { get; } = new();
    }
}
