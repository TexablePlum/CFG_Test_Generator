using CfgTestGenerator.Analysis;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Coverage;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CfgTestGenerator.Tests;

public sealed class EdgeCoverageTests
{
    [Theory]
    [InlineData(2, 3)]
    [InlineData(0, 5)]
    public void Measure_CountsDistinctEdgesAcrossTraces(int secondArgument, int expectedCoveredEdges)
    {
        var coverage = Measure("static int Score(int x) { if (x > 0) return 1; return 0; }", 1, secondArgument);

        Assert.Equal(new EdgeCoverage(expectedCoveredEdges, 5), coverage);
    }

    [Fact]
    public void Measure_CountsTrueAndFalseEdgesWithTheSameEndpointsSeparately()
    {
        var coverage = Measure("static int Score(int x) { if (x > 0) { } return 0; }", 0, 1);

        Assert.Equal(new EdgeCoverage(4, 4), coverage);
    }

    private static EdgeCoverage Measure(string declaration, params int[] arguments)
    {
        var tree = CSharpSyntaxTree.ParseText($"class Sample {{ {declaration} }}", path: "Sample.cs");
        var method = Assert.Single(tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>());
        var model = (SemanticModel)MethodAnalyzer.AnalyzeWithModel(method);
        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        var traces = new List<ControlFlowTrace>();
        foreach (var argument in arguments)
        {
            traces.Add((ControlFlowTrace)ControlFlowTracer.Trace(method, model, graph, new object[] { argument }));
        }

        return EdgeCoverage.Measure(graph, traces);
    }
}
