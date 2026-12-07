using Microsoft.CodeAnalysis;

namespace CfgTestGenerator.ControlFlow;

/// <summary>Gromadzi węzły i krawędzie w trakcie budowy grafu jednej metody.</summary>
internal sealed class GraphConstruction
{
    /// <summary>Identyfikator węzła wejścia do metody.</summary>
    public const int EntryId = 0;

    /// <summary>Węzły w kolejności dodawania, począwszy od wejścia.</summary>
    private readonly List<ControlFlowNode> _nodes = new() { new(EntryId, ControlFlowNodeKind.Entry) };

    /// <summary>Krawędzie z przypisanymi węzłami docelowymi.</summary>
    private readonly List<ControlFlowEdge> _edges = new();

    /// <summary>Krawędzie oczekujące na dodanie węzła wyjścia.</summary>
    private readonly List<OpenEdge> _edgesToExit = new();

    /// <summary>Identyfikator przydzielany następnemu węzłowi.</summary>
    public int NextNodeId => _nodes.Count;

    /// <summary>Dodaje węzeł, łączy z nim przekazane krawędzie i zwraca jego identyfikator.</summary>
    public int AddNode(
        ControlFlowNodeKind kind,
        SyntaxNode? syntax,
        List<OpenEdge> incomingEdges,
        IReadOnlyList<ControlFlowValueReference>? inputs = null,
        int? resultSlot = null)
    {
        var node = new ControlFlowNode(NextNodeId, kind, syntax, inputs, resultSlot);
        _nodes.Add(node);
        ConnectEdges(incomingEdges, node.Id);
        return node.Id;
    }

    /// <summary>Łączy otwarte krawędzie ze wskazanym węzłem docelowym.</summary>
    public void ConnectEdges(List<OpenEdge> incomingEdges, int targetId)
    {
        foreach (var edge in incomingEdges)
        {
            _edges.Add(new ControlFlowEdge(edge.FromId, targetId, edge.Kind));
        }
    }

    /// <summary>Zapamiętuje krawędź do późniejszego połączenia z węzłem wyjścia.</summary>
    public void AddEdgeToExit(int fromId, ControlFlowEdgeKind kind)
    {
        _edgesToExit.Add(new OpenEdge(fromId, kind));
    }

    /// <summary>Dodaje węzeł wyjścia, łączy z nim pozostałe krawędzie i zwraca graf.</summary>
    public ControlFlowGraph Complete(List<OpenEdge> edgesAfterBody)
    {
        _edgesToExit.AddRange(edgesAfterBody);
        AddNode(ControlFlowNodeKind.Exit, null, _edgesToExit);
        return new ControlFlowGraph(_nodes.AsReadOnly(), _edges.AsReadOnly());
    }
}

/// <summary>Krawędź o znanym źródle i rodzaju, oczekująca na wskazanie celu.</summary>
/// <param name="FromId">Identyfikator węzła źródłowego.</param>
/// <param name="Kind">Rodzaj przejścia.</param>
internal sealed record OpenEdge(int FromId, ControlFlowEdgeKind Kind);
