using CfgTestGenerator.Analysis;
using CfgTestGenerator.Common;
using CfgTestGenerator.ControlFlow;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CfgTestGenerator.Tests;

public sealed class ControlFlowGraphBuilderTests
{
    [Fact]
    public void Build_ConnectsLinearStatementsInExecutionOrder()
    {
        var method = ReadValidatedMethod("""
            static int Compute(int x)
            {
                int result = x + 1;
                result *= 2;
                return result;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[]
            {
                (0, ControlFlowNodeKind.Entry),
                (1, ControlFlowNodeKind.Statement),
                (2, ControlFlowNodeKind.Statement),
                (3, ControlFlowNodeKind.Return),
                (4, ControlFlowNodeKind.Exit)
            },
            graph.Nodes.Select(node => (node.Id, node.Kind)));
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Return)
            },
            graph.Edges);

        Assert.Same(method.Body!.Statements[0], graph.Nodes[1].Syntax);
        Assert.Same(method.Body.Statements[1], graph.Nodes[2].Syntax);
        Assert.Same(method.Body.Statements[2], graph.Nodes[3].Syntax);
    }

    [Fact]
    public void Build_EndsThePathAtTheFirstReturn()
    {
        var method = ReadValidatedMethod("static int Compute(int x) { return x; x++; }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[] { ControlFlowNodeKind.Entry, ControlFlowNodeKind.Return, ControlFlowNodeKind.Exit },
            graph.Nodes.Select(node => node.Kind));
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_ConnectsBothReturnsFromAnIfWithoutElse()
    {
        var method = ReadValidatedMethod("""
            static int Score(int x)
            {
                if (x > 0)
                {
                    return 1;
                }

                return 0;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[]
            {
                (0, ControlFlowNodeKind.Entry),
                (1, ControlFlowNodeKind.Condition),
                (2, ControlFlowNodeKind.Return),
                (3, ControlFlowNodeKind.Return),
                (4, ControlFlowNodeKind.Exit)
            },
            graph.Nodes.Select(node => (node.Id, node.Kind)));
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Return)
            },
            graph.Edges);

        var ifStatement = Assert.IsType<IfStatementSyntax>(method.Body!.Statements[0]);
        Assert.Same(ifStatement.Condition, graph.Nodes[1].Syntax);
    }

    [Fact]
    public void Build_JoinsTheBranchesAtTheStatementAfterTheIf()
    {
        var method = ReadValidatedMethod("static int Score(int x) { if (x > 0) x += 1; return x; }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Theory]
    [InlineData("{ }")]
    [InlineData(";")]
    public void Build_PreservesBothEdgesWhenTheBodyOfTheIfIsEmpty(string body)
    {
        var method = ReadValidatedMethod($"static int Score(int x) {{ if (x > 0) {body} return x; }}");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_ConnectsTheFalseEdgeToExitWhenThereIsNoFollowingStatement()
    {
        var method = ReadValidatedMethod("static int Score() { if (true) return 1; }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_JoinsTheIfAndElseBranchesAtTheFollowingStatement()
    {
        var method = ReadValidatedMethod("""
            static int Score(int x)
            {
                if (x > 0)
                    x += 1;
                else
                    x -= 1;

                return x;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_EndsOnlyTheElseBranchWhenItReturns()
    {
        var method = ReadValidatedMethod("""
            static int Score(int x)
            {
                if (x > 0)
                    x += 1;
                else
                    return 0;

                return x;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_StopsAfterIfWhenBothBranchesReturn()
    {
        var method = ReadValidatedMethod("""
            static int Score(int x)
            {
                if (x > 0)
                    return 1;
                else
                    return 0;

                x++;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_FollowsTheFalseBranchToTheElseIfCondition()
    {
        var method = ReadValidatedMethod("""
            public static int Sign(long x)
            {
                if (x > 0)
                {
                    return 1;
                }
                else if (x < 0)
                {
                    return -1;
                }

                return 0;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);

        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.True),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 6, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(4, 6, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(5, 6, ControlFlowEdgeKind.Return)
            },
            graph.Edges);

        var firstIf = Assert.IsType<IfStatementSyntax>(method.Body!.Statements[0]);
        var secondIf = Assert.IsType<IfStatementSyntax>(firstIf.Else?.Statement);
        Assert.Same(firstIf.Condition, graph.Nodes[1].Syntax);
        Assert.Same(secondIf.Condition, graph.Nodes[3].Syntax);
    }

    [Fact]
    public void Build_SkipsTheRightOperandOfAndWhenTheLeftOperandIsFalse()
    {
        var method = ReadValidatedMethod("""
            public static bool AreBothPositive(double x, double y)
            {
                if (x > 0 && y > 0)
                {
                    return true;
                }

                return false;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                ControlFlowNodeKind.Entry,
                ControlFlowNodeKind.Condition,
                ControlFlowNodeKind.Condition,
                ControlFlowNodeKind.Return,
                ControlFlowNodeKind.Return,
                ControlFlowNodeKind.Exit
            },
            graph.Nodes.Select(node => node.Kind));
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 4, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.Return)
            },
            graph.Edges);

        var ifStatement = Assert.IsType<IfStatementSyntax>(method.Body!.Statements[0]);
        var condition = Assert.IsType<BinaryExpressionSyntax>(ifStatement.Condition);
        Assert.Same(condition.Left, graph.Nodes[1].Syntax);
        Assert.Same(condition.Right, graph.Nodes[2].Syntax);
    }

    [Theory]
    [InlineData("(a && b) && c")]
    [InlineData("a && (b && c)")]
    public void Build_RoutesEachFalseOperandOfAndToElse(string condition)
    {
        var method = ReadValidatedMethod($$"""
            static int Score(bool a, bool b, bool c)
            {
                if ({{condition}}) return 1;
                else return 0;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 6, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(5, 6, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_SkipsTheRightOperandOfOrWhenTheLeftOperandIsTrue()
    {
        var method = ReadValidatedMethod("static int Score(bool a, bool b) { if (a || b) return 1; return 0; }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.False),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_RoutesBothTrueOutcomesOfParenthesizedOrToTheNextOperand()
    {
        var method = ReadValidatedMethod("""
            static int Score(bool a, bool b, bool c)
            {
                if ((a || b) && c) return 1;
                else return 0;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.False),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 6, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(5, 6, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_RespectsAndPrecedenceInsideOr()
    {
        var method = ReadValidatedMethod("""
            static int Score(bool a, bool b, bool c)
            {
                if (a || b && c) return 1;
                else return 0;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 4, ControlFlowEdgeKind.True),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 6, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(5, 6, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_ReversesTheBranchesOfNegatedAnd()
    {
        var method = ReadValidatedMethod("static int Score(bool a, bool b) { if (!(a && b)) return 1; return 0; }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.True),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_ContinuesAfterNegatedOrWhenBothOperandsAreFalse()
    {
        var method = ReadValidatedMethod("""
            static int Score(bool a, bool b, bool c)
            {
                if (!(a || b) && c) return 1;
                else return 0;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 5, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 5, ControlFlowEdgeKind.True),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 6, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(5, 6, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_RechecksTheWhileConditionAfterTheBody()
    {
        var method = ReadValidatedMethod("""
            static int CountDown(int value)
            {
                while (value > 0)
                {
                    value--;
                }

                return value;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                ControlFlowNodeKind.Entry,
                ControlFlowNodeKind.Condition,
                ControlFlowNodeKind.Statement,
                ControlFlowNodeKind.Return,
                ControlFlowNodeKind.Exit
            },
            graph.Nodes.Select(node => node.Kind));
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Return)
            },
            graph.Edges);

        var loop = Assert.IsType<WhileStatementSyntax>(method.Body!.Statements[0]);
        Assert.Same(loop.Condition, graph.Nodes[1].Syntax);
    }

    [Fact]
    public void Build_RechecksTheFirstOperandOfACompoundWhileCondition()
    {
        var method = ReadValidatedMethod("""
            static int CountDown(int value, bool enabled)
            {
                while (value > 0 && enabled) value--;
                return value;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(3, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 4, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_ExitsTheMethodWhenTheWhileBodyReturns()
    {
        var method = ReadValidatedMethod("static int Score(bool active) { while (active) return 1; return 0; }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_ConnectsAnEmptyWhileBodyBackToTheConditionWithoutReturn()
    {
        var method = ReadValidatedMethod("static int Spin() { while (true) { } }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 1, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.False)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_RoutesBreakToTheStatementAfterWhile()
    {
        var method = ReadValidatedMethod("""
            static int Score(bool active, bool stop, int value)
            {
                while (active)
                {
                    if (stop) break;
                    value++;
                }

                return value;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(ControlFlowNodeKind.Break, graph.Nodes[3].Kind);
        Assert.IsType<BreakStatementSyntax>(graph.Nodes[3].Syntax);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.Break),
                new ControlFlowEdge(5, 6, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_RoutesContinueToTheFirstOperandOfTheWhileCondition()
    {
        var method = ReadValidatedMethod("""
            static int CountDown(int value, bool enabled, bool skip)
            {
                while (value > 0 && enabled)
                {
                    value--;
                    if (skip) continue;
                    value -= 2;
                }

                return value;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(ControlFlowNodeKind.Continue, graph.Nodes[5].Kind);
        Assert.IsType<ContinueStatementSyntax>(graph.Nodes[5].Syntax);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.True),
                new ControlFlowEdge(4, 6, ControlFlowEdgeKind.False),
                new ControlFlowEdge(6, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(5, 1, ControlFlowEdgeKind.Continue),
                new ControlFlowEdge(1, 7, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 7, ControlFlowEdgeKind.False),
                new ControlFlowEdge(7, 8, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_RoutesBreakAndContinueWithinTheirOwnWhileLoop()
    {
        var method = ReadValidatedMethod("""
            static int CountDown(int value, bool skip)
            {
                while (value > 0)
                {
                    while (value > 1)
                    {
                        value--;
                        if (skip) continue;
                        break;
                    }

                    value--;
                    if (skip) continue;
                    break;
                }

                return value;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.True),
                new ControlFlowEdge(4, 6, ControlFlowEdgeKind.False),
                new ControlFlowEdge(5, 2, ControlFlowEdgeKind.Continue),
                new ControlFlowEdge(2, 7, ControlFlowEdgeKind.False),
                new ControlFlowEdge(6, 7, ControlFlowEdgeKind.Break),
                new ControlFlowEdge(7, 8, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(8, 9, ControlFlowEdgeKind.True),
                new ControlFlowEdge(8, 10, ControlFlowEdgeKind.False),
                new ControlFlowEdge(9, 1, ControlFlowEdgeKind.Continue),
                new ControlFlowEdge(1, 11, ControlFlowEdgeKind.False),
                new ControlFlowEdge(10, 11, ControlFlowEdgeKind.Break),
                new ControlFlowEdge(11, 12, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_EntersDoWhileBodyBeforeCheckingTheCondition()
    {
        var method = ReadValidatedMethod("""
            public static int CountDigits(int value)
            {
                int digits = 0;
                do
                {
                    value /= 10;
                    digits++;
                }
                while (value != 0);

                return digits;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(4, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.False),
                new ControlFlowEdge(5, 6, ControlFlowEdgeKind.Return)
            },
            graph.Edges);

        var loop = Assert.IsType<DoStatementSyntax>(method.Body!.Statements[1]);
        Assert.Same(loop.Condition, graph.Nodes[4].Syntax);
    }

    [Fact]
    public void Build_RoutesDoWhileContinueToTheConditionAndBreakAfterTheLoop()
    {
        var method = ReadValidatedMethod("""
            static int CountDown(int value, bool active, bool skip)
            {
                do
                {
                    value--;
                    if (skip) continue;
                    break;
                }
                while (value > 0 && active);

                return value;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.False),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.Continue),
                new ControlFlowEdge(5, 6, ControlFlowEdgeKind.True),
                new ControlFlowEdge(6, 1, ControlFlowEdgeKind.True),
                new ControlFlowEdge(5, 7, ControlFlowEdgeKind.False),
                new ControlFlowEdge(6, 7, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 7, ControlFlowEdgeKind.Break),
                new ControlFlowEdge(7, 8, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_RechecksTheDoWhileConditionWhenTheBodyIsEmpty()
    {
        var method = ReadValidatedMethod("static int Score(bool repeat) { do { } while (repeat); return 0; }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 1, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_OmitsTheDoWhileConditionWhenAllPathsBreakOrReturn()
    {
        var method = ReadValidatedMethod("""
            static int Score(bool stop, bool active)
            {
                do
                {
                    if (stop) break;
                    return 1;
                }
                while (active);

                return 0;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.Break),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.Return),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_RoutesForContinueThroughTheIncrementAndBreakAfterTheLoop()
    {
        var method = ReadValidatedMethod("""
            static int Sum(int limit)
            {
                int total = 0;
                for (int i = 0; i < limit; i++)
                {
                    if (i == 1) continue;
                    if (i == 3) break;
                    total += i;
                }

                return total;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.True),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.True),
                new ControlFlowEdge(4, 6, ControlFlowEdgeKind.False),
                new ControlFlowEdge(6, 7, ControlFlowEdgeKind.True),
                new ControlFlowEdge(6, 8, ControlFlowEdgeKind.False),
                new ControlFlowEdge(8, 9, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(5, 9, ControlFlowEdgeKind.Continue),
                new ControlFlowEdge(9, 3, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(3, 10, ControlFlowEdgeKind.False),
                new ControlFlowEdge(7, 10, ControlFlowEdgeKind.Break),
                new ControlFlowEdge(10, 11, ControlFlowEdgeKind.Return)
            },
            graph.Edges);

        var loop = Assert.IsType<ForStatementSyntax>(method.Body!.Statements[1]);
        Assert.Same(loop.Declaration, graph.Nodes[2].Syntax);
        Assert.Same(loop.Condition, graph.Nodes[3].Syntax);
        Assert.Same(loop.Incrementors[0], graph.Nodes[9].Syntax);
    }

    [Fact]
    public void Build_PreservesTheOrderOfForInitializersAndIncrements()
    {
        var method = ReadValidatedMethod("""
            static int Sum(int left, int right, bool enabled)
            {
                for (left = 0, right = 10; left < right && enabled; left++, right--)
                {
                }

                return left + right;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.True),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.True),
                new ControlFlowEdge(5, 6, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(6, 3, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(3, 7, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 7, ControlFlowEdgeKind.False),
                new ControlFlowEdge(7, 8, ControlFlowEdgeKind.Return)
            },
            graph.Edges);

        var loop = Assert.IsType<ForStatementSyntax>(method.Body!.Statements[0]);
        Assert.Same(loop.Initializers[0], graph.Nodes[1].Syntax);
        Assert.Same(loop.Initializers[1], graph.Nodes[2].Syntax);
        Assert.Same(loop.Incrementors[0], graph.Nodes[5].Syntax);
        Assert.Same(loop.Incrementors[1], graph.Nodes[6].Syntax);
    }

    [Fact]
    public void Build_RoutesForContinueToTheConditionWhenThereIsNoIncrement()
    {
        var method = ReadValidatedMethod("static int Count(int n) { for (; n > 0;) { n--; continue; } return n; }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(3, 1, ControlFlowEdgeKind.Continue),
                new ControlFlowEdge(1, 4, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 5, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_ExitsAForLoopWithoutAConditionThroughBreak()
    {
        var method = ReadValidatedMethod("static int Score(bool stop) { for (;;) { if (stop) break; continue; } return 0; }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(ControlFlowNodeKind.LoopHeader, graph.Nodes[1].Kind);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(2, 3, ControlFlowEdgeKind.True),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.False),
                new ControlFlowEdge(4, 1, ControlFlowEdgeKind.Continue),
                new ControlFlowEdge(3, 5, ControlFlowEdgeKind.Break),
                new ControlFlowEdge(5, 6, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_PreservesAnEmptyForLoopWithoutACondition()
    {
        var method = ReadValidatedMethod("static int Spin() { for (;;) { } }");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 1, ControlFlowEdgeKind.Next)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_RoutesTheThrowAndReturnFromDivideToTheSameExit()
    {
        var method = ReadValidatedMethod("""
            public static int Divide(int dividend, int divisor)
            {
                if (divisor == 0)
                {
                    throw new System.ArgumentException("The divisor must be nonzero.");
                }

                return dividend / divisor;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(ControlFlowNodeKind.Throw, graph.Nodes[2].Kind);
        Assert.Equal(ControlFlowNodeKind.Exit, graph.Nodes[4].Kind);
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.True),
                new ControlFlowEdge(1, 3, ControlFlowEdgeKind.False),
                new ControlFlowEdge(2, 4, ControlFlowEdgeKind.Throw),
                new ControlFlowEdge(3, 4, ControlFlowEdgeKind.Return)
            },
            graph.Edges);

        var guard = Assert.IsType<IfStatementSyntax>(method.Body!.Statements[0]);
        var throwStatement = Assert.Single(Assert.IsType<BlockSyntax>(guard.Statement).Statements);
        Assert.Same(throwStatement, graph.Nodes[2].Syntax);
    }

    [Fact]
    public void Build_SkipsUnreachableStatementsAfterAnUnconditionalThrow()
    {
        var method = ReadValidatedMethod("""
            static int Fail(int value)
            {
                throw new System.InvalidOperationException();
                value++;
            }
            """);

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[] { ControlFlowNodeKind.Entry, ControlFlowNodeKind.Throw, ControlFlowNodeKind.Exit },
            graph.Nodes.Select(node => node.Kind));
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Throw)
            },
            graph.Edges);
    }

    [Fact]
    public void Build_ReturnsTheOriginalExpressionFromAnExpressionBodiedMethod()
    {
        var method = ReadValidatedMethod("static int Increment(int x) => x + 1;");

        var graph = (ControlFlowGraph)ControlFlowGraphBuilder.Build(method);
        Assert.Equal(
            new[] { ControlFlowNodeKind.Entry, ControlFlowNodeKind.Return, ControlFlowNodeKind.Exit },
            graph.Nodes.Select(node => node.Kind));
        Assert.Equal(
            new[]
            {
                new ControlFlowEdge(0, 1, ControlFlowEdgeKind.Next),
                new ControlFlowEdge(1, 2, ControlFlowEdgeKind.Return)
            },
            graph.Edges);
        Assert.Same(method.ExpressionBody!.Expression, graph.Nodes[1].Syntax);
    }

    [Theory]
    [InlineData("static int Compute(bool x, bool y) { if (!((x && y) == x)) return 1; return 0; }")]
    [InlineData("static bool Compute(bool x, bool y) { return x && y; }")]
    [InlineData("static bool Compute(bool x, bool y) { return x || y; }")]
    [InlineData("static bool Compute(bool x, bool y) => x && y;")]
    public void Build_RejectsMethodsOutsideTheCurrentScope(string declaration)
    {
        var method = ReadValidatedMethod(declaration);

        var result = ControlFlowGraphBuilder.Build(method);

        var failure = Assert.IsType<Result<ControlFlowGraph>.Failure>(result);
        Assert.IsType<GraphBuildError>(failure.Error);
    }

    private static MethodDeclarationSyntax ReadValidatedMethod(string declaration)
    {
        var tree = CSharpSyntaxTree.ParseText($"class Sample {{ {declaration} }}", path: "Sample.cs");
        var method = Assert.Single(tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>());
        Assert.IsType<Result.Success>(MethodAnalyzer.Analyze(method));
        return method;
    }
}
