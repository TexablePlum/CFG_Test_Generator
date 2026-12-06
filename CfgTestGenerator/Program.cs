using System.Globalization;
using CfgTestGenerator.Analysis;
using CfgTestGenerator.Cli;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Coverage;
using CfgTestGenerator.Generation;
using CfgTestGenerator.Metrics;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator;

internal static class Program
{
    private static readonly ITestProjectFormat[] TestFormats = { new XunitProjectFormat() };

    private static int Main(string[] args)
    {
        var option = args.Length > 1 ? args[1] : null;
        var validArguments = option switch
        {
            "--auto" => args.Length == 2,
            "--xunit" => args.Length == 3,
            "--export" => args.Length == 4,
            _ => args.Length > 0
        };
        if (!validArguments)
        {
            Console.Error.WriteLine("Usage: CfgTestGenerator <source.cs> [--auto | int-argument ...]");
            Console.Error.WriteLine("       CfgTestGenerator <source.cs> --export <framework> <output-directory>");
            Console.Error.WriteLine("       CfgTestGenerator <source.cs> --xunit <output-directory>");
            return 1;
        }

        ExportRequest? export = null;
        if (option is "--xunit" or "--export")
        {
            var framework = option == "--xunit" ? "xUnit" : args[2];
            var format = TestFormats.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, framework, StringComparison.OrdinalIgnoreCase));
            if (format is null)
            {
                var availableFormats = string.Join(", ", TestFormats.Select(candidate => candidate.Name));
                Console.Error.WriteLine($"Unsupported test framework '{framework}'. Available formats: {availableFormats}.");
                return 1;
            }

            export = new ExportRequest(format, args[^1]);
        }

        var selectAutomatically = option == "--auto" || export is not null;
        var arguments = new List<int>();
        if (!selectAutomatically)
        {
            for (var index = 1; index < args.Length; index++)
            {
                if (!int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out var argument))
                {
                    Console.Error.WriteLine($"Trace argument {index} must be a 32-bit integer.");
                    return 1;
                }

                arguments.Add(argument);
            }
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
        var model = (SemanticModel)analysisResult;
        Console.WriteLine($"Validated method: {MethodSelection.Describe(selectedMethod)}");
        Console.WriteLine($"CFG contains {graph.Nodes.Count} nodes and {graph.Edges.Count} edges.");
        Console.WriteLine($"McCabe complexity = {CyclomaticComplexity.Measure(graph)}");
        if (selectAutomatically)
        {
            return SelectArguments(selectedMethod, model, graph, export);
        }

        if (arguments.Count == 0)
        {
            return 0;
        }

        return TraceArguments(selectedMethod, model, graph, arguments);
    }

    private static int SelectArguments(
        MethodDeclarationSyntax method,
        SemanticModel model,
        ControlFlowGraph graph,
        ExportRequest? export)
    {
        var result = CoverageInputSelector.Select(method, model, graph);
        if (result is Result<List<TracedInput>>.Failure failure)
        {
            Console.Error.WriteLine(failure.Error.Message);
            return 1;
        }

        var inputs = (List<TracedInput>)result;
        foreach (var input in inputs)
        {
            PrintTrace(input.Argument, input.Trace);
        }

        PrintCoverage(graph, inputs.Select(input => input.Trace).ToArray());
        if (export is not null)
        {
            var suiteResult = TestSuiteBuilder.Build(method, model, inputs);
            if (suiteResult is Result<TestSuite>.Failure suiteFailure)
            {
                Console.Error.WriteLine(suiteFailure.Error.Message);
                return 1;
            }

            var exportResult = TestProjectExporter.Export(export.Format, (TestSuite)suiteResult, export.OutputDirectory);
            if (exportResult is Result<string>.Failure exportFailure)
            {
                Console.Error.WriteLine(exportFailure.Error.Message);
                return 1;
            }

            Console.WriteLine($"{export.Format.Name} project = {(string)exportResult}");
        }

        return 0;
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
                var error = new TraceArgumentError(argument, traceFailure.Error);
                Console.Error.WriteLine(error.Message);
                return 1;
            }

            var trace = (ControlFlowTrace)traceResult;
            traces.Add(trace);
            PrintTrace(argument, trace);
        }

        PrintCoverage(graph, traces);
        return 0;
    }

    private static void PrintTrace(int argument, ControlFlowTrace trace)
    {
        Console.WriteLine($"Argument = {argument}");
        Console.WriteLine($"Return value = {trace.ReturnValue}");
        Console.WriteLine("Visited edges");
        foreach (var edge in trace.Edges)
        {
            Console.WriteLine($"  {edge.FromId} -> {edge.ToId} ({edge.Kind})");
        }
    }

    private static void PrintCoverage(ControlFlowGraph graph, IReadOnlyCollection<ControlFlowTrace> traces)
    {
        var coverage = EdgeCoverage.Measure(graph, traces);
        Console.WriteLine($"Test cases = {traces.Count}");
        Console.WriteLine($"Edge coverage = {coverage.CoveredEdges}/{coverage.TotalEdges}");
    }

    private sealed record ExportRequest(ITestProjectFormat Format, string OutputDirectory);
}
