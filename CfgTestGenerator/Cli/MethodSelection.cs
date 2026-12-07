using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Cli;

/// <summary>Wyświetla deklaracje metod i obsługuje wybór z konsoli.</summary>
internal static class MethodSelection
{
    /// <summary>Zwraca jedyną deklarację lub metodę wybraną z listy.</summary>
    public static Result<MethodDeclarationSyntax> Select(IReadOnlyList<MethodDeclarationSyntax> methods)
    {
        if (methods.Count == 0)
        {
            return new NoMethodDeclarationsError();
        }

        if (methods.Count == 1)
        {
            return methods[0];
        }

        for (var index = 0; index < methods.Count; index++)
        {
            Console.WriteLine($"{index + 1}. {Describe(methods[index])}");
        }

        Console.Write("Select a method number: ");
        var input = Console.ReadLine();
        if (!int.TryParse(input, out var number) || number < 1 || number > methods.Count)
        {
            return new InvalidSelectionError();
        }

        return methods[number - 1];
    }

    /// <summary>Zwraca pełną nazwę metody, listę parametrów i numer wiersza w pliku źródłowym.</summary>
    public static string Describe(MethodDeclarationSyntax method)
    {
        var nameParts = new List<string>();
        foreach (var node in method.Ancestors().Reverse())
        {
            if (node is BaseNamespaceDeclarationSyntax namespaceDeclaration)
            {
                nameParts.Add(namespaceDeclaration.Name.ToString());
            }
            else if (node is TypeDeclarationSyntax typeDeclaration)
            {
                nameParts.Add($"{typeDeclaration.Identifier.Text}{typeDeclaration.TypeParameterList}");
            }
        }

        var methodName = $"{method.Identifier.Text}{method.TypeParameterList}";
        if (method.ExplicitInterfaceSpecifier is ExplicitInterfaceSpecifierSyntax interfaceSpecifier)
        {
            methodName = $"{interfaceSpecifier}{methodName}";
        }

        nameParts.Add(methodName);
        var qualifiedName = string.Join(".", nameParts);
        var parameters = method.ParameterList.WithoutTrivia();
        var location = method.Identifier.GetLocation().GetLineSpan();
        var line = location.StartLinePosition.Line + 1;

        return $"{qualifiedName}{parameters} (line {line})";
    }
}
