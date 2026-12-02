using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Cli;

internal static class MethodSelection
{
    public static Result<MethodDeclarationSyntax> Select(IReadOnlyList<MethodDeclarationSyntax> methods)
    {
        if (methods.Count == 0)
        {
            return new Error("The source file contains no method declarations.");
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
            return new Error("Select a number from the list.");
        }

        return methods[number - 1];
    }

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
