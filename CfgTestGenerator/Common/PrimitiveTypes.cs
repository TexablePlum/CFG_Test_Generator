using System.Globalization;
using Microsoft.CodeAnalysis;

namespace CfgTestGenerator.Common;

/// <summary>Formatuje wartości i odczytuje nazwy oraz typy środowiska uruchomieniowego na podstawie symboli Roslyna.</summary>
internal static class PrimitiveTypes
{
    /// <summary>Formatuje wartość z użyciem kultury niezmiennej, jeśli typ obsługuje formatowanie.</summary>
    public static string Display(object value)
    {
        return value is IFormattable formattable
            ? formattable.ToString(null, CultureInfo.InvariantCulture)
            : value.ToString()!;
    }

    /// <summary>Zwraca odpowiednik obsługiwanego typu prostego Roslyna w środowisku .NET.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Typ jest poza obsługiwanym zakresem.</exception>
    public static Type RuntimeType(SpecialType type)
    {
        return type switch
        {
            SpecialType.System_Int32 => typeof(int),
            SpecialType.System_Int64 => typeof(long),
            SpecialType.System_Single => typeof(float),
            SpecialType.System_Double => typeof(double),
            SpecialType.System_Boolean => typeof(bool),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported primitive type.")
        };
    }

    /// <summary>Składa nazwę metadanych z przestrzeni nazw i nazw typów, oddzielając typy zagnieżdżone znakiem <c>+</c>.</summary>
    public static string MetadataName(INamedTypeSymbol type)
    {
        var typeNames = new Stack<string>();
        for (var containingType = type; containingType is not null; containingType = containingType.ContainingType)
        {
            typeNames.Push(containingType.MetadataName);
        }

        var namespaces = new Stack<string>();
        for (var scope = type.ContainingNamespace; !scope.IsGlobalNamespace; scope = scope.ContainingNamespace)
        {
            namespaces.Push(scope.MetadataName);
        }

        var typeName = string.Join('+', typeNames);
        return namespaces.Count == 0 ? typeName : $"{string.Join('.', namespaces)}.{typeName}";
    }
}
