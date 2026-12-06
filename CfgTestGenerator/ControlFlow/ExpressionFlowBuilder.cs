using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.ControlFlow;

/// <summary>Buduje przepływ dla warunków i wyrażeń wymagających wartości tymczasowych.</summary>
internal sealed class ExpressionFlowBuilder
{
    /// <summary>Graf uzupełniany podczas przetwarzania wyrażeń.</summary>
    private readonly GraphConstruction _graph;

    /// <summary>Identyfikator przydzielany następnej wartości tymczasowej.</summary>
    private int _nextValueSlot;

    /// <summary>Wiąże budowę przepływu wyrażeń ze wskazanym grafem.</summary>
    public ExpressionFlowBuilder(GraphConstruction graph)
    {
        _graph = graph;
    }

    /// <summary>Buduje przepływ dla krótkiego spięcia i zwraca odwołania do zapisanych wartości.</summary>
    public Result<ExpressionFlow> PrepareExpression(ExpressionSyntax expression, List<OpenEdge> incomingEdges)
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

            // Obie gałęzie zapisują wynik pod tym samym identyfikatorem.
            var branches = (ConditionBranches)conditionResult;
            var slot = _nextValueSlot++;
            var trueId = _graph.AddNode(
                ControlFlowNodeKind.CaptureValue, SyntaxFactory.LiteralExpression(SyntaxKind.TrueLiteralExpression),
                branches.TrueEdges, resultSlot: slot);
            var falseId = _graph.AddNode(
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

            // Zapis lewego operandu poprzedza rozgałęzienie w prawym operandzie.
            var left = (ExpressionFlow)leftResult;
            var leftSlot = _nextValueSlot++;
            var leftId = _graph.AddNode(ControlFlowNodeKind.CaptureValue, binary.Left, left.Edges, left.Inputs, leftSlot);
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

    /// <summary>Buduje przepływ warunku i zwraca otwarte krawędzie dla wyników <c>true</c> i <c>false</c>.</summary>
    public Result<ConditionBranches> BuildCondition(ExpressionSyntax condition, List<OpenEdge> incomingEdges)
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

            // Negacja zamienia listy wyników i zachowuje rodzaje krawędzi węzłów składowych.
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
        var nodeId = _graph.AddNode(ControlFlowNodeKind.Condition, condition, flow.Edges, flow.Inputs);
        var trueEdges = new List<OpenEdge> { new(nodeId, ControlFlowEdgeKind.True) };
        var falseEdges = new List<OpenEdge> { new(nodeId, ControlFlowEdgeKind.False) };
        return new ConditionBranches(trueEdges, falseEdges);
    }

    /// <summary>Zwraca wyrażenie po pominięciu zewnętrznych nawiasów.</summary>
    private static ExpressionSyntax UnwrapParentheses(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        return expression;
    }

    /// <summary>Sprawdza, czy poddrzewo składni zawiera wyrażenie <c>&amp;&amp;</c> lub <c>||</c>.</summary>
    public static bool ContainsShortCircuit(SyntaxNode syntax)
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

    /// <summary>Sprawdza, czy węzeł jest wyrażeniem <c>&amp;&amp;</c> lub <c>||</c>.</summary>
    private static bool IsShortCircuitExpression(SyntaxNode syntax)
    {
        return syntax.IsKind(SyntaxKind.LogicalAndExpression) || syntax.IsKind(SyntaxKind.LogicalOrExpression);
    }
}

/// <summary>Otwarte krawędzie pogrupowane według wyniku całego warunku.</summary>
/// <param name="TrueEdges">Krawędzie kontynuacji dla wyniku <c>true</c>.</param>
/// <param name="FalseEdges">Krawędzie kontynuacji dla wyniku <c>false</c>.</param>
internal sealed record ConditionBranches(List<OpenEdge> TrueEdges, List<OpenEdge> FalseEdges);

/// <summary>Przepływ przygotowany do użycia wartości wyrażenia.</summary>
/// <param name="Edges">Otwarte krawędzie prowadzące do użycia wartości.</param>
/// <param name="Inputs">Odwołania do wcześniej zapisanych wartości.</param>
internal sealed record ExpressionFlow(List<OpenEdge> Edges, IReadOnlyList<ControlFlowValueReference>? Inputs = null);
