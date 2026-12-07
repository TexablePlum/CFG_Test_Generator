using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Tracing;

/// <summary>Oblicza wyrażenia na podstawie stanu jednego przebiegu metody.</summary>
internal sealed class ExpressionEvaluator
{
    /// <summary>Źródło symboli, typów i stałych obliczonych przez Roslyn.</summary>
    private readonly SemanticModel _model;

    /// <summary>Bieżące wartości parametrów i zmiennych lokalnych indeksowane symbolami.</summary>
    private readonly Dictionary<ISymbol, object> _variables = new(SymbolEqualityComparer.Default);

    /// <summary>Wartości tymczasowe zapisane przez węzły grafu.</summary>
    private readonly Dictionary<int, object> _captures = new();

    /// <summary>Odwołania do wartości tymczasowych używane przez aktualnie wykonywany węzeł.</summary>
    private IReadOnlyList<ControlFlowValueReference>? _inputs;

    /// <summary>Ustawia początkowe wartości parametrów dla jednego przebiegu metody.</summary>
    public ExpressionEvaluator(SemanticModel model, IMethodSymbol method, IReadOnlyList<object> arguments)
    {
        _model = model;
        for (var index = 0; index < method.Parameters.Length; index++)
        {
            _variables.Add(method.Parameters[index], arguments[index]);
        }
    }

    /// <summary>Oblicza wyrażenie z uwzględnieniem wartości tymczasowych przekazanych przez węzeł.</summary>
    public object Evaluate(ExpressionSyntax expression, IReadOnlyList<ControlFlowValueReference>? inputs)
    {
        _inputs = inputs;
        return Evaluate(expression);
    }

    /// <summary>Wykonuje deklarację lub wyrażenie instrukcji i aktualizuje stan przebiegu.</summary>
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

    /// <summary>Oblicza wyrażenie i zapisuje wynik pod wskazanym identyfikatorem wartości tymczasowej.</summary>
    public void Capture(int slot, ExpressionSyntax expression, IReadOnlyList<ControlFlowValueReference>? inputs)
    {
        _captures[slot] = Evaluate(expression, inputs);
    }

    /// <summary>Pobiera zapisaną wartość lub stałą albo oblicza wyrażenie na podstawie jego składni.</summary>
    private object Evaluate(ExpressionSyntax expression)
    {
        if (_inputs is not null)
        {
            foreach (var input in _inputs)
            {
                // Drzewo i zakres identyfikują konkretne wystąpienie wyrażenia w źródle.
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

    /// <summary>Oblicza operację dwuargumentową od lewej do prawej z uwzględnieniem krótkiego spięcia.</summary>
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

    /// <summary>Wykonuje przypisanie proste lub złożone i zwraca zapisaną wartość.</summary>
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

    /// <summary>Oblicza operator przedrostkowy, zwracając nową wartość przy inkrementacji lub dekrementacji.</summary>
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

    /// <summary>Wykonuje inkrementację lub dekrementację przyrostkową i zwraca poprzednią wartość.</summary>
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

    /// <summary>Wykonuje deklaratory zmiennych lokalnych w kolejności źródłowej.</summary>
    private void DeclareVariables(VariableDeclarationSyntax declaration)
    {
        foreach (var variable in declaration.Variables)
        {
            DeclareVariable(variable);
        }
    }

    /// <summary>Zapisuje wartość inicjalizatora albo usuwa poprzednią wartość zmiennej deklarowanej bez inicjalizatora.</summary>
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

    /// <summary>Odczytuje symbol zmiennej lokalnej, parametru lub odrzucenia po pominięciu zewnętrznych nawiasów.</summary>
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

    /// <summary>Odczytuje bieżącą wartość zmiennej według jej symbolu.</summary>
    private object ReadVariable(ISymbol variable)
    {
        if (_variables.TryGetValue(variable, out var value))
        {
            return value;
        }

        throw new TraceEvaluationException($"Variable '{variable.Name}' has no value.");
    }

    /// <summary>Konwertuje wartość na typ symbolu, zapisuje ją dla zmiennej lub parametru i zwraca wynik konwersji.</summary>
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

    /// <summary>Stosuje wskazany operator arytmetyczny lub porównania do wartości operandów.</summary>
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

    /// <summary>Rzutuje wartość na obsługiwany typ prosty wskazany przez Roslyn.</summary>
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

/// <summary>Błąd interpretacji składni lub stanu podczas przechodzenia po grafie.</summary>
/// <param name="message">Opis przyczyny przerwania przebiegu.</param>
internal sealed class TraceEvaluationException(string message) : Exception(message);
