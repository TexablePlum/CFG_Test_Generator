using CfgTestGenerator.ControlFlow;
using CfgTestGenerator.Tracing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.Coverage;

/// <summary>Buduje kombinacje argumentów do sprawdzania pokrycia krawędzi grafu.</summary>
internal static class InputCandidates
{
    /// <summary>Zwraca kombinacje w kolejności rosnącej sumy indeksów w listach wartości parametrów.</summary>
    public static IEnumerable<object[]> Enumerate(IMethodSymbol method, SemanticModel model, ControlFlowGraph graph)
    {
        var thresholds = ReadConstants(model, graph, conditions: true).ToArray();
        var otherConstants = ReadConstants(model, graph, conditions: false).ToArray();
        var domains = method.Parameters
            .Select(parameter => BuildDomain(parameter.Type.SpecialType, thresholds, otherConstants))
            .ToArray();

        var pending = new PriorityQueue<(int[] Indices, int LastPosition), int>();
        pending.Enqueue((new int[domains.Length], 0), 0);
        while (pending.TryDequeue(out var item, out var distance))
        {
            var arguments = new object[domains.Length];
            for (var index = 0; index < arguments.Length; index++)
            {
                arguments[index] = domains[index][item.Indices[index]];
            }

            yield return arguments;

            // Zmieniamy pozycje w rosnącej kolejności, aby każdą kombinację odwiedzić raz.
            for (var index = item.LastPosition; index < domains.Length; index++)
            {
                if (item.Indices[index] + 1 < domains[index].Length)
                {
                    var next = (int[])item.Indices.Clone();
                    next[index]++;
                    pending.Enqueue((next, index), distance + 1);
                }
            }
        }
    }

    /// <summary>Tworzy listę wartości danego typu, uwzględniając dla liczb stałe z kodu, ich sąsiadów i wartości skrajne.</summary>
    private static object[] BuildDomain(SpecialType type, object[] thresholds, object[] otherConstants)
    {
        if (type == SpecialType.System_Boolean)
        {
            return new object[] { false, true };
        }

        var values = new List<object>();
        var seen = new HashSet<object>();

        Add(ExpressionEvaluator.ConvertValue(0, type));
        Add(ExpressionEvaluator.ConvertValue(1, type));
        Add(ExpressionEvaluator.ConvertValue(-1, type));
        foreach (var constant in thresholds.Concat(otherConstants))
        {
            var value = ExpressionEvaluator.ConvertValue(constant, type);
            Add(value);
            switch (value)
            {
                case int number:
                    if (number > int.MinValue) Add(number - 1);
                    if (number < int.MaxValue) Add(number + 1);
                    break;
                case long number:
                    if (number > long.MinValue) Add(number - 1);
                    if (number < long.MaxValue) Add(number + 1);
                    break;
                case float number:
                    Add(float.BitDecrement(number));
                    Add(float.BitIncrement(number));
                    break;
                case double number:
                    Add(double.BitDecrement(number));
                    Add(double.BitIncrement(number));
                    break;
            }
        }

        foreach (var value in new[] { 10, -10, 100, -100, 1000, -1000 })
        {
            Add(ExpressionEvaluator.ConvertValue(value, type));
        }

        switch (type)
        {
            case SpecialType.System_Int32:
                Add(int.MinValue);
                Add(int.MaxValue);
                break;
            case SpecialType.System_Int64:
                Add(long.MinValue);
                Add(long.MaxValue);
                break;
            case SpecialType.System_Single:
                Add(-0.0f);
                Add(float.MinValue);
                Add(float.MaxValue);
                Add(float.NegativeInfinity);
                Add(float.PositiveInfinity);
                Add(float.NaN);
                break;
            case SpecialType.System_Double:
                Add(-0.0);
                Add(double.MinValue);
                Add(double.MaxValue);
                Add(double.NegativeInfinity);
                Add(double.PositiveInfinity);
                Add(double.NaN);
                break;
        }

        return values.ToArray();

        void Add(object value)
        {
            // Wartości +0 i -0 mogą prowadzić do różnych wyników działań zmiennoprzecinkowych.
            object key = value switch
            {
                float number => BitConverter.SingleToInt32Bits(number),
                double number => BitConverter.DoubleToInt64Bits(number),
                _ => value
            };
            if (seen.Add(key))
            {
                values.Add(value);
            }
        }
    }

    /// <summary>Odczytuje stałe liczbowe z warunków albo z pozostałych węzłów grafu.</summary>
    private static IEnumerable<object> ReadConstants(SemanticModel model, ControlFlowGraph graph, bool conditions)
    {
        foreach (var node in graph.Nodes)
        {
            if ((node.Kind == ControlFlowNodeKind.Condition) != conditions || node.Syntax?.SyntaxTree != model.SyntaxTree)
            {
                continue;
            }

            foreach (var expression in node.Syntax.DescendantNodesAndSelf().OfType<ExpressionSyntax>())
            {
                var constant = model.GetConstantValue(expression);
                if (constant.HasValue && constant.Value is int or long or float or double)
                {
                    yield return constant.Value;
                }
            }
        }
    }
}
