using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Analysis;

/// <summary>Deklaracje metod odczytane z pliku C#.</summary>
internal sealed class CSharpSourceFile
{
    /// <summary>Zapisuje deklaracje metod znalezione w pliku.</summary>
    private CSharpSourceFile(IReadOnlyList<MethodDeclarationSyntax> methods)
    {
        Methods = methods;
    }

    /// <summary>Deklaracje metod w kolejności wystąpienia w kodzie.</summary>
    public IReadOnlyList<MethodDeclarationSyntax> Methods { get; }

    /// <summary>Odczytuje plik, sprawdza składnię i zbiera deklaracje metod z drzewa Roslyna.</summary>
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
