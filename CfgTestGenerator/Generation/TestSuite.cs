using CfgTestGenerator.Common;

namespace CfgTestGenerator.Generation;

/// <summary>Opis metody i przypadków testowych niezależny od frameworka.</summary>
internal sealed record TestSuite(
    string SourcePath,
    string TargetTypeName,
    string TargetMethodName,
    string TestClassName,
    IReadOnlyList<Type> ParameterTypes,
    IReadOnlyList<RegressionTestCase> Cases);

internal sealed record RegressionTestCase(IReadOnlyList<object> Arguments, ExecutionOutcome Expected);
