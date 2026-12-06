using CfgTestGenerator.Analysis;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CfgTestGenerator.Tests;

public sealed class ControlFlowGraphBuilderTests
{
    [Fact]
    public void Build_ConnectsLinearStatementsInExecutionOrder()
    {
        var method = ReadValidatedMethod("""
            static int Compute(int x)
            {
                int result = x + 1;
                result *= 2;
                return result;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[]
            {
                (0, ControlFlowNodeKind.Entry),
                (1, ControlFlowNodeKind.Statement),
                (2, ControlFlowNodeKind.Statement),
                (3, ControlFlowNodeKind.Return),
                (4, ControlFlowNodeKind.Exit)
            },
            graph.Nodes.Select(node => (node.Id, node.Kind)));
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Return)
            },
            graph.Edges);

        Assert.Same(method.Body!.Statements[0], graph.Nodes[1].Statement);
        Assert.Same(method.Body.Statements[1], graph.Nodes[2].Statement);
        Assert.Same(method.Body.Statements[2], graph.Nodes[3].Statement);
    }

    [Fact]
    public void Build_EndsThePathAtTheFirstReturn()
    {
        var method = ReadValidatedMethod("static int Compute(int x) { return x; x++; }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[] { ControlFlowNodeKind.Entry, ControlFlowNodeKind.Return, ControlFlowNodeKind.Exit },
            graph.Nodes.Select(node => node.Kind));
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Theory]
    [InlineData("static int Compute(int x) { if (x > 0) return 1; return 0; }")]
    [InlineData("static bool Compute(bool x, bool y) { return x && y; }")]
    [InlineData("static bool Compute(bool x, bool y) { return x || y; }")]
    [InlineData("static int Compute(int x) => x + 1;")]
    public void Build_RejectsMethodsOutsideTheCurrentScope(string declaration)
    {
        var method = ReadValidatedMethod(declaration);

        var result = ControlFlowGraphBuilder.Build(method);

        var failure = Assert.IsType<Result<ControlFlowGraph>.Failure>(result);
        Assert.IsType<GraphBuildError>(failure.Error);
    }

    private static MethodDeclarationSyntax ReadValidatedMethod(string declaration)
    {
        var tree = CSharpSyntaxTree.ParseText($"class Sample {{ {declaration} }}", path: "Sample.cs");
        var method = Assert.Single(tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>());
        Assert.IsType<Result.Success>(MethodAnalyzer.Analyze(method));
        return method;
    }
}
