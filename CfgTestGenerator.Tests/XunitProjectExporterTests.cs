using System.Xml.Linq;
using CfgTestGenerator.Analysis;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Coverage;
using CfgTestGenerator.Generation;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CfgTestGenerator.Tests;

public sealed class XunitProjectExporterTests
{
    [Fact]
    public void Export_LinksTheOriginalSourceAndWritesTheSelectedCases()
    {
        var directory = Directory.CreateTempSubdirectory("CfgExport-");
        try
        {
            var sourcePath = Path.Combine(directory.FullName, "Source.cs");
            File.WriteAllText(sourcePath, """
                namespace Demo;

                static class Outer
                {
                    private static class Inner
                    {
                        private static int Score(int x)
                        {
                            if (x == 0) return 7;
                            return x;
                        }
                    }
                }
                """);

            var projectPath = (string)Export(sourcePath, directory.FullName);
            var projectDirectory = Path.GetDirectoryName(projectPath)!;
            var project = XDocument.Load(projectPath);
            var includes = project.Descendants("Compile").Select(item => (string?)item.Attribute("Include"));
            Assert.Contains(Path.GetRelativePath(projectDirectory, sourcePath), includes);
            var testsPath = Assert.Single(Directory.GetFiles(projectDirectory, "CfgTests_Score_*.cs"));
            Assert.Contains(Path.GetFileName(testsPath), includes);

            var tests = File.ReadAllText(testsPath);
            Assert.Contains("\"Demo.Outer+Inner\"", tests);
            Assert.Contains("new object[] { 0 }, 7, null", tests);
            Assert.Contains("new object[] { 1 }, 1, null", tests);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Export_PreservesAnExistingGeneratedProject()
    {
        var directory = Directory.CreateTempSubdirectory("CfgExport-");
        try
        {
            var sourcePath = Path.Combine(directory.FullName, "Source.cs");
            File.WriteAllText(sourcePath, "static class Sample { public static int Score(int x) => x; }");
            var projectPath = (string)Export(sourcePath, directory.FullName);
            var testsPath = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(projectPath)!, "CfgTests_Score_*.cs"));
            File.WriteAllText(testsPath, "Existing contents");

            var result = Export(sourcePath, directory.FullName);

            Assert.Equal(projectPath, (string)result);
            Assert.Equal("Existing contents", File.ReadAllText(testsPath));
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(projectPath)!, "CfgTests_*.cs"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Export_WritesOverloadsSeparatelyAndAddsTestsFromAnotherFile()
    {
        var directory = Directory.CreateTempSubdirectory("CfgExport-");
        try
        {
            var sourcePath = Path.Combine(directory.FullName, "Source.cs");
            var otherPath = Path.Combine(directory.FullName, "Other.cs");
            File.WriteAllText(sourcePath, """
                static class Sample
                {
                    public static int Score(int x) => x;
                    public static long Score(long x) => x;
                }
                """);
            File.WriteAllText(otherPath, "static class Other { public static bool Flag() => true; }");
            var projectPath = (string)Export(sourcePath, directory.FullName);
            var projectDirectory = Path.GetDirectoryName(projectPath)!;
            var overloads = Directory.GetFiles(projectDirectory, "CfgTests_Score_*.cs");
            Assert.Equal(2, overloads.Length);
            var contents = overloads.Select(File.ReadAllText).ToArray();
            Assert.Contains(contents, text => text.Contains("typeof(global::System.Int32)", StringComparison.Ordinal));
            Assert.Contains(contents, text => text.Contains("typeof(global::System.Int64)", StringComparison.Ordinal));

            Assert.Equal(projectPath, (string)Export(otherPath, directory.FullName));

            var includes = XDocument.Load(projectPath).Descendants("Compile")
                .Select(item => (string)item.Attribute("Include")!).ToArray();
            Assert.Equal(5, includes.Length);
            Assert.Single(includes, path => path == Path.GetRelativePath(projectDirectory, sourcePath));
            Assert.Single(includes, path => path == Path.GetRelativePath(projectDirectory, otherPath));
            Assert.Single(Directory.GetFiles(projectDirectory, "CfgTests_Flag_*.cs"));
            Assert.Equal(contents, overloads.Select(File.ReadAllText).ToArray());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Export_LeavesTheExistingProjectIntactWhenSourcesConflict()
    {
        var directory = Directory.CreateTempSubdirectory("CfgExport-");
        try
        {
            var sourcePath = Path.Combine(directory.FullName, "Source.cs");
            var otherPath = Path.Combine(directory.FullName, "Other.cs");
            File.WriteAllText(sourcePath, "static class Sample { public static int Score(int x) => x; }");
            File.WriteAllText(otherPath, "static class Sample { public static int Other(int x) => x; }");
            var projectPath = (string)Export(sourcePath, directory.FullName);
            var previousProject = File.ReadAllText(projectPath);

            var result = Export(otherPath, directory.FullName);

            var failure = Assert.IsType<Result<string>.Failure>(result);
            Assert.IsType<TestExportError>(failure.Error);
            Assert.Equal(previousProject, File.ReadAllText(projectPath));
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(projectPath)!, "CfgTests_*.cs"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Export_AddsNewMethodsToALegacyProjectAndKeepsItsExistingTests()
    {
        var directory = Directory.CreateTempSubdirectory("CfgExport-");
        try
        {
            var sourcePath = Path.Combine(directory.FullName, "Source.cs");
            File.WriteAllText(sourcePath, """
                static class Sample
                {
                    public static int Score(int x) => x;
                    public static long Score(long x) => x;
                }
                """);
            var projectPath = (string)Export(sourcePath, directory.FullName, 0);
            var projectDirectory = Path.GetDirectoryName(projectPath)!;
            var firstTestPath = Assert.Single(Directory.GetFiles(projectDirectory, "CfgTests_*.cs"));
            var legacyTestPath = Path.Combine(projectDirectory, "RegressionTests.cs");
            var legacyTests = File.ReadAllText(firstTestPath).Replace(
                Path.GetFileNameWithoutExtension(firstTestPath), "CfgGeneratedRegressionTests", StringComparison.Ordinal);
            File.WriteAllText(legacyTestPath, legacyTests);
            File.Delete(firstTestPath);
            var project = XDocument.Load(projectPath);
            project.Descendants("CfgTestGeneratorFormat").Remove();
            project.Descendants("ItemGroup").Attributes("Label").Remove();
            var testInclude = Assert.Single(project.Descendants("Compile"), item =>
                (string?)item.Attribute("Include") == Path.GetFileName(firstTestPath));
            testInclude.Parent!.Remove();
            var sourceGroup = Assert.Single(project.Descendants("Compile")).Parent!;
            sourceGroup.Add(new XElement("Compile", new XAttribute("Include", Path.GetFileName(legacyTestPath))));
            project.Save(projectPath);

            Assert.Equal(projectPath, (string)Export(sourcePath, directory.FullName));

            var addedTestPath = Assert.Single(Directory.GetFiles(projectDirectory, "CfgTests_Score_*.cs"));
            Assert.Contains("typeof(global::System.Int64)", File.ReadAllText(addedTestPath));
            Assert.Equal(legacyTests, File.ReadAllText(legacyTestPath));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Result<string> Export(string sourcePath, string destination, params int[] methodIndices)
    {
        var source = (CSharpSourceFile)CSharpSourceFile.Read(sourcePath);
        var methods = methodIndices.Length == 0 ? source.Methods : methodIndices.Select(index => source.Methods[index]);
        var suites = new List<TestSuite>();
        foreach (var method in methods)
        {
            var model = (SemanticModel)MethodAnalyzer.AnalyzeWithModel(method);
            var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
            var inputs = (List<TracedInput>)CoverageInputSelector.Select(method, model, graph);
            suites.Add((TestSuite)TestSuiteBuilder.Build(method, model, inputs));
        }

        return TestProjectExporter.Export(new XunitProjectFormat(), suites, destination);
    }
}
