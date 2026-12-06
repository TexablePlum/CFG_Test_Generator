using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.ControlFlow;

internal sealed record ControlFlowGraph(
    IReadOnlyList<ControlFlowNode> Nodes,
    IReadOnlyList<ControlFlowEdge> Edges);

internal sealed record ControlFlowNode(
    int Id,
    ControlFlowNodeKind Kind,
    SyntaxNode? Syntax = null,
    IReadOnlyList<ControlFlowValueReference>? Inputs = null,
    int? ResultSlot = null);

// Read the stored value in place of evaluating this occurrence of the expression again.
internal sealed record ControlFlowValueReference(ExpressionSyntax Expression, int Slot);

internal sealed record ControlFlowEdge(int FromId, int ToId, ControlFlowEdgeKind Kind);

internal enum ControlFlowNodeKind
{
    Entry,
    Statement,
    Condition,
    Return,
    Exit,
    Break,
    Continue,
    LoopHeader,
    Throw,
    CaptureValue
}

internal enum ControlFlowEdgeKind
{
    Next,
    True,
    False,
    Return,
    Break,
    Continue,
    Throw
}
