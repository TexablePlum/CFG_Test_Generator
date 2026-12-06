using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.ControlFlow;

internal sealed partial class StatementFlowBuilder
{
    /// <summary>Buduje inicjalizację pętli <see langword="for"/> i łączy ją z przebiegiem iteracji.</summary>
    private Result<List<OpenEdge>> BuildFor(ForStatementSyntax forStatement, List<OpenEdge> incomingEdges)
    {
        Result<List<OpenEdge>> initializerResult;
        if (forStatement.Declaration is not null)
        {
            initializerResult = BuildSimpleStatement(forStatement.Declaration, incomingEdges);
        }
        else
        {
            initializerResult = BuildHeaderExpressions(forStatement.Initializers, incomingEdges);
        }

        if (initializerResult is Result<List<OpenEdge>>.Failure)
        {
            return initializerResult;
        }

        return BuildPreTestLoop(
            forStatement.Statement,
            forStatement.Condition,
            (List<OpenEdge>)initializerResult,
            forStatement.Incrementors);
    }

    /// <summary>Buduje ciało pętli i łączy jego kontynuacje z warunkiem sprawdzanym po iteracji.</summary>
    private Result<List<OpenEdge>> BuildDoWhile(DoStatementSyntax doStatement, List<OpenEdge> incomingEdges)
    {
        // Przy pustym ciele pierwszym węzłem pętli jest warunek.
        var loopStartId = _graph.NextNodeId;
        var loopJumps = new LoopJumps();
        var loopBodyResult = BuildStatement(doStatement.Statement, incomingEdges, loopJumps);
        if (loopBodyResult is Result<List<OpenEdge>>.Failure)
        {
            return loopBodyResult;
        }

        var edgesToCondition = (List<OpenEdge>)loopBodyResult;
        edgesToCondition.AddRange(loopJumps.ContinueEdges);
        if (edgesToCondition.Count == 0)
        {
            return loopJumps.BreakEdges;
        }

        var loopConditionResult = _expressions.BuildCondition(doStatement.Condition, edgesToCondition);
        if (loopConditionResult is Result<ConditionBranches>.Failure loopConditionFailure)
        {
            return loopConditionFailure.Error;
        }

        var loopBranches = (ConditionBranches)loopConditionResult;
        _graph.ConnectEdges(loopBranches.TrueEdges, loopStartId);

        var edgesAfterLoop = loopBranches.FalseEdges;
        edgesAfterLoop.AddRange(loopJumps.BreakEdges);
        return edgesAfterLoop;
    }

    /// <summary>Buduje pętlę z warunkiem przed ciałem lub z bezwarunkowym początkiem iteracji.</summary>
    private Result<List<OpenEdge>> BuildPreTestLoop(
        StatementSyntax loopBody,
        ExpressionSyntax? condition,
        List<OpenEdge> incomingEdges,
        SeparatedSyntaxList<ExpressionSyntax> incrementors = default)
    {
        // Krawędzie powrotne prowadzą do pierwszego węzła warunku albo bezwarunkowego wejścia.
        var loopStartId = _graph.NextNodeId;
        List<OpenEdge> edgesToBody;
        List<OpenEdge> edgesAfterLoop;
        if (condition is null)
        {
            var headerId = _graph.AddNode(ControlFlowNodeKind.LoopHeader, null, incomingEdges);
            edgesToBody = new List<OpenEdge> { new(headerId, ControlFlowEdgeKind.Next) };
            edgesAfterLoop = new List<OpenEdge>();
        }
        else
        {
            var conditionResult = _expressions.BuildCondition(condition, incomingEdges);
            if (conditionResult is Result<ConditionBranches>.Failure conditionFailure)
            {
                return conditionFailure.Error;
            }

            var branches = (ConditionBranches)conditionResult;
            edgesToBody = branches.TrueEdges;
            edgesAfterLoop = branches.FalseEdges;
        }

        var loopJumps = new LoopJumps();
        var loopBodyResult = BuildStatement(loopBody, edgesToBody, loopJumps);
        if (loopBodyResult is Result<List<OpenEdge>>.Failure)
        {
            return loopBodyResult;
        }

        // Koniec ciała i continue prowadzą do kroku iteracji, jeśli występuje.
        var edgesToNextIteration = (List<OpenEdge>)loopBodyResult;
        edgesToNextIteration.AddRange(loopJumps.ContinueEdges);
        if (edgesToNextIteration.Count > 0)
        {
            var incrementResult = BuildHeaderExpressions(incrementors, edgesToNextIteration);
            if (incrementResult is Result<List<OpenEdge>>.Failure)
            {
                return incrementResult;
            }

            _graph.ConnectEdges((List<OpenEdge>)incrementResult, loopStartId);
        }

        edgesAfterLoop.AddRange(loopJumps.BreakEdges);
        return edgesAfterLoop;
    }

    /// <summary>Łączy inicjalizatory lub kroki iteracji pętli <see langword="for"/> w kolejności źródłowej.</summary>
    private Result<List<OpenEdge>> BuildHeaderExpressions(
        SeparatedSyntaxList<ExpressionSyntax> expressions,
        List<OpenEdge> incomingEdges)
    {
        var openEdges = incomingEdges;
        foreach (var expression in expressions)
        {
            var expressionResult = BuildSimpleStatement(expression, openEdges);
            if (expressionResult is Result<List<OpenEdge>>.Failure)
            {
                return expressionResult;
            }

            openEdges = (List<OpenEdge>)expressionResult;
        }

        return openEdges;
    }

    /// <summary>Dodaje węzeł skoku i zapisuje otwartą krawędź dla najbliższej pętli.</summary>
    private Result<List<OpenEdge>> BuildLoopJump(
        StatementSyntax statement,
        List<OpenEdge> incomingEdges,
        LoopJumps? currentLoop)
    {
        if (currentLoop is null)
        {
            return new GraphBuildError($"{statement.Kind()} requires an enclosing loop.");
        }

        if (statement is BreakStatementSyntax)
        {
            var breakId = _graph.AddNode(ControlFlowNodeKind.Break, statement, incomingEdges);
            currentLoop.BreakEdges.Add(new OpenEdge(breakId, ControlFlowEdgeKind.Break));
        }
        else
        {
            var continueId = _graph.AddNode(ControlFlowNodeKind.Continue, statement, incomingEdges);
            currentLoop.ContinueEdges.Add(new OpenEdge(continueId, ControlFlowEdgeKind.Continue));
        }

        return new List<OpenEdge>();
    }

    /// <summary>Przechowuje otwarte krawędzie skoków należących do jednej pętli.</summary>
    private sealed class LoopJumps
    {
        /// <summary>Krawędzie skoków prowadzących za pętlę.</summary>
        public List<OpenEdge> BreakEdges { get; } = new();

        /// <summary>Krawędzie skoków prowadzących do punktu kontynuacji pętli.</summary>
        public List<OpenEdge> ContinueEdges { get; } = new();
    }
}
