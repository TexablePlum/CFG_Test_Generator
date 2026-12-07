using System.Text;
using System.Xml;
using System.Xml.Linq;
using CfgTestGenerator.Analysis;
using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CfgTestGenerator.Generation;

/// <summary>Tworzy lub uzupełnia projekt .NET z testami w wybranym formacie.</summary>
internal static class TestProjectExporter
{
    /// <summary>Nazwa właściwości identyfikującej format projektu generatora.</summary>
    private const string FormatProperty = "CfgTestGeneratorFormat";

    /// <summary>Etykieta grupy źródeł dołączonych do projektu testowego.</summary>
    private const string SourceGroupLabel = "CfgTestGeneratorSources";

    /// <summary>Nazwa pliku testów zapisywanego przez wcześniejszy eksporter.</summary>
    private const string LegacyTestFile = "RegressionTests.cs";

    /// <summary>Dopisuje nowe zestawy do projektu, zachowuje istniejące testy i zwraca ścieżkę do projektu.</summary>
    public static Result<string> Export(ITestProjectFormat format, IReadOnlyList<TestSuite> suites, string outputDirectory)
    {
        if (suites.Count == 0)
        {
            return new TestExportError("No test suites were supplied for export.");
        }

        try
        {
            var root = Path.GetFullPath(outputDirectory);
            var projectDirectory = Path.Combine(root, format.ProjectName);
            var projectPath = Path.Combine(projectDirectory, format.ProjectName + ".csproj");
            Directory.CreateDirectory(root);
            using var exportLock = new FileStream(Path.Combine(root, $".{format.ProjectName}.export.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

            var projectExists = File.Exists(projectPath);
            if (!projectExists && (Directory.Exists(projectDirectory) || File.Exists(projectDirectory)))
            {
                return new TestExportError($"The output path is occupied: {projectDirectory}");
            }

            var project = projectExists ? XElement.Load(projectPath) : CreateProject(format);
            var itemGroups = project.Elements("ItemGroup").ToArray();
            var legacyGroup = itemGroups.FirstOrDefault(group => group.Elements("Compile")
                .Any(item => (string?)item.Attribute("Include") == LegacyTestFile));
            var savedFormat = (string?)project.Elements("PropertyGroup").Elements(FormatProperty).FirstOrDefault();
            var packages = itemGroups.Elements("PackageReference").Select(item => (string?)item.Attribute("Include")).ToHashSet();
            var isLegacyProject = savedFormat is null && legacyGroup is not null &&
                packages.Contains("Microsoft.NET.Test.Sdk") &&
                format.CreatePackageReferences().All(item => packages.Contains((string?)item.Attribute("Include")));
            if (savedFormat != format.Name && !isLegacyProject)
            {
                return new TestExportError($"The existing project was not generated in the {format.Name} format: {projectPath}");
            }

            var legacyPath = Path.Combine(projectDirectory, LegacyTestFile);
            var legacyTests = legacyGroup is not null && File.Exists(legacyPath)
                ? File.ReadAllText(legacyPath).ReplaceLineEndings("\n")
                : null;
            var pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            var includes = itemGroups.Elements("Compile").Select(item => (string?)item.Attribute("Include"))
                .OfType<string>().ToHashSet(pathComparer);
            var sourceGroups = itemGroups.Where(group => (string?)group.Attribute("Label") == SourceGroupLabel ||
                group == legacyGroup);
            var sourceIncludes = sourceGroups.SelectMany(group => group.Elements("Compile"))
                .Select(item => (string?)item.Attribute("Include")).OfType<string>()
                .Where(path => path != LegacyTestFile).ToHashSet(pathComparer);
            var newSources = new XElement("ItemGroup", new XAttribute("Label", SourceGroupLabel));
            var newTests = new XElement("ItemGroup");
            var newFiles = new Dictionary<string, string>(pathComparer);
            foreach (var suite in suites)
            {
                var sourcePath = Path.GetFullPath(suite.SourcePath);
                var sourceInclude = EscapePath(Path.GetRelativePath(projectDirectory, sourcePath));
                if (legacyTests is not null && legacyGroup!.Elements("Compile").Any(item =>
                    pathComparer.Equals((string?)item.Attribute("Include"), sourceInclude)) &&
                    format.MatchesLegacyTests(legacyTests, suite))
                {
                    continue;
                }

                sourceIncludes.Add(sourceInclude);
                if (includes.Add(sourceInclude))
                {
                    newSources.Add(new XElement("Compile", new XAttribute("Include", sourceInclude)));
                }

                var testName = suite.TestClassName + ".cs";
                var testPath = Path.Combine(projectDirectory, testName);
                var testAlreadyLinked = !includes.Add(testName);
                if (testAlreadyLinked && File.Exists(testPath))
                {
                    continue;
                }

                var contents = format.RenderTests(suite);
                if (File.Exists(testPath))
                {
                    if (File.ReadAllText(testPath) != contents)
                    {
                        return new TestExportError($"The test file already exists: {testPath}");
                    }
                }
                else
                {
                    newFiles.TryAdd(testName, contents);
                }

                if (!testAlreadyLinked)
                {
                    newTests.Add(new XElement("Compile", new XAttribute("Include", testName)));
                }
            }

            if (projectExists && !newSources.HasElements && !newTests.HasElements && newFiles.Count == 0)
            {
                return projectPath;
            }

            if (sourceIncludes.Count > 1)
            {
                var sourceCheck = ValidateSources(projectDirectory, sourceIncludes);
                if (sourceCheck is Result.Failure failure)
                {
                    return failure.Error;
                }
            }

            if (newSources.HasElements)
            {
                project.Add(newSources);
            }

            if (newTests.HasElements)
            {
                project.Add(newTests);
            }

            SaveProject(root, projectPath, projectExists, project, newFiles);
            return projectPath;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or XmlException)
        {
            return new TestExportError($"Cannot save the test project: {exception.Message}");
        }
    }

    /// <summary>Sprawdza wspólną kompilację plików źródłowych przed aktualizacją projektu.</summary>
    private static Result ValidateSources(string projectDirectory, IEnumerable<string> sourceIncludes)
    {
        var trees = sourceIncludes.Select(include =>
        {
            var path = Path.GetFullPath(Uri.UnescapeDataString(include), projectDirectory);
            return CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path);
        });
        var compilation = MethodAnalyzer.CreateCompilation(trees);
        if (compilation is Result<CSharpCompilation>.Failure failure)
        {
            return failure.Error;
        }

        var error = ((CSharpCompilation)compilation).GetDiagnostics()
            .FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        if (error is not null)
        {
            return new TestExportError($"The linked source files must compile together. {error}");
        }

        return new Result.Success();
    }

    /// <summary>Koduje znaki ścieżki wymagające zapisu procentowego w MSBuild.</summary>
    private static string EscapePath(string sourcePath)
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

        return escapedPath.ToString();
    }

    /// <summary>Tworzy szablon projektu .NET z pakietami wybranego formatu.</summary>
    private static XElement CreateProject(ITestProjectFormat format)
    {
        return new XElement("Project",
            new XAttribute("Sdk", "Microsoft.NET.Sdk"),
            new XElement("PropertyGroup",
                new XElement("TargetFramework", "net10.0"),
                new XElement("IsPackable", "false"),
                new XElement("IsTestProject", "true"),
                new XElement("EnableDefaultCompileItems", "false"),
                new XElement(FormatProperty, format.Name)),
            new XElement("ItemGroup",
                new XElement("PackageReference", new XAttribute("Include", "Microsoft.NET.Test.Sdk"),
                    new XAttribute("Version", "17.14.1")),
                format.CreatePackageReferences()));
    }

    /// <summary>Zapisuje komplet plików przed publikacją i aktualizuje istniejący plik projektu na końcu.</summary>
    private static void SaveProject(
        string root, string projectPath, bool projectExists, XElement project, IReadOnlyDictionary<string, string> files)
    {
        var projectDirectory = Path.GetDirectoryName(projectPath)!;
        var stagingDirectory = Path.Combine(root, $".cfg-export-{Guid.NewGuid():N}");
        var stagedProject = Path.Combine(stagingDirectory, Path.GetFileName(projectPath));
        var addedFiles = new List<string>();
        Directory.CreateDirectory(stagingDirectory);
        try
        {
            File.WriteAllText(stagedProject, project.ToString());
            foreach (var (name, contents) in files)
            {
                File.WriteAllText(Path.Combine(stagingDirectory, name), contents);
            }

            if (!projectExists)
            {
                Directory.Move(stagingDirectory, projectDirectory);
                return;
            }

            foreach (var name in files.Keys)
            {
                var target = Path.Combine(projectDirectory, name);
                File.Move(Path.Combine(stagingDirectory, name), target);
                addedFiles.Add(target);
            }

            File.Move(stagedProject, projectPath, overwrite: true);
        }
        catch
        {
            foreach (var path in addedFiles)
            {
                File.Delete(path);
            }

            throw;
        }
        finally
        {
            if (Directory.Exists(stagingDirectory))
            {
                File.Delete(stagedProject);
                foreach (var name in files.Keys)
                {
                    File.Delete(Path.Combine(stagingDirectory, name));
                }

                Directory.Delete(stagingDirectory);
            }
        }
    }
}
