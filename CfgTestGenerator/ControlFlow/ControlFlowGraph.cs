using Microsoft.CodeAnalysis;

namespace CfgTestGenerator.ControlFlow;

internal sealed record ControlFlowGraph(
    IReadOnlyList<ControlFlowNode> Nodes,
    IReadOnlyList<ControlFlowEdge> Edges);

internal sealed record ControlFlowNode(int Id, ControlFlowNodeKind Kind, SyntaxNode? Syntax = null);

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
    Throw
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
