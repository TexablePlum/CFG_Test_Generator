using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Analysis;

/// <summary>Sprawdza poprawność metody i zgodność z zakresem obsługiwanym przez generator.</summary>
internal static class MethodAnalyzer
{
    /// <summary>Zwraca wynik walidacji wybranej metody.</summary>
    public static Result Analyze(MethodDeclarationSyntax method)
    {
        var result = AnalyzeWithModel(method);
        if (result is Result<SemanticModel>.Failure failure)
        {
            return failure.Error;
        }

        return new Result.Success();
    }

    /// <summary>Tworzy model semantyczny i zwraca go po sprawdzeniu diagnostyki Roslyna, sygnatury i ciała metody.</summary>
    public static Result<SemanticModel> AnalyzeWithModel(MethodDeclarationSyntax method)
    {
        var syntaxTree = method.SyntaxTree;
        var compilationResult = CreateCompilation(new[] { syntaxTree });
        if (compilationResult is Result<CSharpCompilation>.Failure compilationFailure)
        {
            return compilationFailure.Error;
        }

        var compilation = (CSharpCompilation)compilationResult;
        var model = compilation.GetSemanticModel(syntaxTree);

        foreach (var diagnostic in model.GetDiagnostics(method.Span))
        {
            if (diagnostic.Severity == DiagnosticSeverity.Error)
            {
                return new AnalysisError(diagnostic.ToString(), diagnostic.Location);
            }
        }

        if (model.GetDeclaredSymbol(method) is not IMethodSymbol symbol)
        {
            return AnalysisError.At(method, "Cannot resolve the method declaration.");
        }

        if (!symbol.IsStatic || symbol.IsAsync || symbol.IsGenericMethod)
        {
            return AnalysisError.At(method, "Only static, non-generic, synchronous methods are supported.");
        }

        if (symbol.IsVararg)
        {
            return AnalysisError.At(method.ParameterList, "Variable argument lists (__arglist) are unsupported.");
        }

        if (symbol.RefKind != RefKind.None || !IsSupportedType(symbol.ReturnType))
        {
            return AnalysisError.At(method.ReturnType, "The return type must be bool, int, long, float or double, returned by value.");
        }

        for (var index = 0; index < symbol.Parameters.Length; index++)
        {
            var parameter = symbol.Parameters[index];
            if (parameter.RefKind != RefKind.None || !IsSupportedType(parameter.Type))
            {
                return AnalysisError.At(method.ParameterList.Parameters[index],
                    $"Parameter '{parameter.Name}' must be bool, int, long, float or double, passed by value.");
            }
        }

        var validation = MethodBodyValidator.Validate(method, model);
        if (validation is Result.Failure failure)
        {
            return failure.Error;
        }

        return model;
    }

    /// <summary>Tworzy kompilację źródeł C# z odwołaniami do bibliotek .NET.</summary>
    internal static Result<CSharpCompilation> CreateCompilation(IEnumerable<SyntaxTree> syntaxTrees)
    {
        var runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location);
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is not string platformAssemblies ||
            string.IsNullOrEmpty(runtimeDirectory))
        {
            return new AnalysisError("Cannot locate the .NET runtime assemblies for source analysis.", Location.None);
        }

        var references = new List<MetadataReference>();
        foreach (var path in platformAssemblies.Split(Path.PathSeparator))
        {
            if (Path.GetDirectoryName(path) == runtimeDirectory)
            {
                references.Add(MetadataReference.CreateFromFile(path));
            }
        }

        return CSharpCompilation.Create("MethodAnalysis", syntaxTrees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    /// <summary>Sprawdza, czy symbol reprezentuje typ <c>bool</c>, <c>int</c>, <c>long</c>, <c>float</c> lub <c>double</c>.</summary>
    internal static bool IsSupportedType(ITypeSymbol? type)
    {
        return type?.SpecialType is SpecialType.System_Boolean
            or SpecialType.System_Int32
            or SpecialType.System_Int64
            or SpecialType.System_Single
            or SpecialType.System_Double;
    }
}
