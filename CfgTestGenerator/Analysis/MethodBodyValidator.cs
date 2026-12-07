using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Analysis;

/// <summary>Sprawdza składnię i typy użyte w ciele analizowanej metody.</summary>
internal static class MethodBodyValidator
{
    /// <summary>Rodzaje węzłów dopuszczone podczas ogólnej walidacji ciała metody.</summary>
    private static readonly HashSet<SyntaxKind> SupportedSyntax = new()
    {
        // Instrukcje i ciała metod.
        SyntaxKind.Block, SyntaxKind.ArrowExpressionClause, SyntaxKind.EmptyStatement,
        SyntaxKind.IfStatement, SyntaxKind.ElseClause,
        SyntaxKind.ForStatement, SyntaxKind.WhileStatement, SyntaxKind.DoStatement,
        SyntaxKind.BreakStatement, SyntaxKind.ContinueStatement, SyntaxKind.ReturnStatement,

        // Deklaracje lokalne i nazwy.
        SyntaxKind.LocalDeclarationStatement, SyntaxKind.VariableDeclaration,
        SyntaxKind.VariableDeclarator, SyntaxKind.EqualsValueClause,
        SyntaxKind.PredefinedType, SyntaxKind.IdentifierName, SyntaxKind.QualifiedName,
        SyntaxKind.AliasQualifiedName,

        // Literały, nawiasy i rzutowania liczbowe.
        SyntaxKind.NumericLiteralExpression, SyntaxKind.TrueLiteralExpression, SyntaxKind.FalseLiteralExpression,
        SyntaxKind.ParenthesizedExpression, SyntaxKind.CastExpression,

        // Przypisania, inkrementacja i dekrementacja.
        SyntaxKind.ExpressionStatement, SyntaxKind.SimpleAssignmentExpression,
        SyntaxKind.AddAssignmentExpression, SyntaxKind.SubtractAssignmentExpression,
        SyntaxKind.MultiplyAssignmentExpression, SyntaxKind.DivideAssignmentExpression,
        SyntaxKind.ModuloAssignmentExpression, SyntaxKind.PreIncrementExpression,
        SyntaxKind.PreDecrementExpression, SyntaxKind.PostIncrementExpression,
        SyntaxKind.PostDecrementExpression,

        // Arytmetyka, porównania i operatory logiczne.
        SyntaxKind.AddExpression, SyntaxKind.SubtractExpression, SyntaxKind.MultiplyExpression,
        SyntaxKind.DivideExpression, SyntaxKind.ModuloExpression, SyntaxKind.UnaryPlusExpression,
        SyntaxKind.UnaryMinusExpression, SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression,
        SyntaxKind.LessThanExpression, SyntaxKind.LessThanOrEqualExpression,
        SyntaxKind.GreaterThanExpression, SyntaxKind.GreaterThanOrEqualExpression,
        SyntaxKind.LogicalNotExpression, SyntaxKind.LogicalAndExpression, SyntaxKind.LogicalOrExpression
    };

    /// <summary>Sprawdza ciało blokowe lub wyrażeniowe i zwraca pierwszy wykryty błąd.</summary>
    public static Result Validate(MethodDeclarationSyntax method, SemanticModel model)
    {
        SyntaxNode? body = method.Body;
        body ??= method.ExpressionBody;

        if (body is null)
        {
            return AnalysisError.At(method, "The method must have a body.");
        }

        // Węzły tworzenia wyjątku sprawdza osobno walidacja instrukcji throw.
        foreach (var node in body.DescendantNodesAndSelf(node => node is not ThrowStatementSyntax))
        {
            if (node is ThrowStatementSyntax throwStatement)
            {
                var throwResult = ValidateThrow(throwStatement, model);
                if (throwResult is Result.Failure)
                {
                    return throwResult;
                }

                continue;
            }

            if (!SupportedSyntax.Contains(node.Kind()))
            {
                return AnalysisError.At(node, $"Unsupported C# construct: {node.Kind()}.");
            }

            if (node is VariableDeclaratorSyntax variable)
            {
                if (model.GetDeclaredSymbol(variable) is not ILocalSymbol local)
                {
                    return AnalysisError.At(variable, "Cannot resolve the local variable.");
                }

                if (local.RefKind != RefKind.None || !MethodAnalyzer.IsSupportedType(local.Type))
                {
                    return AnalysisError.At(variable,
                        $"Local variable '{local.Name}' must be bool, int, long, float or double and passed by value.");
                }
            }

            if (node is IdentifierNameSyntax identifier &&
                model.GetSymbolInfo(identifier).Symbol is IFieldSymbol or IPropertySymbol or IEventSymbol)
            {
                return AnalysisError.At(identifier, "Access to fields, properties and events is unsupported.");
            }

            if (node is CastExpressionSyntax or LiteralExpressionSyntax)
            {
                var expression = (ExpressionSyntax)node;
                var type = model.GetTypeInfo(expression).Type;
                if (!MethodAnalyzer.IsSupportedType(type) && !IsSignedMinimumLiteral(expression, model))
                {
                    return AnalysisError.At(expression, $"Unsupported expression type: {type}.");
                }
            }
        }

        return new Result.Success();
    }

    /// <summary>Rozpoznaje literał użyty pod minusem jednoargumentowym do zapisania minimum typu <c>int</c> lub <c>long</c>.</summary>
    private static bool IsSignedMinimumLiteral(ExpressionSyntax expression, SemanticModel model)
    {
        // Przy tych wartościach Roslyn przypisuje samemu literałowi typ uint lub ulong.
        if (expression is not LiteralExpressionSyntax ||
            expression.Parent is not PrefixUnaryExpressionSyntax minus ||
            !minus.IsKind(SyntaxKind.UnaryMinusExpression))
        {
            return false;
        }

        var constant = model.GetConstantValue(minus);
        return constant.HasValue && constant.Value is int.MinValue or long.MinValue;
    }

    /// <summary>Sprawdza, czy <see langword="throw"/> tworzy wyjątek .NET z literałami tekstowymi jako ewentualnymi argumentami.</summary>
    private static Result ValidateThrow(ThrowStatementSyntax statement, SemanticModel model)
    {
        if (statement.Expression is not ObjectCreationExpressionSyntax creation ||
            creation.Initializer is not null ||
            model.GetTypeInfo(creation).Type is not INamedTypeSymbol exceptionType ||
            !IsRuntimeException(exceptionType, model.Compilation))
        {
            return AnalysisError.At(statement, "Use 'throw new' with a .NET exception type.");
        }

        if (creation.ArgumentList is ArgumentListSyntax argumentList)
        {
            foreach (var argument in argumentList.Arguments)
            {
                if (!argument.Expression.IsKind(SyntaxKind.StringLiteralExpression))
                {
                    return AnalysisError.At(argument, "Exception constructor arguments must be string literals.");
                }
            }
        }

        return new Result.Success();
    }

    /// <summary>Sprawdza, czy typ wyjątku z biblioteki .NET należy do hierarchii <see cref="Exception"/>.</summary>
    private static bool IsRuntimeException(INamedTypeSymbol type, Compilation compilation)
    {
        if (SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly))
        {
            return false;
        }

        var coreLibrary = compilation.GetSpecialType(SpecialType.System_Object).ContainingAssembly;
        var exception = coreLibrary.GetTypeByMetadataName("System.Exception");
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, exception))
            {
                return true;
            }
        }

        return false;
    }
}
