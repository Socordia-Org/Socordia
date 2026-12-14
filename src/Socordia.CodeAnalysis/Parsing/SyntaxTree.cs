using Loyc.Syntax;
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
    public static LNodeFactory Factory = new(EmptySourceFile.Unknown);

    public static LNode Annotation(LNode call)
    {
        return Factory.Call(Symbols.Annotation).PlusAttr(call);
    }

    public static LNode Constructor(LNodeList parameters, LNode code)
    {
        return Factory.Call(Symbols.Constructor, LNode.List(Factory.AltList(parameters), code));
    }


    public static LNode Property(LNode type, LNode name, LNode getter, LNode setter, LNode value)
    {
        if (value != null)
        {
            return LNode.Call(CodeSymbols.Property,
                LNode.List(type, getter, setter, LNode.Call(CodeSymbols.Assign, LNode.List(name, value))));
        }

        return LNode.Call(CodeSymbols.Property, LNode.List(type, getter, setter, name));
    }

    public static LNode Destructor(LNodeList parameters, LNode code)
    {
        return Factory.Call(Symbols.Destructor, LNode.List(Factory.AltList(parameters), code));
    }

    public static LNode Array(LNode typeNode, int dimensions)
    {
        return Factory.Call(CodeSymbols.Array, LNode.List(typeNode, LNode.Literal(dimensions)));
    }

    public static AstNode Throw(AstNode arg)
    {
        return new ThrowStatement(arg);
    }

    public static AstNode ArrayInstantiation(List<AstNode> elements)
    {
        return new CollectionExpression(elements);
    }

    public static AstNode ArrayInstantiation(AstNode arr, List<AstNode> indices)
    {
        return new IndexExpression(arr, indices);
    }

    public static LNode Bitfield(Token nameToken, LNodeList members)
    {
        return Factory.Call(Symbols.Bitfield, LNode.List(Factory.FromToken(nameToken), Factory.AltList(members)));
    }

    public static LNode Case(LNode condition, LNode body)
    {
        return Factory.Call(CodeSymbols.Case, LNode.List(condition, body));
    }

    public static AstNode For(AstNode varExpr, AstNode type, AstNode arr, Block body)
    {
        return new ForStatement(varExpr, type, arr, body);
    }

    public static AstNode If(AstNode cond, Block ifBody, Block elseBody)
    {
        return new IfStatement(cond, ifBody, elseBody);
    }

    public static LNode ImplDecl(LNode target, LNodeList body)
    {
        var attributes = new LNodeList();

        return Factory.Call(Symbols.Implementation,
            Factory.AltList(target, LNode.Call(CodeSymbols.Braces,
                body).SetStyle(NodeStyle.StatementBlock))).WithAttrs(attributes);
    }

    public static LNode Interface(Token nameToken, LNodeList inheritances, LNodeList members)
    {
        return Factory.Call(CodeSymbols.Interface,
            LNode.List(
                Factory.FromToken(nameToken),
                LNode.Call(Symbols.Inheritance, inheritances),
                LNode.Call(CodeSymbols.Braces, members).SetStyle(NodeStyle.StatementBlock)));
    }

    public static AstNode None()
    {
        return new LiteralNode(null);
    }

    public static LNode Pointer(LNode type)
    {
        return Factory.Call(Symbols.PointerType, LNode.List(type));
    }

    public static LNode RefType(LNode type)
    {
        return Factory.Call(Symbols.RefType, LNode.List(type));
    }

    public static LNode NullableType(LNode type)
    {
        return Factory.Call(Symbols.NullableType, LNode.List(type));
    }

    public static LNode Struct(Token nameToken, LNodeList inheritances, LNodeList members)
    {
        return Factory.Call(CodeSymbols.Struct,
            LNode.List(
                Factory.FromToken(nameToken),
                Factory.Call(Symbols.Inheritance, inheritances),
                Factory.Call(CodeSymbols.Braces, members).SetStyle(NodeStyle.StatementBlock)));
    }

    public static LNode Switch(LNode element, LNodeList cases)
    {
        return Factory.Call(CodeSymbols.SwitchStmt,
            LNode.List(element, LNode.Call(CodeSymbols.Braces, cases).SetStyle(NodeStyle.StatementBlock)));
    }

    public static AstNode Try(Block body, List<CatchStatement> catches, Block? finallly)
    {
        return new TryStatement(body, catches, finallly);
    }

    public static LNode Using(LNode expr)
    {
        if (!expr.Calls(CodeSymbols.As)) // TODO: throw error in intermediate stage when has only one arg
        {
            return Factory.Call(CodeSymbols.UsingStmt, LNode.Missing);
        }

        return Factory.Call(CodeSymbols.UsingStmt, LNode.List(expr[0], expr[1]));
    }

    public static LNode When(LNode binOp, LNode rightHand, LNode body)
    {
        return Factory.Call(CodeSymbols.When, LNode.List(binOp, rightHand, body));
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