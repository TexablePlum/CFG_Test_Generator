using CfgTestGenerator.Analysis;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CfgTestGenerator.Tests;

public sealed class ControlFlowTracerTests
{
    [Theory]
    [InlineData(0, 0, 3)]
    [InlineData(1, 1, 2)]
    [InlineData(2, 1, 2)]
    public void Trace_FollowsTheBranchForTheGivenArgument(int argument, int expectedValue, int returnNode)
    {
        var trace = (ControlFlowTrace)TraceMethod(
            "static int Score(int x) { if (x > 0) return 1; return 0; }", argument);

        var branch = expectedValue == 1 ? ControlFlowEdgeKind.True : ControlFlowEdgeKind.False;
        Assert.Equal(expectedValue, trace.ReturnValue);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, returnNode, branch),
                new ControlFlowEdge(returnNode, 4, ControlFlowEdgeKind.Return)
            },
            trace.Edges);
    }

    [Fact]
    public void Trace_SkipsTheRightOperandWhenTheLeftOperandIsFalse()
    {
        var trace = (ControlFlowTrace)TraceMethod(
            "static int Score(int x) { if (x != 0 && x < 3) return x; return -1; }", 0);

        Assert.Equal(-1, trace.ReturnValue);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 4, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.Return)
            },
            trace.Edges);
    }

    [Fact]
    public void Trace_ReturnsTheParameterFromAnExpressionBodiedMethod()
    {
        var trace = (ControlFlowTrace)TraceMethod(
            "static System.Int32 Echo(System.Int32 x) => (x);", int.MinValue);

        Assert.Equal(int.MinValue, trace.ReturnValue);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Return)
            },
            trace.Edges);
    }

    [Theory]
    [InlineData("static int Score(long x) => 1;", 0)]
    [InlineData("static int Score(int x) { x++; return x; }", 0)]
    [InlineData("static int Score(int x) { while (x == 0) { } return x; }", 0)]
    public void Trace_ReportsUnsupportedExecution(string declaration, int argument)
    {
        var result = TraceMethod(declaration, argument);

        var failure = Assert.IsType<Result<ControlFlowTrace>.Failure>(result);
        Assert.IsType<TraceError>(failure.Error);
    }

    private static Result<ControlFlowTrace> TraceMethod(string declaration, int argument)
    {
        var tree = CSharpSyntaxTree.ParseText($"class Sample {{ {declaration} }}", path: "Sample.cs");
        var method = Assert.Single(tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>());
        var model = (SemanticModel)MethodAnalyzer.AnalyzeWithModel(method);
        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        return ControlFlowTracer.Trace(method, model, graph, argument);
    }
}
