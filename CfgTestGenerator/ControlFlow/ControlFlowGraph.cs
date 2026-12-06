using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.ControlFlow;

internal sealed record ControlFlowGraph(
    IReadOnlyList<ControlFlowNode> Nodes,
    IReadOnlyList<ControlFlowEdge> Edges);

internal sealed record ControlFlowNode(int Id, ControlFlowNodeKind Kind, StatementSyntax? Statement = null);

internal sealed record ControlFlowEdge(int FromId, int ToId, ControlFlowEdgeKind Kind);

internal enum ControlFlowNodeKind
{
    Entry,
    Statement,
    Return,
    Exit
}

internal enum ControlFlowEdgeKind
{
    Next,
    Return
}
