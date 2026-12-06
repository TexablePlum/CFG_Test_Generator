using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Tracing;

internal sealed class IntExpressionEvaluator
{
    private readonly SemanticModel _model;
    private readonly IParameterSymbol _parameter;
    private readonly int _argument;

    public IntExpressionEvaluator(SemanticModel model, IParameterSymbol parameter, int argument)
    {
        _model = model;
        _parameter = parameter;
        _argument = argument;
    }

    public Result<int> EvaluateInteger(ExpressionSyntax expression)
    {
        var constant = _model.GetConstantValue(expression);
        if (constant.HasValue && constant.Value is int value)
        {
            return value;
        }

        if (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            return EvaluateInteger(parenthesized.Expression);
        }

        if (expression is IdentifierNameSyntax identifier &&
            SymbolEqualityComparer.Default.Equals(_model.GetSymbolInfo(identifier).Symbol, _parameter))
        {
            return _argument;
        }

        return new TraceError($"Unsupported integer expression for tracing: {expression.Kind()}.");
    }

    public Result<bool> EvaluateCondition(ExpressionSyntax expression)
    {
        var constant = _model.GetConstantValue(expression);
        if (constant.HasValue && constant.Value is bool value)
        {
            return value;
        }

        if (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            return EvaluateCondition(parenthesized.Expression);
        }

        if (expression is PrefixUnaryExpressionSyntax negation && negation.IsKind(SyntaxKind.LogicalNotExpression))
        {
            var operandResult = EvaluateCondition(negation.Operand);
            if (operandResult is Result<bool>.Failure)
            {
                return operandResult;
            }

            return !(bool)operandResult;
        }

        if (expression is not BinaryExpressionSyntax comparison)
        {
            return new TraceError($"Unsupported condition for tracing: {expression.Kind()}.");
        }

        var leftResult = EvaluateInteger(comparison.Left);
        if (leftResult is Result<int>.Failure leftFailure)
        {
            return leftFailure.Error;
        }

        var rightResult = EvaluateInteger(comparison.Right);
        if (rightResult is Result<int>.Failure rightFailure)
        {
            return rightFailure.Error;
        }

        var left = (int)leftResult;
        var right = (int)rightResult;
        return comparison.Kind() switch
        {
            SyntaxKind.EqualsExpression => left == right,
            SyntaxKind.NotEqualsExpression => left != right,
            SyntaxKind.LessThanExpression => left < right,
            SyntaxKind.LessThanOrEqualExpression => left <= right,
            SyntaxKind.GreaterThanExpression => left > right,
            SyntaxKind.GreaterThanOrEqualExpression => left >= right,
            _ => new TraceError($"Unsupported condition for tracing: {comparison.Kind()}.")
        };
    }
}
