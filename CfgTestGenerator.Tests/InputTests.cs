using CfgTestGenerator.Analysis;
using CfgTestGenerator.Cli;
using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CfgTestGenerator.Tests;

[CollectionDefinition("Console input", DisableParallelization = true)]
public sealed class ConsoleInputCollection
{}

[Collection("Console input")]
public sealed class InputTests
{
    private const string OverloadedMethods = """
        namespace Sample;

        class Outer<T>
        {
            class Inner
            {
                static int Score(int value) => value;
                static long Score(long value) => value;
            }
        }
        """;

    [Fact]
    public void Read_ReturnsFailureWhenThePathPointsToADirectory()
    {
        var result = CSharpSourceFile.Read(Path.GetTempPath());

        var failure = Assert.IsType<Result<CSharpSourceFile>.Failure>(result);
        Assert.IsType<ReadError>(failure.Error);
    }

    [Fact]
    public void Read_RejectsSyntaxErrorEvenWhenAnEarlierMethodIsValid()
    {
        var result = ReadSource("""
            class Sample
            {
                static int Valid() => 1;
                static int Broken() => 2
            }
            """);

        var failure = Assert.IsType<Result<CSharpSourceFile>.Failure>(result);
        var error = Assert.IsType<SyntaxError>(failure.Error);
        Assert.Contains(error.Diagnostics, diagnostic =>
            diagnostic.Id == "CS1002" && diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1 == 4);
    }

    [Fact]
    public void Select_RejectsFileWithOnlyALocalFunctionAndAConstructor()
    {
        var source = (CSharpSourceFile)ReadSource("""
            static int Local() => 1;

            class Sample
            {
                public Sample() { }
            }
            """);

        Assert.Empty(source.Methods);
        var result = MethodSelection.Select(source.Methods);

        var failure = Assert.IsType<Result<MethodDeclarationSyntax[]>.Failure>(result);
        Assert.IsType<NoMethodDeclarationsError>(failure.Error);
    }

    [Fact]
    public void Select_DistinguishesOverloadsInANestedType()
    {
        var source = (CSharpSourceFile)ReadSource(OverloadedMethods);

        var (result, output) = SelectWithInput(source.Methods, "2");

        Assert.Same(source.Methods[1], Assert.Single((MethodDeclarationSyntax[])result));
        Assert.Contains("1. Sample.Outer<T>.Inner.Score(int value) (line 7)", output);
        Assert.Contains("2. Sample.Outer<T>.Inner.Score(long value) (line 8)", output);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("3")]
    [InlineData("2147483648")]
    public void Select_ReturnsFailureWhenInputDoesNotIdentifyAMethod(string input)
    {
        var source = (CSharpSourceFile)ReadSource(OverloadedMethods);

        var (result, _) = SelectWithInput(source.Methods, input);

        var failure = Assert.IsType<Result<MethodDeclarationSyntax[]>.Failure>(result);
        Assert.IsType<InvalidSelectionError>(failure.Error);
    }

    [Theory]
    [InlineData("2, 1, 2", 1, 0)]
    [InlineData("all", 0, 1)]
    public void Select_ReturnsEachChosenMethodOnce(string input, int first, int second)
    {
        var source = (CSharpSourceFile)ReadSource(OverloadedMethods);

        var (result, _) = SelectWithInput(source.Methods, input, allowMultiple: true);

        Assert.Equal(new[] { source.Methods[first], source.Methods[second] }, (MethodDeclarationSyntax[])result);
    }

    [Fact]
    public void Select_RejectsAnInvalidNumberInTheList()
    {
        var source = (CSharpSourceFile)ReadSource(OverloadedMethods);

        var (result, _) = SelectWithInput(source.Methods, "2,3", allowMultiple: true);

        var failure = Assert.IsType<Result<MethodDeclarationSyntax[]>.Failure>(result);
        Assert.IsType<InvalidSelectionError>(failure.Error);
    }

    private static Result<CSharpSourceFile> ReadSource(string source)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.cs");
        try
        {
            File.WriteAllText(path, source);
            return CSharpSourceFile.Read(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static (Result<MethodDeclarationSyntax[]> Result, string Output) SelectWithInput(
        IReadOnlyList<MethodDeclarationSyntax> methods, string input, bool allowMultiple = false)
    {
        var originalInput = Console.In;
        var originalOutput = Console.Out;
        using var reader = new StringReader(input);
        using var writer = new StringWriter();
        try
        {
            Console.SetIn(reader);
            Console.SetOut(writer);
            var result = MethodSelection.Select(methods, allowMultiple);
            return (result, writer.ToString());
        }
        finally
        {
            Console.SetIn(originalInput);
            Console.SetOut(originalOutput);
        }
    }
}
