using Microsoft.CodeAnalysis;

namespace CfgTestGenerator.Common;

/// <summary>Wspólny typ błędów zwracanych przez operacje generatora.</summary>
/// <param name="Message">Komunikat opisujący błąd.</param>
internal abstract record Error(string Message);

/// <summary>Błąd odczytu pliku źródłowego.</summary>
/// <param name="Reason">Komunikat wyjątku zgłoszonego podczas odczytu.</param>
internal sealed record ReadError(string Reason) : Error($"Cannot read source file: {Reason}");

/// <summary>Błędy składniowe pliku wykryte przez Roslyn.</summary>
/// <param name="Diagnostics">Diagnostyka o poziomie błędu.</param>
internal sealed record SyntaxError(IReadOnlyList<Diagnostic> Diagnostics)
    : Error(string.Join(Environment.NewLine, Diagnostics));

/// <summary>Brak deklaracji metod do wyboru.</summary>
internal sealed record NoMethodDeclarationsError() : Error("The source file contains no method declarations.");

/// <summary>Wybór metod niezgodny z listą lub trybem uruchomienia.</summary>
internal sealed record InvalidSelectionError() : Error("Select valid method numbers from the list.");

/// <summary>Błąd podczas budowy grafu przepływu sterowania.</summary>
/// <param name="Message">Opis przyczyny przerwania budowy.</param>
internal sealed record GraphBuildError(string Message) : Error(Message);

/// <summary>Błąd argumentu lub interpretacji grafu podczas przebiegu.</summary>
/// <param name="Message">Opis błędu przebiegu.</param>
internal sealed record TraceError(string Message) : Error(Message);

/// <summary>Wyczerpanie limitu kroków podczas przechodzenia po grafie.</summary>
/// <param name="Limit">Maksymalna liczba kroków.</param>
internal sealed record TraceLimitError(int Limit) : Error($"The trace exceeded the limit of {Limit} CFG steps.");

/// <summary>Błąd przebiegu uzupełniony o argumenty, dla których wystąpił.</summary>
/// <param name="Arguments">Argumenty przekazane do przebiegu.</param>
/// <param name="Cause">Błąd zwrócony przez przebieg.</param>
internal sealed record TraceArgumentError(IReadOnlyList<object> Arguments, Error Cause)
    : Error($"Arguments ({string.Join(", ", Arguments.Select(PrimitiveTypes.Display))}): {Cause.Message}");
/// <summary>Błąd przygotowania lub zapisu projektu testowego.</summary>
/// <param name="Message">Opis przyczyny niepowodzenia eksportu.</param>
internal sealed record TestExportError(string Message) : Error(Message);

/// <summary>Błąd analizy składni lub semantyki wybranej metody.</summary>
/// <param name="Message">Opis błędu analizy.</param>
/// <param name="Location">Położenie w kodzie źródłowym, jeśli jest dostępne.</param>
internal sealed record AnalysisError(string Message, Location Location) : Error(Message)
{
    /// <summary>Tworzy błąd z położenia węzła i dodaje nazwę pliku, wiersz oraz kolumnę do komunikatu.</summary>
    public static AnalysisError At(SyntaxNode node, string message)
    {
        var location = node.GetLocation();
        var span = location.GetLineSpan();
        var start = span.StartLinePosition;
        return new AnalysisError($"{span.Path}({start.Line + 1},{start.Character + 1}): {message}", location);
    }
}
