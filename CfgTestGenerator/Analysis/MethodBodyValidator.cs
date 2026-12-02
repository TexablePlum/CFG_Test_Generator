using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Analysis;

internal static class MethodBodyValidator
{
    private static readonly HashSet<SyntaxKind> SupportedSyntax = new()
    {
        // Statements and method bodies
        SyntaxKind.Block, SyntaxKind.ArrowExpressionClause, SyntaxKind.EmptyStatement,
        SyntaxKind.IfStatement, SyntaxKind.ElseClause,
        SyntaxKind.ForStatement, SyntaxKind.WhileStatement, SyntaxKind.DoStatement,
        SyntaxKind.BreakStatement, SyntaxKind.ContinueStatement, SyntaxKind.ReturnStatement,

        // Local declarations and names
        SyntaxKind.LocalDeclarationStatement, SyntaxKind.VariableDeclaration,
        SyntaxKind.VariableDeclarator, SyntaxKind.EqualsValueClause,
        SyntaxKind.PredefinedType, SyntaxKind.IdentifierName, SyntaxKind.QualifiedName,
        SyntaxKind.AliasQualifiedName,

        // Literals, grouping and numeric casts
        SyntaxKind.NumericLiteralExpression, SyntaxKind.TrueLiteralExpression, SyntaxKind.FalseLiteralExpression,
        SyntaxKind.ParenthesizedExpression, SyntaxKind.CastExpression,

        // Value updates
        SyntaxKind.ExpressionStatement, SyntaxKind.SimpleAssignmentExpression,
        SyntaxKind.AddAssignmentExpression, SyntaxKind.SubtractAssignmentExpression,
        SyntaxKind.MultiplyAssignmentExpression, SyntaxKind.DivideAssignmentExpression,
        SyntaxKind.ModuloAssignmentExpression, SyntaxKind.PreIncrementExpression,
        SyntaxKind.PreDecrementExpression, SyntaxKind.PostIncrementExpression,
        SyntaxKind.PostDecrementExpression,

        // Arithmetic, comparisons and short-circuit logic
        SyntaxKind.AddExpression, SyntaxKind.SubtractExpression, SyntaxKind.MultiplyExpression,
        SyntaxKind.DivideExpression, SyntaxKind.ModuloExpression, SyntaxKind.UnaryPlusExpression,
        SyntaxKind.UnaryMinusExpression, SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression,
        SyntaxKind.LessThanExpression, SyntaxKind.LessThanOrEqualExpression,
        SyntaxKind.GreaterThanExpression, SyntaxKind.GreaterThanOrEqualExpression,
        SyntaxKind.LogicalNotExpression, SyntaxKind.LogicalAndExpression, SyntaxKind.LogicalOrExpression
    };

    public static Result Validate(MethodDeclarationSyntax method, SemanticModel model)
    {
        SyntaxNode? body = method.Body;
        body ??= method.ExpressionBody;

        if (body is null)
        {
            return AnalysisError.At(method, "The method must have a body.");
        }

        // A throw statement has its own rules for constructing an exception.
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

    private static bool IsSignedMinimumLiteral(ExpressionSyntax expression, SemanticModel model)
    {
        // Roslyn types the digits before unary minus as uint or ulong for the signed minima.
        if (expression is not LiteralExpressionSyntax ||
            expression.Parent is not PrefixUnaryExpressionSyntax minus ||
            !minus.IsKind(SyntaxKind.UnaryMinusExpression))
        {
            return false;
        }

        var constant = model.GetConstantValue(minus);
        return constant.HasValue && constant.Value is int.MinValue or long.MinValue;
    }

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
