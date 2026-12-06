using System.Text;
using System.Xml.Linq;
using CfgTestGenerator.Common;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Generation;

/// <summary>Zapisuje projekt xUnit wywołujący metodę z oryginalnego pliku źródłowego.</summary>
internal static class XunitProjectExporter
{
    private const string ProjectName = "CfgGeneratedTests";
    private const string ProjectFileName = ProjectName + ".csproj";
    private const string TestFileName = "RegressionTests.cs";

    public static Result<string> Export(
        MethodDeclarationSyntax method,
        SemanticModel model,
        IReadOnlyList<TracedInput> inputs,
        string outputDirectory)
    {
        if (model.GetDeclaredSymbol(method) is not IMethodSymbol symbol)
        {
            return new XunitExportError("Cannot resolve the method for xUnit export.");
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
            return new XunitExportError($"The source file must compile as a library for xUnit export. {sourceError}");
        }

        var className = "CfgGeneratedRegressionTests";
        while (model.Compilation.Assembly.GlobalNamespace.GetMembers(className).Any())
        {
            className += "_";
        }

        try
        {
            var root = Path.GetFullPath(outputDirectory);
            var projectDirectory = Path.Combine(root, ProjectName);
            if (Directory.Exists(projectDirectory) || File.Exists(projectDirectory))
            {
                return new XunitExportError($"The xUnit project path already exists: {projectDirectory}");
            }

            var sourcePath = Path.GetFullPath(method.SyntaxTree.FilePath);
            var relativeSourcePath = Path.GetRelativePath(projectDirectory, sourcePath);
            var project = CreateProject(relativeSourcePath);
            var tests = CreateTests(className, (string)typeNameResult, symbol.MetadataName, inputs);
            SaveProject(root, projectDirectory, project, tests);
            return Path.Combine(projectDirectory, ProjectFileName);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new XunitExportError($"Cannot save the xUnit project: {exception.Message}");
        }
    }

    private static Result<string> GetContainingTypeName(IMethodSymbol method)
    {
        var containingTypes = new Stack<string>();
        for (var type = method.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.Arity != 0 || type.IsFileLocal)
            {
                return new XunitExportError("xUnit export requires a non-generic containing type without the file modifier.");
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

    private static string CreateProject(string sourcePath)
    {
        var escapedPath = new StringBuilder();
        foreach (var character in sourcePath)
        {
            if (character is '%' or '$' or '@' or '(' or ')' or '\'' or ';' or '?' or '*')
            {
                escapedPath.Append('%').Append(((int)character).ToString("X2"));
            }
            else
            {
                escapedPath.Append(character);
            }
        }

        var sourceItem = new XElement("Compile", new XAttribute("Include", escapedPath.ToString()));
        return $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <IsPackable>false</IsPackable>
                <IsTestProject>true</IsTestProject>
                <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
                <PackageReference Include="xunit" Version="2.9.3" />
                <PackageReference Include="xunit.runner.visualstudio" Version="3.1.5" PrivateAssets="all" />
              </ItemGroup>
              <ItemGroup>
                {{sourceItem}}
                <Compile Include="{{TestFileName}}" />
              </ItemGroup>
            </Project>
            """;
    }

    private static string CreateTests(string className, string typeName, string methodName, IReadOnlyList<TracedInput> inputs)
    {
        var cases = new StringBuilder();
        foreach (var input in inputs)
        {
            cases.AppendLine(FormattableString.Invariant($"    [InlineData({input.Argument}, {input.Trace.ReturnValue})]"));
        }

        var typeLiteral = SymbolDisplay.FormatLiteral(typeName, quote: true);
        var methodLiteral = SymbolDisplay.FormatLiteral(methodName, quote: true);
        return $$"""
            using System;
            using System.Reflection;
            using Xunit;

            public sealed class {{className}}
            {
                [Theory]
            {{cases.ToString().TrimEnd()}}
                public void ReturnsExpectedValue(int argument, int expected)
                {
                    var targetType = typeof({{className}}).Assembly.GetType({{typeLiteral}}, throwOnError: true)!;
                    var method = targetType.GetMethod(
                        {{methodLiteral}},
                        genericParameterCount: 0,
                        bindingAttr: BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
                        types: new[] { typeof(int) });

                    Assert.NotNull(method);
                    var target = method.CreateDelegate<Func<int, int>>();
                    Assert.Equal(expected, target(argument));
                }
            }
            """;
    }

    private static void SaveProject(string root, string projectDirectory, string project, string tests)
    {
        var stagingDirectory = Path.Combine(root, $".cfg-export-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDirectory);
        try
        {
            File.WriteAllText(Path.Combine(stagingDirectory, ProjectFileName), project);
            File.WriteAllText(Path.Combine(stagingDirectory, TestFileName), tests);
            Directory.Move(stagingDirectory, projectDirectory);
        }
        finally
        {
            if (Directory.Exists(stagingDirectory))
            {
                File.Delete(Path.Combine(stagingDirectory, ProjectFileName));
                File.Delete(Path.Combine(stagingDirectory, TestFileName));
                Directory.Delete(stagingDirectory);
            }
        }
    }
}
