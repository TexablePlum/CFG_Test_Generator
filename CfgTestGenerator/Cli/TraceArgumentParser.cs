using System.Globalization;
using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;

namespace CfgTestGenerator.Cli;

/// <summary>Przekształca tekstowe argumenty z wiersza poleceń na wartości do przebiegu metody.</summary>
internal static class TraceArgumentParser
{
    /// <summary>Rozdziela wartości przecinkami i sprawdza ich liczbę oraz typy według parametrów metody.</summary>
    public static Result<List<IReadOnlyList<object>>> Parse(IMethodSymbol method, IReadOnlyList<string> cases)
    {
        var result = new List<IReadOnlyList<object>>();
        for (var index = 0; index < cases.Count; index++)
        {
            var parts = cases[index].Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length != method.Parameters.Length)
            {
                return new TraceError($"Case {index + 1} requires {method.Parameters.Length} comma-separated arguments.");
            }

            var arguments = new object[parts.Length];
            for (var position = 0; position < arguments.Length; position++)
            {
                var parameter = method.Parameters[position];
                var argument = ParseValue(parts[position], parameter.Type.SpecialType);
                if (argument is null)
                {
                    return new TraceError($"Argument '{parameter.Name}' in case {index + 1} must have type {parameter.Type}.");
                }

                arguments[position] = argument;
            }

            result.Add(arguments);
        }

        return result;
    }

    /// <summary>Odczytuje pojedynczą wartość w kulturze niezmiennej lub zwraca <see langword="null"/> przy błędzie.</summary>
    private static object? ParseValue(string text, SpecialType type)
    {
        var culture = CultureInfo.InvariantCulture;
        return type switch
        {
            SpecialType.System_Int32 when int.TryParse(text, NumberStyles.Integer, culture, out var value) => (object)value,
            SpecialType.System_Int64 when long.TryParse(text, NumberStyles.Integer, culture, out var value) => (object)value,
            SpecialType.System_Single when float.TryParse(text, NumberStyles.Float, culture, out var value) => (object)value,
            SpecialType.System_Double when double.TryParse(text, NumberStyles.Float, culture, out var value) => (object)value,
            SpecialType.System_Boolean when bool.TryParse(text, out var value) => (object)value,
            _ => null
        };
    }
}
