using System.Globalization;
using Microsoft.CodeAnalysis;

namespace CfgTestGenerator.Common;

internal static class PrimitiveTypes
{
    public static string Display(object value)
    {
        return value is IFormattable formattable
            ? formattable.ToString(null, CultureInfo.InvariantCulture)
            : value.ToString()!;
    }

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
