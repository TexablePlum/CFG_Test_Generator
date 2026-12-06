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
            Assert.Contains("RegressionTests.cs", includes);

            var tests = File.ReadAllText(Path.Combine(projectDirectory, "RegressionTests.cs"));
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
            var testsPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "RegressionTests.cs");
            File.WriteAllText(testsPath, "Existing contents");

            var result = Export(sourcePath, directory.FullName);

            var failure = Assert.IsType<Result<string>.Failure>(result);
            Assert.IsType<TestExportError>(failure.Error);
            Assert.Equal("Existing contents", File.ReadAllText(testsPath));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Result<string> Export(string sourcePath, string destination)
    {
        var source = (CSharpSourceFile)CSharpSourceFile.Read(sourcePath);
        var method = Assert.Single(source.Methods);
        var model = (SemanticModel)MethodAnalyzer.AnalyzeWithModel(method);
        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        var inputs = (List<TracedInput>)CoverageInputSelector.Select(method, model, graph);
        var suite = (TestSuite)TestSuiteBuilder.Build(method, model, inputs);

        return TestProjectExporter.Export(new XunitProjectFormat(), suite, destination);
    }
}
