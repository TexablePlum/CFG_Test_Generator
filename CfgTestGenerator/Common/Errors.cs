using Microsoft.CodeAnalysis;

namespace CfgTestGenerator.Common;

internal abstract record Error(string Message);

internal sealed record ReadError(string Reason) : Error($"Cannot read source file: {Reason}");

internal sealed record SyntaxError(IReadOnlyList<Diagnostic> Diagnostics)
    : Error(string.Join(Environment.NewLine, Diagnostics));

internal sealed record NoMethodDeclarationsError() : Error("The source file contains no method declarations.");

internal sealed record InvalidSelectionError() : Error("Select a number from the list.");

internal sealed record AnalysisError(string Message) : Error(Message)
{
    public static AnalysisError At(SyntaxNode node, string message)
    {
        var location = node.GetLocation().GetLineSpan();
        var start = location.StartLinePosition;
        return new AnalysisError($"{location.Path}({start.Line + 1},{start.Character + 1}): {message}");
    }
}
