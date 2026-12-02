using CfgTestGenerator.Analysis;
using CfgTestGenerator.Cli;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Usage: CfgTestGenerator <source.cs>");
            return 1;
        }

        var sourceResult = CSharpSourceFile.Read(args[0]);
        if (sourceResult is Result<CSharpSourceFile>.Failure readError)
        {
            Console.Error.WriteLine(readError.Message);
            return 1;
        }

        var source = (CSharpSourceFile)sourceResult;
        var selectionResult = MethodSelection.Select(source.Methods);
        if (selectionResult is Result<MethodDeclarationSyntax>.Failure selectionError)
        {
            Console.Error.WriteLine(selectionError.Message);
            return 1;
        }

        var selectedMethod = (MethodDeclarationSyntax)selectionResult;
        Console.WriteLine($"Selected method: {MethodSelection.Describe(selectedMethod)}");
        return 0;
    }
}
