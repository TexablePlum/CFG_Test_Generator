using System.Xml.Linq;

namespace CfgTestGenerator.Generation;

/// <summary>Pakiety i składnia testów właściwe dla jednego frameworka.</summary>
internal interface ITestProjectFormat
{
    string Name { get; }
    string ProjectName { get; }

    IEnumerable<XElement> CreatePackageReferences();
    string RenderTests(TestSuite suite);
}
