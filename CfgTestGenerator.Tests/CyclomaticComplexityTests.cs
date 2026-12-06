using CfgTestGenerator.Analysis;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Metrics;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CfgTestGenerator.Tests;

public sealed class CyclomaticComplexityTests
{
    [Theory]
    [InlineData("static int Value(int x) => x;", 1)]
    [InlineData("static int Value(int x) { if (x > 0) { } return x; }", 2)]
    [InlineData("static int Value(int x) { if (x > 0 && x < 5) return x; return 0; }", 3)]
    [InlineData("static int CountDown(int x) { while (x > 0) x--; return x; }", 2)]
    public void Measure_CountsGraphBranches(string declaration, int expected)
    {
        var graph = BuildGraph(declaration);

        Assert.Equal(expected, CyclomaticComplexity.Measure(graph));
    }

    [Fact]
    public void Measure_IgnoresTheDisconnectedExitOfAnInfiniteLoop()
    {
        var graph = BuildGraph("static int Spin() { for (;;) { } }");

        Assert.Equal(2, CyclomaticComplexity.Measure(graph));
    }

    private static ControlFlowGraph BuildGraph(string declaration)
    {
        var tree = CSharpSyntaxTree.ParseText($"class Sample {{ {declaration} }}", path: "Sample.cs");
        var method = Assert.Single(tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>());
        Assert.IsType<Result.Success>(MethodAnalyzer.Analyze(method));

        return (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
    }
}
