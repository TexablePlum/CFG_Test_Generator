using System.Text;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;

namespace CfgTestGenerator.Generation;

/// <summary>Definiuje zależności projektu xUnit i zapis przypadków jako teorii xUnit.</summary>
internal sealed class XunitProjectFormat : ITestProjectFormat
{
    public string Name => "xUnit";
    public string ProjectName => "CfgGeneratedTests";

    public IEnumerable<XElement> CreatePackageReferences()
    {
        yield return new XElement("PackageReference", new XAttribute("Include", "xunit"),
            new XAttribute("Version", "2.9.3"));
        yield return new XElement("PackageReference", new XAttribute("Include", "xunit.runner.visualstudio"),
            new XAttribute("Version", "3.1.5"), new XAttribute("PrivateAssets", "all"));
    }

    public string RenderTests(TestSuite suite)
    {
        var cases = new StringBuilder();
        foreach (var testCase in suite.Cases)
        {
            cases.AppendLine(FormattableString.Invariant(
                $"    [InlineData({testCase.Argument}, {testCase.ExpectedReturnValue})]"));
        }

        var typeLiteral = SymbolDisplay.FormatLiteral(suite.TargetTypeName, quote: true);
        var methodLiteral = SymbolDisplay.FormatLiteral(suite.TargetMethodName, quote: true);
        return $$"""
            using System;
            using System.Reflection;
            using Xunit;

            public sealed class {{suite.TestClassName}}
            {
                [Theory]
            {{cases.ToString().TrimEnd()}}
                public void ReturnsExpectedValue(int argument, int expected)
                {
                    var targetType = typeof({{suite.TestClassName}}).Assembly.GetType({{typeLiteral}}, throwOnError: true)!;
                    var method = targetType.GetMethod(
                        {{methodLiteral}},
                        genericParameterCount: 0,
                        bindingAttr: BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
                        types: new[] { typeof(int) });

                    Assert.NotNull(method);
                    var target = method.CreateDelegate<Func<int, int>>();
                    Assert.Equal(expected, target(argument));
                }
            }
            """;
    }
}
