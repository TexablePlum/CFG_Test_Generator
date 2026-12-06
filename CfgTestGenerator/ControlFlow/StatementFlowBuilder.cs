using CfgTestGenerator.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CfgTestGenerator.ControlFlow;

/// <summary>Buduje fragmenty grafu odpowiadające instrukcjom i ciałom metod.</summary>
internal sealed partial class StatementFlowBuilder
{
    /// <summary>Graf uzupełniany podczas przetwarzania instrukcji.</summary>
    private readonly GraphConstruction _graph;

    /// <summary>Mechanizm budowania przepływu dla warunków i wyrażeń.</summary>
    private readonly ExpressionFlowBuilder _expressions;

    /// <summary>Wiąże budowę instrukcji i wyrażeń z tym samym grafem.</summary>
    public StatementFlowBuilder(GraphConstruction graph)
    {
        _graph = graph;
        _expressions = new ExpressionFlowBuilder(graph);
    }

    /// <summary>Buduje przepływ dla ciała blokowego lub wyrażeniowego metody.</summary>
    public Result<List<OpenEdge>> BuildBody(MethodDeclarationSyntax method, List<OpenEdge> incomingEdges)
    {
        if (method.Body is BlockSyntax block)
        {
            return BuildBlock(block, incomingEdges, currentLoop: null);
        }

        if (method.ExpressionBody is ArrowExpressionClauseSyntax expressionBody)
        {
            return BuildSimpleStatement(expressionBody, incomingEdges);
        }

        return new GraphBuildError("The CFG builder requires a method body.");
    }

    /// <summary>Wybiera sposób budowy przepływu na podstawie rodzaju instrukcji.</summary>
    private Result<List<OpenEdge>> BuildStatement(StatementSyntax statement, List<OpenEdge> incomingEdges, LoopJumps? currentLoop)
    {
        return statement switch
        {
            BlockSyntax block => BuildBlock(block, incomingEdges, currentLoop),
            EmptyStatementSyntax => incomingEdges,
            IfStatementSyntax conditional => BuildIf(conditional, incomingEdges, currentLoop),
            WhileStatementSyntax loop => BuildPreTestLoop(loop.Statement, loop.Condition, incomingEdges),
            ForStatementSyntax loop => BuildFor(loop, incomingEdges),
            DoStatementSyntax loop => BuildDoWhile(loop, incomingEdges),
            BreakStatementSyntax or ContinueStatementSyntax => BuildLoopJump(statement, incomingEdges, currentLoop),
            LocalDeclarationStatementSyntax or ExpressionStatementSyntax or ReturnStatementSyntax or ThrowStatementSyntax
                => BuildSimpleStatement(statement, incomingEdges),
            _ => new GraphBuildError($"Unsupported statement for CFG construction: {statement.Kind()}.")
        };
    }

    /// <summary>Buduje instrukcje bloku w kolejności źródłowej do wyczerpania krawędzi kontynuacji.</summary>
    private Result<List<OpenEdge>> BuildBlock(
        BlockSyntax block,
        List<OpenEdge> incomingEdges,
        LoopJumps? currentLoop)
    {
        var openEdges = incomingEdges;
        foreach (var childStatement in block.Statements)
        {
            if (openEdges.Count == 0)
            {
                break;
            }

            var childResult = BuildStatement(childStatement, openEdges, currentLoop);
            if (childResult is Result<List<OpenEdge>>.Failure)
            {
                return childResult;
            }

            openEdges = (List<OpenEdge>)childResult;
        }

        return openEdges;
    }

    /// <summary>Łączy warunek z gałęziami instrukcji <see langword="if"/> i zwraca krawędzie kontynuacji.</summary>
    private Result<List<OpenEdge>> BuildIf(
        IfStatementSyntax ifStatement,
        List<OpenEdge> incomingEdges,
        LoopJumps? currentLoop)
    {
        var conditionResult = _expressions.BuildCondition(ifStatement.Condition, incomingEdges);
        if (conditionResult is Result<ConditionBranches>.Failure conditionFailure)
        {
            return conditionFailure.Error;
        }

        var branches = (ConditionBranches)conditionResult;
        var trueResult = BuildStatement(ifStatement.Statement, branches.TrueEdges, currentLoop);
        if (trueResult is Result<List<OpenEdge>>.Failure)
        {
            return trueResult;
        }

        var edgesAfterIf = new List<OpenEdge>((List<OpenEdge>)trueResult);
        var elseStatement = ifStatement.Else?.Statement;
        if (elseStatement is null)
        {
            edgesAfterIf.AddRange(branches.FalseEdges);
            return edgesAfterIf;
        }

        var falseResult = BuildStatement(elseStatement, branches.FalseEdges, currentLoop);
        if (falseResult is Result<List<OpenEdge>>.Failure)
        {
            return falseResult;
        }

        edgesAfterIf.AddRange((List<OpenEdge>)falseResult);
        return edgesAfterIf;
    }

    /// <summary>Buduje przepływ dla deklaracji, wyrażeń, zwrotów wartości i jawnych wyjątków.</summary>
    private Result<List<OpenEdge>> BuildSimpleStatement(SyntaxNode syntax, List<OpenEdge> incomingEdges)
    {
        if (syntax is ReturnStatementSyntax returnStatement)
        {
            return BuildValueNode(ControlFlowNodeKind.Return, syntax, returnStatement.Expression, incomingEdges);
        }

        if (syntax is ArrowExpressionClauseSyntax arrowBody)
        {
            var expression = arrowBody.Expression;
            return BuildValueNode(ControlFlowNodeKind.Return, expression, expression, incomingEdges);
        }

        if (syntax is ThrowStatementSyntax)
        {
            var throwId = _graph.AddNode(ControlFlowNodeKind.Throw, syntax, incomingEdges);
            _graph.AddEdgeToExit(throwId, ControlFlowEdgeKind.Throw);
            return new List<OpenEdge>();
        }

        var declaration = syntax as VariableDeclarationSyntax;
        if (syntax is LocalDeclarationStatementSyntax localDeclaration)
        {
            declaration = localDeclaration.Declaration;
        }

        if (declaration is not null && ExpressionFlowBuilder.ContainsShortCircuit(declaration))
        {
            // Osobne węzły deklaratorów zachowują kolejność inicjalizacji po rozgałęzieniu.
            var openEdges = incomingEdges;
            foreach (var variable in declaration.Variables)
            {
                var variableResult = BuildValueNode(
                    ControlFlowNodeKind.Statement, variable, variable.Initializer?.Value, openEdges);
                if (variableResult is Result<List<OpenEdge>>.Failure)
                {
                    return variableResult;
                }

                openEdges = (List<OpenEdge>)variableResult;
            }

            return openEdges;
        }

        if (syntax is ExpressionStatementSyntax statement)
        {
            return BuildValueNode(ControlFlowNodeKind.Statement, syntax, statement.Expression, incomingEdges);
        }

        return BuildValueNode(ControlFlowNodeKind.Statement, syntax, syntax as ExpressionSyntax, incomingEdges);
    }

    /// <summary>Dodaje węzeł instrukcji lub zwrotu wartości po przygotowaniu przepływu jej obliczenia.</summary>
    private Result<List<OpenEdge>> BuildValueNode(
        ControlFlowNodeKind kind,
        SyntaxNode syntax,
        ExpressionSyntax? value,
        List<OpenEdge> incomingEdges)
    {
        var flow = new ExpressionFlow(incomingEdges);
        if (value is not null)
        {
            var result = _expressions.PrepareExpression(value, incomingEdges);
            if (result is Result<ExpressionFlow>.Failure failure)
            {
                return failure.Error;
            }

            flow = (ExpressionFlow)result;
        }

        var nodeId = _graph.AddNode(kind, syntax, flow.Edges, flow.Inputs);
        if (kind == ControlFlowNodeKind.Return)
        {
            _graph.AddEdgeToExit(nodeId, ControlFlowEdgeKind.Return);
            return new List<OpenEdge>();
        }

        return new List<OpenEdge> { new(nodeId, ControlFlowEdgeKind.Next) };
    }
}
