using System.Globalization;
using CfgTestGenerator.Analysis;
using CfgTestGenerator.Cli;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            Console.Error.WriteLine("Usage: CfgTestGenerator <source.cs> [int-argument]");
            return 1;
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
        if (args.Length == 1)
        {
            return 0;
        }

        if (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var argument))
        {
            Console.Error.WriteLine("The trace argument must be a 32-bit integer.");
            return 1;
        }

        var traceResult = ControlFlowTracer.Trace(selectedMethod, (SemanticModel)analysisResult, graph, argument);
        if (traceResult is Result<ControlFlowTrace>.Failure traceFailure)
        {
            Console.Error.WriteLine(traceFailure.Error.Message);
            return 1;
        }

        var trace = (ControlFlowTrace)traceResult;
        Console.WriteLine($"Return value = {trace.ReturnValue}");
        Console.WriteLine("Visited edges");
        foreach (var edge in trace.Edges)
        {
            Console.WriteLine($"  {edge.FromId} -> {edge.ToId} ({edge.Kind})");
        }

        return 0;
    }
}
