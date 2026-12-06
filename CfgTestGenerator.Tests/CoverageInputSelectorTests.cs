using CfgTestGenerator.Analysis;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Coverage;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CfgTestGenerator.Tests;

public sealed class CoverageInputSelectorTests
{
    [Theory]
    [InlineData("x > 500", 501)]
    [InlineData("x < -500", -501)]
    [InlineData("x == -2147483648", int.MinValue)]
    [InlineData("x == 2147483647", int.MaxValue)]
    public void Select_FindsInputsAroundThresholds(string condition, int expectedArgument)
    {
        var (method, model, graph) = ReadMethod(
            $"static int Score(int x) {{ if ({condition}) return 1; return 0; }}");

        var inputs = (List<TracedInput>)CoverageInputSelector.Select(method, model, graph);

        Assert.Equal(new[] { 0, expectedArgument }, inputs.Select(input => (int)Assert.Single(input.Arguments)));
        Assert.Equal(new EdgeCoverage(5, 5), EdgeCoverage.Measure(graph, inputs.Select(input => input.Trace)));
    }

    [Fact]
    public void Select_UsesDifferentInputsForBothOutcomesOfTheRightOperand()
    {
        var (method, model, graph) = ReadMethod(
            "static int Score(int x) { if (x > 100 && x < 102) return 1; return 0; }");

        var inputs = (List<TracedInput>)CoverageInputSelector.Select(method, model, graph);

        Assert.Equal(new[] { 0, 101, 102 }, inputs.Select(input => (int)Assert.Single(input.Arguments)));
        Assert.Equal(new EdgeCoverage(7, 7), EdgeCoverage.Measure(graph, inputs.Select(input => input.Trace)));
    }

    [Fact]
    public void Select_StopsAfterTheCandidatesWhenAnEdgeRemainsUncovered()
    {
        var (method, model, graph) = ReadMethod(
            "static int Score(int x) { if (x < -2147483648) return 1; return 0; }");

        var inputs = (List<TracedInput>)CoverageInputSelector.Select(method, model, graph);

        var input = Assert.Single(inputs);
        Assert.Equal(0, Assert.Single(input.Arguments));
        Assert.Equal(new EdgeCoverage(3, 5), EdgeCoverage.Measure(graph, inputs.Select(item => item.Trace)));
    }

    [Fact]
    public void Select_RetainsCasesEndingInAnException()
    {
        var (method, model, graph) = ReadMethod(
            "static int Score(int x) { if (x == 0) return 0; throw new System.InvalidOperationException(); }");

        var inputs = (List<TracedInput>)CoverageInputSelector.Select(method, model, graph);

        var throwing = Assert.Single(inputs, input => input.Trace.Outcome is ExecutionOutcome.Threw);
        Assert.Equal(1, Assert.Single(throwing.Arguments));
        Assert.Equal(new EdgeCoverage(5, 5), EdgeCoverage.Measure(graph, inputs.Select(input => input.Trace)));
    }

    [Fact]
    public void Select_CombinesBooleanAndFloatingPointArguments()
    {
        var (method, model, graph) = ReadMethod(
            "static bool Score(bool enabled, double x) => enabled && x > 0.5;");

        var inputs = (List<TracedInput>)CoverageInputSelector.Select(method, model, graph);

        Assert.Equal(3, inputs.Count);
        Assert.Contains(inputs, input => input.Arguments[0] is true && (double)input.Arguments[1] > 0.5);
        Assert.Equal(graph.Edges.Count, EdgeCoverage.Measure(graph, inputs.Select(input => input.Trace)).CoveredEdges);
    }

    private static (MethodDeclarationSyntax Method, SemanticModel Model, ControlFlowGraph Graph) ReadMethod(
        string declaration)
    {
        var tree = CSharpSyntaxTree.ParseText($"class Sample {{ {declaration} }}", path: "Sample.cs");
        var method = Assert.Single(tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>());
        var model = (SemanticModel)MethodAnalyzer.AnalyzeWithModel(method);
        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        return (method, model, graph);
    }
}
