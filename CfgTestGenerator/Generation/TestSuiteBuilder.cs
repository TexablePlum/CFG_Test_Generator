using CfgTestGenerator.Common;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Generation;

/// <summary>Przygotowuje opis testów na podstawie analizy metody i wybranych przebiegów.</summary>
internal static class TestSuiteBuilder
{
    /// <summary>Sprawdza możliwość kompilacji pliku jako biblioteki i tworzy zestaw testów z wybranych przebiegów.</summary>
    public static Result<TestSuite> Build(
        MethodDeclarationSyntax method,
        SemanticModel model,
        IReadOnlyList<TracedInput> inputs)
    {
        if (model.GetDeclaredSymbol(method) is not IMethodSymbol symbol)
        {
            return new TestExportError("Cannot resolve the method for test export.");
        }

        var typeNameResult = GetContainingTypeName(symbol);
        if (typeNameResult is Result<string>.Failure typeFailure)
        {
            return typeFailure.Error;
        }

        var sourceError = model.Compilation.GetDiagnostics()
            .FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        if (sourceError is not null)
        {
            return new TestExportError($"The source file must compile as a library for test export. {sourceError}");
        }

        // Plik źródłowy i testy są kompilowane razem, więc klasa testowa musi mieć wolną nazwę w globalnej przestrzeni nazw.
        var className = "CfgGeneratedRegressionTests";
        while (model.Compilation.Assembly.GlobalNamespace.GetMembers(className).Any())
        {
            className += "_";
        }

        var cases = inputs
            .Select(input => new RegressionTestCase(input.Arguments, input.Trace.Outcome))
            .ToArray();

        var parameterTypes = symbol.Parameters
            .Select(parameter => PrimitiveTypes.RuntimeType(parameter.Type.SpecialType))
            .ToArray();
        return new TestSuite(method.SyntaxTree.FilePath, (string)typeNameResult, symbol.MetadataName,
            className, parameterTypes, cases);
    }

    /// <summary>Zwraca nazwę metadanych i odrzuca typy otaczające metodę, które są generyczne lub mają modyfikator <see langword="file"/>.</summary>
    private static Result<string> GetContainingTypeName(IMethodSymbol method)
    {
        for (var type = method.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.Arity != 0 || type.IsFileLocal)
            {
                return new TestExportError("Test export requires a non-generic containing type without the file modifier.");
            }
        }

        return PrimitiveTypes.MetadataName(method.ContainingType);
    }
}
