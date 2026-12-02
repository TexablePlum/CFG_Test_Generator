using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Analysis;

internal sealed class CSharpSourceFile
{
    private CSharpSourceFile(IReadOnlyList<MethodDeclarationSyntax> methods)
    {
        Methods = methods;
    }

    public IReadOnlyList<MethodDeclarationSyntax> Methods { get; }

    public static Result<CSharpSourceFile> Read(string path)
    {
        string source;
        try
        {
            source = File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new ReadError(exception.Message);
        }

        var syntaxTree = CSharpSyntaxTree.ParseText(source, path: path);
        var syntaxErrors = new List<Diagnostic>();

        foreach (var diagnostic in syntaxTree.GetDiagnostics())
        {
            if (diagnostic.Severity == DiagnosticSeverity.Error)
            {
                syntaxErrors.Add(diagnostic);
            }
        }

        if (syntaxErrors.Count > 0)
        {
            return new SyntaxError(syntaxErrors);
        }

        var methods = new List<MethodDeclarationSyntax>();
        var root = syntaxTree.GetRoot();
        foreach (var node in root.DescendantNodes())
        {
            if (node is MethodDeclarationSyntax method)
            {
                methods.Add(method);
            }
        }

        return new CSharpSourceFile(methods);
    }
}
