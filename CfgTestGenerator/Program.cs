using CfgTestGenerator.Analysis;
using CfgTestGenerator.Cli;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Coverage;
using CfgTestGenerator.Generation;
using CfgTestGenerator.Metrics;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator;

/// <summary>Obsługuje uruchomienie analizy, przebiegów i eksportu testów z wiersza poleceń.</summary>
internal static class Program
{
    /// <summary>Formaty dostępne przy eksporcie projektu testowego.</summary>
    private static readonly ITestProjectFormat[] TestFormats = { new XunitProjectFormat() };

    /// <summary>Odczytuje argumenty, analizuje wybraną metodę i uruchamia żądany tryb pracy.</summary>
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
            Console.Error.WriteLine("Usage: CfgTestGenerator <source.cs> [--auto | argument[,argument] ...]");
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
        var sourceResult = CSharpSourceFile.Read(args[0]);
        if (sourceResult is Result<CSharpSourceFile>.Failure readFailure)
        {
            Console.Error.WriteLine(readFailure.Error.Message);
            return 1;
        }

        var source = (CSharpSourceFile)sourceResult;
        var selectionResult = MethodSelection.Select(source.Methods, allowMultiple: selectAutomatically);
        if (selectionResult is Result<MethodDeclarationSyntax[]>.Failure selectionFailure)
        {
            Console.Error.WriteLine(selectionFailure.Error.Message);
            return 1;
        }

        var methods = (MethodDeclarationSyntax[])selectionResult;
        var manualCases = args[1..];
        var suites = export is null ? null : new List<TestSuite>();
        var methodFailed = false;
        foreach (var method in methods)
        {
            var result = ProcessMethod(method, manualCases, selectAutomatically, suites);
            if (result is Result.Failure failure)
            {
                Console.Error.WriteLine(methods.Length == 1
                    ? failure.Error.Message
                    : $"{MethodSelection.Describe(method)}: {failure.Error.Message}");
                methodFailed = true;
            }
        }

        if (export is not null && suites is { Count: > 0 })
        {
            var exportResult = TestProjectExporter.Export(export.Format, suites, export.OutputDirectory);
            if (exportResult is Result<string>.Failure exportFailure)
            {
                Console.Error.WriteLine(exportFailure.Error.Message);
                return 1;
            }

            Console.WriteLine($"{export.Format.Name} project = {(string)exportResult}");
        }

        return methodFailed ? 1 : 0;
    }

    /// <summary>Waliduje jedną metodę, raportuje jej graf i wykonuje przebiegi w wybranym trybie.</summary>
    private static Result ProcessMethod(
        MethodDeclarationSyntax method, string[] manualCases, bool selectAutomatically, List<TestSuite>? suites)
    {
        var analysisResult = MethodAnalyzer.AnalyzeWithModel(method);
        if (analysisResult is Result<SemanticModel>.Failure analysisFailure)
        {
            return analysisFailure.Error;
        }

        var graphResult = ControlFlowGraphBuilder.Build(method);
        if (graphResult is Result<ControlFlowGraph>.Failure graphFailure)
        {
            return graphFailure.Error;
        }

        var graph = (ControlFlowGraph)graphResult;
        var model = (SemanticModel)analysisResult;
        Console.WriteLine($"Validated method: {MethodSelection.Describe(method)}");
        Console.WriteLine($"CFG contains {graph.Nodes.Count} nodes and {graph.Edges.Count} edges.");
        Console.WriteLine($"McCabe complexity = {CyclomaticComplexity.Measure(graph)}");
        if (selectAutomatically)
        {
            return SelectArguments(method, model, graph, suites);
        }

        if (manualCases.Length == 0)
        {
            return new Result.Success();
        }

        var symbol = model.GetDeclaredSymbol(method)!;
        var argumentsResult = TraceArgumentParser.Parse(symbol, manualCases);
        if (argumentsResult is Result<List<IReadOnlyList<object>>>.Failure argumentsFailure)
        {
            return argumentsFailure.Error;
        }

        return TraceArguments(method, model, graph, (List<IReadOnlyList<object>>)argumentsResult);
    }

    /// <summary>Dobiera argumenty, wypisuje przebiegi i przygotowuje zestaw testów w trybie eksportu.</summary>
    private static Result SelectArguments(
        MethodDeclarationSyntax method,
        SemanticModel model,
        ControlFlowGraph graph,
        List<TestSuite>? suites)
    {
        var result = CoverageInputSelector.Select(method, model, graph);
        if (result is Result<List<TracedInput>>.Failure failure)
        {
            return failure.Error;
        }

        var inputs = (List<TracedInput>)result;
        foreach (var input in inputs)
        {
            PrintTrace(input.Arguments, input.Trace);
        }

        PrintCoverage(graph, inputs.Select(input => input.Trace).ToArray());
        if (suites is not null)
        {
            var suiteResult = TestSuiteBuilder.Build(method, model, inputs);
            if (suiteResult is Result<TestSuite>.Failure suiteFailure)
            {
                return suiteFailure.Error;
            }

            suites.Add((TestSuite)suiteResult);
        }

        return new Result.Success();
    }

    /// <summary>Wykonuje przebiegi dla podanych argumentów i wypisuje łączne pokrycie krawędzi.</summary>
    private static Result TraceArguments(
        MethodDeclarationSyntax method,
        SemanticModel model,
        ControlFlowGraph graph,
        IReadOnlyList<IReadOnlyList<object>> cases)
    {
        var traces = new List<ControlFlowTrace>();
        foreach (var arguments in cases)
        {
            var traceResult = ControlFlowTracer.Trace(method, model, graph, arguments);
            if (traceResult is Result<ControlFlowTrace>.Failure traceFailure)
            {
                return new TraceArgumentError(arguments, traceFailure.Error);
            }

            var trace = (ControlFlowTrace)traceResult;
            traces.Add(trace);
            PrintTrace(arguments, trace);
        }

        PrintCoverage(graph, traces);
        return new Result.Success();
    }

    /// <summary>Wypisuje argumenty, wynik przebiegu i odwiedzone krawędzie.</summary>
    private static void PrintTrace(IReadOnlyList<object> arguments, ControlFlowTrace trace)
    {
        var values = string.Join(", ", arguments.Select(PrimitiveTypes.Display));
        Console.WriteLine($"Arguments = ({values})");
        if (trace.Outcome is ExecutionOutcome.Returned returned)
        {
            Console.WriteLine($"Return value = {PrimitiveTypes.Display(returned.Value)}");
        }
        else if (trace.Outcome is ExecutionOutcome.Threw exception)
        {
            Console.WriteLine($"Exception = {exception.ExceptionType}");
        }

        Console.WriteLine("Visited edges");
        foreach (var edge in trace.Edges)
        {
            Console.WriteLine($"  {edge.FromId} -> {edge.ToId} ({edge.Kind})");
        }
    }

    /// <summary>Wypisuje liczbę przypadków i stosunek pokrytych krawędzi do wszystkich krawędzi grafu.</summary>
    private static void PrintCoverage(ControlFlowGraph graph, IReadOnlyCollection<ControlFlowTrace> traces)
    {
        var coverage = EdgeCoverage.Measure(graph, traces);
        Console.WriteLine($"Test cases = {traces.Count}");
        Console.WriteLine($"Edge coverage = {coverage.CoveredEdges}/{coverage.TotalEdges}");
    }

    /// <summary>Ustawienia eksportu wybrane z wiersza poleceń.</summary>
    /// <param name="Format">Wybrany format projektu testowego.</param>
    /// <param name="OutputDirectory">Katalog nadrzędny generowanego projektu.</param>
    private sealed record ExportRequest(ITestProjectFormat Format, string OutputDirectory);
}
