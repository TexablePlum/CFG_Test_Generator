namespace CfgTestGenerator.Common;

/// <summary>Wartość zwrotna metody lub typ zgłoszonego wyjątku.</summary>
internal abstract record ExecutionOutcome
{
    public sealed record Returned(object Value) : ExecutionOutcome;
    public sealed record Threw(string ExceptionType) : ExecutionOutcome;
}
