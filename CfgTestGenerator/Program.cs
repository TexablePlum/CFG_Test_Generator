using System.Globalization;
using CfgTestGenerator.Analysis;
using CfgTestGenerator.Cli;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Coverage;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage: CfgTestGenerator <source.cs> [int-argument ...]");
            return 1;
        }

        var arguments = new List<int>();
        for (var index = 1; index < args.Length; index++)
        {
            if (!int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out var argument))
            {
                Console.Error.WriteLine($"Trace argument {index} must be a 32-bit integer.");
                return 1;
            }

            arguments.Add(argument);
        }

        var sourceResult = CSharpSourceFile.Read(args[0]);
        if (sourceResult is Result<CSharpSourceFile>.Failure readFailure)
        {
            Console.Error.WriteLine(readFailure.Error.Message);
            return 1;
        }

        var source = (CSharpSourceFile)sourceResult;
        var selectionResult = MethodSelection.Select(source.Methods);
        if (selectionResult is Result<MethodDeclarationSyntax>.Failure selectionFailure)
        {
            Console.Error.WriteLine(selectionFailure.Error.Message);
            return 1;
        }

        var selectedMethod = (MethodDeclarationSyntax)selectionResult;
        var analysisResult = MethodAnalyzer.AnalyzeWithModel(selectedMethod);
        if (analysisResult is Result<SemanticModel>.Failure analysisFailure)
        {
            Console.Error.WriteLine(analysisFailure.Error.Message);
            return 1;
        }

        var graphResult = ControlFlowGraphBuilder.Build(selectedMethod);
        if (graphResult is Result<ControlFlowGraph>.Failure graphFailure)
        {
            Console.Error.WriteLine(graphFailure.Error.Message);
            return 1;
        }

        var graph = (ControlFlowGraph)graphResult;
        Console.WriteLine($"Validated method: {MethodSelection.Describe(selectedMethod)}");
        Console.WriteLine($"CFG contains {graph.Nodes.Count} nodes and {graph.Edges.Count} edges.");
        if (arguments.Count == 0)
        {
            return 0;
        }

        return TraceArguments(selectedMethod, (SemanticModel)analysisResult, graph, arguments);
    }

    private static int TraceArguments(
        MethodDeclarationSyntax method,
        SemanticModel model,
        ControlFlowGraph graph,
        IReadOnlyList<int> arguments)
    {
        var traces = new List<ControlFlowTrace>();
        foreach (var argument in arguments)
        {
            var traceResult = ControlFlowTracer.Trace(method, model, graph, argument);
            if (traceResult is Result<ControlFlowTrace>.Failure traceFailure)
            {
                Console.Error.WriteLine($"Argument {argument}: {traceFailure.Error.Message}");
                return 1;
            }

            var trace = (ControlFlowTrace)traceResult;
            traces.Add(trace);
            Console.WriteLine($"Argument = {argument}");
            Console.WriteLine($"Return value = {trace.ReturnValue}");
            Console.WriteLine("Visited edges");
            foreach (var edge in trace.Edges)
            {
                Console.WriteLine($"  {edge.FromId} -> {edge.ToId} ({edge.Kind})");
            }
        }

        var coverage = EdgeCoverage.Measure(graph, traces);
        Console.WriteLine($"Edge coverage = {coverage.CoveredEdges}/{coverage.TotalEdges}");
        return 0;
    }
}
