using Microsoft.CodeAnalysis;

namespace CfgTestGenerator.Common;

internal abstract record Error(string Message);

internal sealed record ReadError(string Reason) : Error($"Cannot read source file: {Reason}");

internal sealed record SyntaxError(IReadOnlyList<Diagnostic> Diagnostics)
    : Error(string.Join(Environment.NewLine, Diagnostics));

internal sealed record NoMethodDeclarationsError() : Error("The source file contains no method declarations.");

internal sealed record InvalidSelectionError() : Error("Select a number from the list.");

internal sealed record GraphBuildError(string Message) : Error(Message);
internal sealed record TraceError(string Message) : Error(Message);
internal sealed record TraceLimitError(int Limit) : Error($"The trace exceeded the limit of {Limit} CFG steps.");
internal sealed record TraceArgumentError(IReadOnlyList<object> Arguments, Error Cause)
    : Error($"Arguments ({string.Join(", ", Arguments.Select(PrimitiveTypes.Display))}): {Cause.Message}");
internal sealed record TestExportError(string Message) : Error(Message);

internal sealed record AnalysisError(string Message, Location Location) : Error(Message)
{
    public static AnalysisError At(SyntaxNode node, string message)
    {
        var location = node.GetLocation();
        var span = location.GetLineSpan();
        var start = span.StartLinePosition;
        return new AnalysisError($"{span.Path}({start.Line + 1},{start.Character + 1}): {message}", location);
    }
}
