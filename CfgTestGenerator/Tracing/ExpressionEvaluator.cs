using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Tracing;

/// <summary>Oblicza wyrażenia na podstawie stanu jednego przebiegu metody.</summary>
internal sealed class ExpressionEvaluator
{
    private readonly SemanticModel _model;
    private readonly Dictionary<ISymbol, object> _variables = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<int, object> _captures = new();
    private IReadOnlyList<ControlFlowValueReference>? _inputs;

    public ExpressionEvaluator(SemanticModel model, IMethodSymbol method, IReadOnlyList<object> arguments)
    {
        _model = model;
        for (var index = 0; index < method.Parameters.Length; index++)
        {
            _variables.Add(method.Parameters[index], arguments[index]);
        }
    }

    public object Evaluate(ExpressionSyntax expression, IReadOnlyList<ControlFlowValueReference>? inputs)
    {
        _inputs = inputs;
        return Evaluate(expression);
    }

    public void ExecuteStatement(SyntaxNode syntax, IReadOnlyList<ControlFlowValueReference>? inputs)
    {
        _inputs = inputs;
        switch (syntax)
        {
            case LocalDeclarationStatementSyntax local:
                DeclareVariables(local.Declaration);
                break;
            case VariableDeclarationSyntax declaration:
                DeclareVariables(declaration);
                break;
            case VariableDeclaratorSyntax variable:
                DeclareVariable(variable);
                break;
            case ExpressionStatementSyntax statement:
                Evaluate(statement.Expression);
                break;
            case ExpressionSyntax expression:
                Evaluate(expression);
                break;
            default:
                throw new TraceEvaluationException($"Unsupported statement for tracing: {syntax.Kind()}.");
        }
    }

    public void Capture(int slot, ExpressionSyntax expression, IReadOnlyList<ControlFlowValueReference>? inputs)
    {
        _captures[slot] = Evaluate(expression, inputs);
    }

    private object Evaluate(ExpressionSyntax expression)
    {
        if (_inputs is not null)
        {
            foreach (var input in _inputs)
            {
                if (input.Expression.Span == expression.Span && input.Expression.SyntaxTree == expression.SyntaxTree)
                {
                    if (_captures.TryGetValue(input.Slot, out var savedValue))
                    {
                        return savedValue;
                    }

                    throw new TraceEvaluationException($"Temporary value {input.Slot} is missing.");
                }
            }
        }

        if (expression.IsKind(SyntaxKind.TrueLiteralExpression))
        {
            return true;
        }

        if (expression.IsKind(SyntaxKind.FalseLiteralExpression))
        {
            return false;
        }

        var constant = _model.GetConstantValue(expression);
        if (constant.HasValue && constant.Value is int or long or float or double or bool)
        {
            return constant.Value;
        }

        return expression switch
        {
            ParenthesizedExpressionSyntax parenthesized => Evaluate(parenthesized.Expression),
            IdentifierNameSyntax identifier => ReadVariable(GetVariable(identifier)),
            BinaryExpressionSyntax binary => EvaluateBinary(binary),
            AssignmentExpressionSyntax assignment => EvaluateAssignment(assignment),
            PrefixUnaryExpressionSyntax prefix => EvaluatePrefix(prefix),
            PostfixUnaryExpressionSyntax postfix => EvaluatePostfix(postfix),
            CastExpressionSyntax cast => ConvertValue(Evaluate(cast.Expression), _model.GetTypeInfo(cast).Type!.SpecialType),
            _ => throw new TraceEvaluationException($"Unsupported expression for tracing: {expression.Kind()}.")
        };
    }

    private object EvaluateBinary(BinaryExpressionSyntax binary)
    {
        var left = Evaluate(binary.Left);
        if (binary.IsKind(SyntaxKind.LogicalAndExpression))
        {
            return (bool)left && (bool)Evaluate(binary.Right);
        }

        if (binary.IsKind(SyntaxKind.LogicalOrExpression))
        {
            return (bool)left || (bool)Evaluate(binary.Right);
        }

        var right = Evaluate(binary.Right);
        return ApplyBinaryOperator(binary.Kind(), left, right);
    }

    private object EvaluateAssignment(AssignmentExpressionSyntax assignment)
    {
        var variable = GetVariable(assignment.Left);
        if (assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
        {
            return WriteVariable(variable, Evaluate(assignment.Right));
        }

        // Przypisanie z operatorem odczytuje starą wartość przed obliczeniem prawego operandu.
        var oldValue = ReadVariable(variable);
        var right = Evaluate(assignment.Right);
        return WriteVariable(variable, ApplyBinaryOperator(assignment.Kind(), oldValue, right));
    }

    private object EvaluatePrefix(PrefixUnaryExpressionSyntax prefix)
    {
        if (prefix.IsKind(SyntaxKind.PreIncrementExpression) || prefix.IsKind(SyntaxKind.PreDecrementExpression))
        {
            var variable = GetVariable(prefix.Operand);
            var delta = prefix.IsKind(SyntaxKind.PreIncrementExpression) ? 1 : -1;
            var updated = ApplyBinaryOperator(SyntaxKind.AddExpression, ReadVariable(variable), delta);
            return WriteVariable(variable, updated);
        }

        dynamic operand = Evaluate(prefix.Operand);
        return prefix.Kind() switch
        {
            SyntaxKind.UnaryPlusExpression => +operand,
            SyntaxKind.UnaryMinusExpression => -operand,
            SyntaxKind.LogicalNotExpression => !operand,
            _ => throw new TraceEvaluationException($"Unsupported expression for tracing: {prefix.Kind()}.")
        };
    }

    private object EvaluatePostfix(PostfixUnaryExpressionSyntax postfix)
    {
        if (!postfix.IsKind(SyntaxKind.PostIncrementExpression) && !postfix.IsKind(SyntaxKind.PostDecrementExpression))
        {
            throw new TraceEvaluationException($"Unsupported expression for tracing: {postfix.Kind()}.");
        }

        var variable = GetVariable(postfix.Operand);
        var oldValue = ReadVariable(variable);
        var delta = postfix.IsKind(SyntaxKind.PostIncrementExpression) ? 1 : -1;
        WriteVariable(variable, ApplyBinaryOperator(SyntaxKind.AddExpression, oldValue, delta));
        return oldValue;
    }

    private void DeclareVariables(VariableDeclarationSyntax declaration)
    {
        foreach (var variable in declaration.Variables)
        {
            DeclareVariable(variable);
        }
    }

    private void DeclareVariable(VariableDeclaratorSyntax variable)
    {
        var symbol = _model.GetDeclaredSymbol(variable)!;
        if (variable.Initializer is not null)
        {
            WriteVariable(symbol, Evaluate(variable.Initializer.Value));
        }
        else
        {
            _variables.Remove(symbol);
        }
    }

    private ISymbol GetVariable(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        var symbol = _model.GetSymbolInfo(expression).Symbol;
        if (symbol is ILocalSymbol or IParameterSymbol or IDiscardSymbol)
        {
            return symbol;
        }

        throw new TraceEvaluationException($"Cannot resolve a local variable or parameter: {expression}.");
    }

    private object ReadVariable(ISymbol variable)
    {
        if (_variables.TryGetValue(variable, out var value))
        {
            return value;
        }

        throw new TraceEvaluationException($"Variable '{variable.Name}' has no value.");
    }

    private object WriteVariable(ISymbol variable, object value)
    {
        var type = variable switch
        {
            ILocalSymbol local => local.Type,
            IParameterSymbol parameter => parameter.Type,
            IDiscardSymbol discard => discard.Type,
            _ => throw new TraceEvaluationException($"Unsupported variable: {variable.Name}.")
        };
        var converted = ConvertValue(value, type.SpecialType);
        if (variable is not IDiscardSymbol)
        {
            _variables[variable] = converted;
        }

        return converted;
    }

    private static object ApplyBinaryOperator(SyntaxKind kind, dynamic left, dynamic right)
    {
        return kind switch
        {
            SyntaxKind.AddExpression or SyntaxKind.AddAssignmentExpression => left + right,
            SyntaxKind.SubtractExpression or SyntaxKind.SubtractAssignmentExpression => left - right,
            SyntaxKind.MultiplyExpression or SyntaxKind.MultiplyAssignmentExpression => left * right,
            SyntaxKind.DivideExpression or SyntaxKind.DivideAssignmentExpression => left / right,
            SyntaxKind.ModuloExpression or SyntaxKind.ModuloAssignmentExpression => left % right,
            SyntaxKind.EqualsExpression => left == right,
            SyntaxKind.NotEqualsExpression => left != right,
            SyntaxKind.LessThanExpression => left < right,
            SyntaxKind.LessThanOrEqualExpression => left <= right,
            SyntaxKind.GreaterThanExpression => left > right,
            SyntaxKind.GreaterThanOrEqualExpression => left >= right,
            _ => throw new TraceEvaluationException($"Unsupported operator for tracing: {kind}.")
        };
    }

    public static object ConvertValue(dynamic value, SpecialType type)
    {
        return type switch
        {
            SpecialType.System_Int32 => (int)value,
            SpecialType.System_Int64 => (long)value,
            SpecialType.System_Single => (float)value,
            SpecialType.System_Double => (double)value,
            SpecialType.System_Boolean => (bool)value,
            _ => throw new TraceEvaluationException($"Unsupported type for tracing: {type}.")
        };
    }
}

internal sealed class TraceEvaluationException(string message) : Exception(message);
