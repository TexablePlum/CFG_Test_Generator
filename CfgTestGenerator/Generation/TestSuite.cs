using CfgTestGenerator.Common;

namespace CfgTestGenerator.Generation;

/// <summary>Opis metody i przypadków testowych niezależny od frameworka.</summary>
/// <param name="SourcePath">Ścieżka do pliku zawierającego analizowaną metodę.</param>
/// <param name="TargetTypeName">Nazwa metadanych typu zawierającego metodę.</param>
/// <param name="TargetMethodName">Nazwa metadanych testowanej metody.</param>
/// <param name="TestClassName">Nazwa generowanej klasy testowej.</param>
/// <param name="ParameterTypes">Dokładne typy parametrów w kolejności deklaracji.</param>
/// <param name="Cases">Przypadki przeznaczone do eksportu.</param>
internal sealed record TestSuite(
    string SourcePath,
    string TargetTypeName,
    string TargetMethodName,
    string TestClassName,
    IReadOnlyList<Type> ParameterTypes,
    IReadOnlyList<RegressionTestCase> Cases);

/// <summary>Argumenty i oczekiwany wynik jednego przypadku regresyjnego.</summary>
/// <param name="Arguments">Wartości w kolejności parametrów metody.</param>
/// <param name="Expected">Wartość zwrotna lub typ wyjątku ustalony podczas przebiegu.</param>
internal sealed record RegressionTestCase(IReadOnlyList<object> Arguments, ExecutionOutcome Expected);
