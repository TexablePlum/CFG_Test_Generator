namespace CfgTestGenerator.Common;

/// <summary>Wartość zwrotna metody lub typ zgłoszonego wyjątku.</summary>
internal abstract record ExecutionOutcome
{
    /// <summary>Przebieg zakończony zwróceniem wartości.</summary>
    /// <param name="Value">Wartość zwrócona przez metodę.</param>
    public sealed record Returned(object Value) : ExecutionOutcome;

    /// <summary>Przebieg zakończony zgłoszeniem wyjątku.</summary>
    /// <param name="ExceptionType">Nazwa metadanych typu wyjątku.</param>
    public sealed record Threw(string ExceptionType) : ExecutionOutcome;
}
