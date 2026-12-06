using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.ControlFlow;

/// <summary>Graf przepływu sterowania jednej metody.</summary>
/// <param name="Nodes">Węzły w kolejności tworzenia.</param>
/// <param name="Edges">Skierowane krawędzie grafu.</param>
internal sealed record ControlFlowGraph(IReadOnlyList<ControlFlowNode> Nodes, IReadOnlyList<ControlFlowEdge> Edges);

/// <summary>Węzeł grafu opisujący operację lub punkt przepływu sterowania.</summary>
/// <param name="Id">Identyfikator węzła w grafie.</param>
/// <param name="Kind">Rola węzła w przepływie sterowania.</param>
/// <param name="Syntax">Powiązany węzeł składni kompilatora Roslyn, jeśli występuje.</param>
/// <param name="Inputs">Odwołania do wartości używanych w miejsce wskazanych wyrażeń.</param>
/// <param name="ResultSlot">Identyfikator wartości tymczasowej zapisywanej przez węzeł.</param>
internal sealed record ControlFlowNode(
    int Id,
    ControlFlowNodeKind Kind,
    SyntaxNode? Syntax = null,
    IReadOnlyList<ControlFlowValueReference>? Inputs = null,
    int? ResultSlot = null);

/// <summary>Powiązanie wystąpienia wyrażenia z wcześniej zapisaną wartością.</summary>
/// <param name="Expression">Wystąpienie wyrażenia zastępowane zapisaną wartością.</param>
/// <param name="Slot">Identyfikator zapisanej wartości tymczasowej.</param>
internal sealed record ControlFlowValueReference(ExpressionSyntax Expression, int Slot);

/// <summary>Skierowane przejście między węzłami grafu.</summary>
/// <param name="FromId">Identyfikator węzła źródłowego.</param>
/// <param name="ToId">Identyfikator węzła docelowego.</param>
/// <param name="Kind">Rodzaj przejścia.</param>
internal sealed record ControlFlowEdge(int FromId, int ToId, ControlFlowEdgeKind Kind);

/// <summary>Rodzaje węzłów przepływu sterowania.</summary>
internal enum ControlFlowNodeKind
{
    /// <summary>Wejście do metody.</summary>
    Entry,

    /// <summary>Instrukcja, deklaracja lub wyrażenie z przejściem sekwencyjnym.</summary>
    Statement,

    /// <summary>Sprawdzenie warunku z wyjściami dla wyników <c>true</c> i <c>false</c>.</summary>
    Condition,

    /// <summary>Zwrot wartości przez <see langword="return"/> lub ciało wyrażeniowe metody.</summary>
    Return,

    /// <summary>Wspólne wyjście z metody.</summary>
    Exit,

    /// <summary>Przerwanie pętli.</summary>
    Break,

    /// <summary>Pominięcie pozostałej części ciała bieżącej iteracji.</summary>
    Continue,

    /// <summary>Początek iteracji pętli <see langword="for"/> z pominiętym warunkiem.</summary>
    LoopHeader,

    /// <summary>Jawne zgłoszenie wyjątku.</summary>
    Throw,

    /// <summary>Zapis wartości wyrażenia do wskazanego miejsca tymczasowego.</summary>
    CaptureValue
}

/// <summary>Rodzaje przejść między węzłami grafu.</summary>
internal enum ControlFlowEdgeKind
{
    /// <summary>Przejście bez warunku i bez jawnego skoku.</summary>
    Next,

    /// <summary>Przejście dla wyniku <c>true</c> węzła warunku.</summary>
    True,

    /// <summary>Przejście dla wyniku <c>false</c> węzła warunku.</summary>
    False,

    /// <summary>Przejście do wyjścia metody po zwróceniu wartości.</summary>
    Return,

    /// <summary>Przejście za najbliższą pętlę po <see langword="break"/>.</summary>
    Break,

    /// <summary>Przejście do kroku iteracji, warunku lub początku kolejnej iteracji.</summary>
    Continue,

    /// <summary>Przejście do wyjścia metody po jawnym zgłoszeniu wyjątku.</summary>
    Throw
}
