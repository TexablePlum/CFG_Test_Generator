using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Cli;

/// <summary>Wyświetla deklaracje metod i obsługuje wybór z konsoli.</summary>
internal static class MethodSelection
{
    /// <summary>Zwraca wybrane deklaracje, dopuszczając listę numerów lub <c>all</c> w trybie wielu metod.</summary>
    public static Result<MethodDeclarationSyntax[]> Select(
        IReadOnlyList<MethodDeclarationSyntax> methods, bool allowMultiple = false)
    {
        if (methods.Count == 0)
        {
            return new NoMethodDeclarationsError();
        }

        if (methods.Count == 1)
        {
            return new[] { methods[0] };
        }

        for (var index = 0; index < methods.Count; index++)
        {
            Console.WriteLine($"{index + 1}. {Describe(methods[index])}");
        }

        Console.Write(allowMultiple
            ? "Select method numbers separated by commas, or 'all': "
            : "Select a method number: ");
        var input = Console.ReadLine();
        if (allowMultiple && string.Equals(input?.Trim(), "all", StringComparison.OrdinalIgnoreCase))
        {
            return methods.ToArray();
        }

        var choices = allowMultiple ? (input ?? "").Split(',') : new[] { input };
        var selectedNumbers = new HashSet<int>();
        var selectedMethods = new List<MethodDeclarationSyntax>();
        foreach (var choice in choices)
        {
            if (!int.TryParse(choice, out var number) || number < 1 || number > methods.Count)
            {
                return new InvalidSelectionError();
            }

            if (selectedNumbers.Add(number))
            {
                selectedMethods.Add(methods[number - 1]);
            }
        }

        return selectedMethods.ToArray();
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
