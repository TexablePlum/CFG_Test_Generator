using CfgTestGenerator.Common;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Generation;

/// <summary>Przygotowuje opis testów na podstawie analizy metody i wybranych przebiegów.</summary>
internal static class TestSuiteBuilder
{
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

        var className = "CfgGeneratedRegressionTests";
        while (model.Compilation.Assembly.GlobalNamespace.GetMembers(className).Any())
        {
            className += "_";
        }

        var cases = inputs
            .Select(input => new RegressionTestCase(input.Argument, input.Trace.ReturnValue))
            .ToArray();

        return new TestSuite(method.SyntaxTree.FilePath, (string)typeNameResult, symbol.MetadataName, className, cases);
    }

    private static Result<string> GetContainingTypeName(IMethodSymbol method)
    {
        var containingTypes = new Stack<string>();
        for (var type = method.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.Arity != 0 || type.IsFileLocal)
            {
                return new TestExportError("Test export requires a non-generic containing type without the file modifier.");
            }

            containingTypes.Push(type.MetadataName);
        }

        var namespaces = new Stack<string>();
        for (var scope = method.ContainingNamespace; !scope.IsGlobalNamespace; scope = scope.ContainingNamespace)
        {
            namespaces.Push(scope.MetadataName);
        }

        var typeName = string.Join('+', containingTypes);
        if (namespaces.Count == 0)
        {
            return typeName;
        }

        return $"{string.Join('.', namespaces)}.{typeName}";
    }
}
