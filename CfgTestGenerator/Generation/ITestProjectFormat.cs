using System.Xml.Linq;

namespace CfgTestGenerator.Generation;

/// <summary>Pakiety i składnia testów właściwe dla jednego frameworka.</summary>
internal interface ITestProjectFormat
{
    /// <summary>Nazwa frameworka używana przy wyborze formatu z wiersza poleceń.</summary>
    string Name { get; }

    /// <summary>Nazwa katalogu i pliku projektu testowego.</summary>
    string ProjectName { get; }

    /// <summary>Zwraca deklaracje zależności NuGet właściwych dla formatu.</summary>
    IEnumerable<XElement> CreatePackageReferences();

    /// <summary>Zwraca kod źródłowy testów dla podanego zestawu przypadków.</summary>
    string RenderTests(TestSuite suite);

    /// <summary>Sprawdza, czy plik ze starszego eksportu testuje wskazaną metodę.</summary>
    bool MatchesLegacyTests(string source, TestSuite suite) => false;
}
