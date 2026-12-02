using CfgTestGenerator.Analysis;
using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CfgTestGenerator.Tests;

public sealed class MethodValidationTests
{
    private static readonly MetadataReference CoreLibrary = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);

    [Theory]
    [InlineData("bool")]
    [InlineData("int")]
    [InlineData("long")]
    [InlineData("float")]
    [InlineData("double")]
    public void Analyze_AcceptsSupportedParameterAndReturnTypes(string type)
    {
        AssertAccepted($"class Sample {{ static {type} Candidate({type} value) => value; }}");
    }

    [Fact]
    public void Analyze_AcceptsArithmeticAssignmentsAndNumericCasts()
    {
        AssertAccepted("""
            using Number = System.Double;

            class Sample
            {
                static Number Candidate(int value)
                {
                    var result = (global::System.Double)value;
                    result = +result + 3;
                    result += 2;
                    result -= 4;
                    result *= 5;
                    result /= 2;
                    result %= 11;
                    return (result - 1) * 2 / 3 % 4;
                }
            }
            """);
    }

    [Fact]
    public void Analyze_AcceptsIfElseWithShortCircuitConditions()
    {
        AssertAccepted("""
            class Sample
            {
                static bool Candidate(int value, bool enabled)
                {
                    if (enabled && (value < 0 || !(value >= 10)))
                    {
                        return true;
                    }
                    else if (value == 12)
                    {
                        return false;
                    }
                    else
                    {
                        return enabled;
                    }
                }
            }
            """);
    }

    [Fact]
    public void Analyze_AcceptsForWhileAndDoWhileWithLoopControl()
    {
        AssertAccepted("""
            class Sample
            {
                static int Candidate(int limit)
                {
                    var total = 0;
                    for (var index = 0; index <= limit; index++)
                    {
                        if (index == 1) continue;
                        if (index > 4) break;
                        total += index;
                    }

                    while (total != 0)
                    {
                        --total;
                    }

                    do
                    {
                        ++total;
                        limit--;
                    }
                    while (limit > 0);

                    return total;
                }
            }
            """);
    }

    [Theory]
    [InlineData("int", "-2147483648")]
    [InlineData("long", "-9223372036854775808")]
    public void Analyze_AcceptsMinimumSignedIntegerLiterals(string type, string literal)
    {
        AssertAccepted($"class Sample {{ static {type} Candidate() => {literal}; }}");
    }

    [Theory]
    [InlineData("new System.InvalidOperationException()")]
    [InlineData("new System.ArgumentException(message: \"invalid value\")")]
    public void Analyze_AcceptsExplicitThrowOfRuntimeException(string exception)
    {
        AssertAccepted($"class Sample {{ static int Candidate() {{ throw {exception}; }} }}");
    }

    [Theory]
    [InlineData("int Candidate(int value) => value;")]
    [InlineData("static int Candidate<T>() => 0;")]
    [InlineData("static async System.Threading.Tasks.Task<int> Candidate() => 0;")]
    [InlineData("static extern int Candidate();")]
    [InlineData("static int Candidate(__arglist) => 0;")]
    [InlineData("static int Candidate(in int value) => value;")]
    [InlineData("static ref int Candidate() => ref value; static int value;")]
    [InlineData("static int Candidate(int[] values) => 0;")]
    [InlineData("static int Candidate(System.Collections.Generic.List<int> values) => 0;")]
    [InlineData("static string Candidate() => \"text\";")]
    public void Analyze_RejectsUnsupportedMethodDeclarations(string members)
    {
        AssertRejected($"class Sample {{ {members} }}");
    }

    [Theory]
    [InlineData("static int Candidate() => Helper(); static int Helper() => 1;")]
    [InlineData("static int Candidate() => Value; static int Value = 1;")]
    [InlineData("static int Candidate() => Value; static int Value => 1;")]
    [InlineData("static int Candidate() { Changed += Handler; return 0; } static event System.Action Changed; static void Handler() { }")]
    [InlineData("static int Candidate() { foreach (var value in new[] { 1 }) { return value; } return 0; }")]
    [InlineData("static int Candidate(int value) { switch (value) { case 0: return 1; default: return 0; } }")]
    [InlineData("static int Candidate() { try { return 1; } catch { return 0; } }")]
    [InlineData("static int Candidate() { var fraction = 1m; return 0; }")]
    [InlineData("static bool Candidate(int value) => value == 'a';")]
    [InlineData("static long Candidate() => 2147483648u;")]
    public void Analyze_RejectsUnsupportedMethodBody(string members)
    {
        AssertRejected($"class Sample {{ {members} }}");
    }

    [Theory]
    [InlineData("new LocalException()")]
    [InlineData("new System.ArgumentException(value.ToString())")]
    [InlineData("new System.Exception { Source = \"Sample\" }")]
    public void Analyze_RejectsUnsupportedExceptionConstruction(string exception)
    {
        AssertRejected($$"""
            class Sample
            {
                static int Candidate(int value) { throw {{exception}}; }
            }

            class LocalException : System.Exception { }
            """);
    }

    [Fact]
    public void Analyze_ReportsUnsupportedCodeInsideAnUnreachableBranch()
    {
        var error = AssertRejected("""
            class Sample
            {
                static int Candidate()
                {
                    if (false)
                    {
                        return System.Math.Abs(-1);
                    }

                    return 0;
                }
            }
            """);

        var span = error.Location.GetLineSpan();
        Assert.Equal("Sample.cs", span.Path);
        Assert.Equal(7, span.StartLinePosition.Line + 1);
    }

    [Fact]
    public void Analyze_RejectsAnUnresolvedNameInTheSelectedMethod()
    {
        var method = FindMethod("class Sample { static int Candidate() => missing; }");

        AssertAnalysisFailure(method);
    }

    [Fact]
    public void Analyze_AcceptsTheSelectedMethodWhenAnotherMethodHasAnUnresolvedName()
    {
        AssertAccepted("""
            class Sample
            {
                static int Broken() => missing;
                static int Candidate(int value) => value + 1;
            }
            """);
    }

    private static void AssertAccepted(string source)
    {
        var result = MethodAnalyzer.Analyze(FindMethod(source));

        Assert.IsType<Result.Success>(result);
    }

    private static AnalysisError AssertRejected(string source)
    {
        var method = FindMethod(source);
        var compilation = CSharpCompilation.Create(
            "ValidationSample",
            new[] { method.SyntaxTree },
            new[] { CoreLibrary },
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Assert.DoesNotContain(compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        return AssertAnalysisFailure(method);
    }

    private static AnalysisError AssertAnalysisFailure(MethodDeclarationSyntax method)
    {
        var result = MethodAnalyzer.Analyze(method);

        var failure = Assert.IsType<Result.Failure>(result);
        return Assert.IsType<AnalysisError>(failure.Error);
    }

    private static MethodDeclarationSyntax FindMethod(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source, path: "Sample.cs");
        Assert.DoesNotContain(tree.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        var methods = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>();
        return Assert.Single(methods, method => method.Identifier.ValueText == "Candidate");
    }
}
