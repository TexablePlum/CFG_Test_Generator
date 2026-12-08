#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using Xunit;

public sealed class CfgTests_Cycles_B36098EC74F4
{
    public static IEnumerable<object?[]> Cases()
    {
        yield return new object?[] { new object[] { 0, 0 }, null, "System.ArgumentOutOfRangeException" };
        yield return new object?[] { new object[] { 0, 1 }, 0, null };
        yield return new object?[] { new object[] { 1, 1 }, 1, null };
        yield return new object?[] { new object[] { 5, 1 }, 4, null };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ReproducesObservedOutcome(object[] arguments, object? expected, string? exceptionType)
    {
        var targetType = typeof(CfgTests_Cycles_B36098EC74F4).Assembly.GetType("Battery", throwOnError: true)!;
        var method = targetType.GetMethod(
            "Cycles",
            genericParameterCount: 0,
            bindingAttr: BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
            types: new Type[] { typeof(global::System.Int32), typeof(global::System.Int32) });

        Assert.NotNull(method);
        if (exceptionType is not null)
        {
            var exception = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, arguments));
            Assert.Equal(exceptionType, exception.InnerException?.GetType().FullName);
            return;
        }

        Assert.Equal(expected, method.Invoke(null, arguments));
    }
}