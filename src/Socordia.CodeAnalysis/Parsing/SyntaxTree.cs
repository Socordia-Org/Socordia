using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.Parsing.ParsePoints;
using LiteralNode = Socordia.CodeAnalysis.AST.Literals.LiteralNode;

namespace Socordia.CodeAnalysis.Parsing;

public static class SyntaxTree
{
    public static AstNode Throw(AstNode arg)
    {
        return new ThrowStatement(arg);
    }

    public static AstNode ArrayInstantiation(List<AstNode> elements)
    {
        return new CollectionExpression(elements);
    }

    public static AstNode Spread(AstNode source)
    {
        return new SpreadExpression(source);
    }

    public static AstNode ArrayInstantiation(AstNode arr, List<AstNode> indices)
    {
        return new IndexExpression(arr, indices);
    }

    public static AstNode For(AstNode varExpr, AstNode type, AstNode arr, Block body)
    {
        return new ForStatement(varExpr, type, arr, body);
    }

    public static AstNode If(AstNode cond, Block ifBody, Block elseBody)
    {
        return new IfStatement(cond, ifBody, elseBody);
    }

    public static AstNode Try(Block body, List<CatchStatement> catches, Block? finallly)
    {
        return new TryStatement(body, catches, finallly);
    }

    public static AstNode While(AstNode cond, Block body)
    {
        return new WhileStatement(cond, body);
    }

    public static AstNode Unit(AstNode value, string unit, string? writtenUnit = null)
    {
        return new UnitLiteral(value, unit, writtenUnit);
    }

    public static AstNode DoWhile(Block body, AstNode cond)
    {
        return new DoWhileStatement(body, cond);
    }

    public static AstNode Tuple(List<AstNode> exprs)
    {
        return new TupleLiteral(exprs);
    }

    public static AstNode Id(string name)
    {
        return new Identifier(name);
    }
}