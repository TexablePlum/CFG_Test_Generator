using System.Text;
using System.Xml.Linq;
using CfgTestGenerator.Common;

namespace CfgTestGenerator.Generation;

/// <summary>Tworzy projekt .NET i zapisuje testy w wybranym formacie.</summary>
internal static class TestProjectExporter
{
    private const string TestFileName = "RegressionTests.cs";

    public static Result<string> Export(ITestProjectFormat format, TestSuite suite, string outputDirectory)
    {
        try
        {
            var root = Path.GetFullPath(outputDirectory);
            var projectDirectory = Path.Combine(root, format.ProjectName);
            if (Directory.Exists(projectDirectory) || File.Exists(projectDirectory))
            {
                return new TestExportError($"The test project path already exists: {projectDirectory}");
            }

            var sourcePath = Path.GetFullPath(suite.SourcePath);
            var relativeSourcePath = Path.GetRelativePath(projectDirectory, sourcePath);
            var project = CreateProject(relativeSourcePath, format);
            var tests = format.RenderTests(suite);
            var projectFileName = format.ProjectName + ".csproj";
            SaveProject(root, projectDirectory, projectFileName, project, tests);
            return Path.Combine(projectDirectory, projectFileName);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new TestExportError($"Cannot save the test project: {exception.Message}");
        }
    }

    private static XElement CreateProject(string sourcePath, ITestProjectFormat format)
    {
        var escapedPath = new StringBuilder();
        foreach (var character in sourcePath)
        {
            if (character is '%' or '$' or '@' or '(' or ')' or '\'' or ';' or '?' or '*')
            {
                escapedPath.Append('%').Append(((int)character).ToString("X2"));
            }
            else
            {
                escapedPath.Append(character);
            }
        }

        return new XElement("Project",
            new XAttribute("Sdk", "Microsoft.NET.Sdk"),
            new XElement("PropertyGroup",
                new XElement("TargetFramework", "net10.0"),
                new XElement("IsPackable", "false"),
                new XElement("IsTestProject", "true"),
                new XElement("EnableDefaultCompileItems", "false")),
            new XElement("ItemGroup",
                new XElement("PackageReference", new XAttribute("Include", "Microsoft.NET.Test.Sdk"),
                    new XAttribute("Version", "17.14.1")),
                format.CreatePackageReferences()),
            new XElement("ItemGroup",
                new XElement("Compile", new XAttribute("Include", escapedPath.ToString())),
                new XElement("Compile", new XAttribute("Include", TestFileName))));
    }

    private static void SaveProject(string root, string projectDirectory, string projectFileName, XElement project, string tests)
    {
        var stagingDirectory = Path.Combine(root, $".cfg-export-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDirectory);
        try
        {
            File.WriteAllText(Path.Combine(stagingDirectory, projectFileName), project.ToString());
            File.WriteAllText(Path.Combine(stagingDirectory, TestFileName), tests);
            Directory.Move(stagingDirectory, projectDirectory);
        }
        finally
        {
            if (Directory.Exists(stagingDirectory))
            {
                File.Delete(Path.Combine(stagingDirectory, projectFileName));
                File.Delete(Path.Combine(stagingDirectory, TestFileName));
                Directory.Delete(stagingDirectory);
            }
        }
    }
}
