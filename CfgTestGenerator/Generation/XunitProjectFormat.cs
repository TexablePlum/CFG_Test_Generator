using System.Text;
using System.Xml.Linq;
using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis.CSharp;

namespace CfgTestGenerator.Generation;

/// <summary>Definiuje zależności projektu xUnit i zapis przypadków jako teorii xUnit.</summary>
internal sealed class XunitProjectFormat : ITestProjectFormat
{
    /// <summary>Nazwa formatu rozpoznawana przez interfejs wiersza poleceń.</summary>
    public string Name => "xUnit";

    /// <summary>Nazwa generowanego projektu xUnit.</summary>
    public string ProjectName => "CfgGeneratedTests";

    /// <summary>Zwraca deklaracje pakietów xUnit i programu uruchamiającego testy.</summary>
    public IEnumerable<XElement> CreatePackageReferences()
    {
        yield return new XElement("PackageReference", new XAttribute("Include", "xunit"),
            new XAttribute("Version", "2.9.3"));
        yield return new XElement("PackageReference", new XAttribute("Include", "xunit.runner.visualstudio"),
            new XAttribute("Version", "3.1.5"), new XAttribute("PrivateAssets", "all"));
    }

    /// <summary>Generuje teorię xUnit z wierszami danych i wywołaniem właściwego przeciążenia przez refleksję.</summary>
    public string RenderTests(TestSuite suite)
    {
        var cases = new StringBuilder();
        foreach (var testCase in suite.Cases)
        {
            var arguments = string.Join(", ", testCase.Arguments.Select(FormatLiteral));
            var expected = testCase.Expected is ExecutionOutcome.Returned returned
                ? $"{FormatLiteral(returned.Value)}, null"
                : $"null, {SymbolDisplay.FormatLiteral(((ExecutionOutcome.Threw)testCase.Expected).ExceptionType, quote: true)}";
            cases.AppendLine($"        yield return new object?[] {{ new object[] {{ {arguments} }}, {expected} }};");
        }

        var (typeLiteral, methodLiteral, parameterTypes) = FormatMethodTarget(suite);
        return $$"""
            #nullable enable
            using System;
            using System.Collections.Generic;
            using System.Reflection;
            using Xunit;

            public sealed class {{suite.TestClassName}}
            {
                public static IEnumerable<object?[]> Cases()
                {
            {{cases.ToString().TrimEnd()}}
                }

                [Theory]
                [MemberData(nameof(Cases))]
                public void ReproducesObservedOutcome(object[] arguments, object? expected, string? exceptionType)
                {
                    var targetType = typeof({{suite.TestClassName}}).Assembly.GetType({{typeLiteral}}, throwOnError: true)!;
                    var method = targetType.GetMethod(
                        {{methodLiteral}},
                        genericParameterCount: 0,
                        bindingAttr: BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
                        types: new Type[] { {{parameterTypes}} });

                    Assert.NotNull(method);
                    if (exceptionType is not null)
                    {
                        var exception = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, arguments));
                        Assert.Equal(exceptionType, exception.InnerException?.GetType().FullName);
                        return;
                    }

                    Assert.Equal(expected, method.Invoke(null, arguments));
                }
            }
            """;
    }

    /// <summary>Porównuje typ, nazwę i parametry wywołania zapisanego w starszym pliku testów xUnit.</summary>
    public bool MatchesLegacyTests(string source, TestSuite suite)
    {
        var (typeLiteral, methodLiteral, parameterTypes) = FormatMethodTarget(suite);
        return source.Contains($".Assembly.GetType({typeLiteral},", StringComparison.Ordinal) &&
            source.Contains($"types: new Type[] {{ {parameterTypes} }}", StringComparison.Ordinal) &&
            source.Contains($"targetType.GetMethod(\n            {methodLiteral},", StringComparison.Ordinal);
    }

    /// <summary>Zapisuje nazwę typu, nazwę metody i listę typów parametrów używane w wywołaniu przez refleksję.</summary>
    private static (string TypeLiteral, string MethodLiteral, string ParameterTypes) FormatMethodTarget(TestSuite suite)
    {
        var typeLiteral = SymbolDisplay.FormatLiteral(suite.TargetTypeName, quote: true);
        var methodLiteral = SymbolDisplay.FormatLiteral(suite.TargetMethodName, quote: true);
        var parameterTypes = string.Join(", ", suite.ParameterTypes.Select(type => $"typeof(global::{type.FullName})"));
        return (typeLiteral, methodLiteral, parameterTypes);
    }

    /// <summary>Zapisuje wartość jako literał C# lub nazwę stałej dla szczególnych wartości zmiennoprzecinkowych.</summary>
    private static string FormatLiteral(object value)
    {
        return value switch
        {
            bool boolean => boolean ? "true" : "false",
            long number => $"{PrimitiveTypes.Display(number)}L",
            float number when float.IsNaN(number) => "float.NaN",
            float number when float.IsPositiveInfinity(number) => "float.PositiveInfinity",
            float number when float.IsNegativeInfinity(number) => "float.NegativeInfinity",
            float number when BitConverter.SingleToInt32Bits(number) == int.MinValue => "-0.0F",
            float number => $"{PrimitiveTypes.Display(number)}F",
            double number when double.IsNaN(number) => "double.NaN",
            double number when double.IsPositiveInfinity(number) => "double.PositiveInfinity",
            double number when double.IsNegativeInfinity(number) => "double.NegativeInfinity",
            double number when BitConverter.DoubleToInt64Bits(number) == long.MinValue => "-0.0D",
            double number => $"{PrimitiveTypes.Display(number)}D",
            _ => PrimitiveTypes.Display(value)
        };
    }
}
