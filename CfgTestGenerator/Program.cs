using CfgTestGenerator.Analysis;
using CfgTestGenerator.Cli;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Usage: CfgTestGenerator <source.cs>");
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
        var analysisResult = MethodAnalyzer.Analyze(selectedMethod);
        if (analysisResult is Result.Failure analysisFailure)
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
        return 0;
    }
}
