using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace TestProject1.AST.Expressions;

// Type-name literals. Array types (int32[]) are not in the current grammar, so they are not tested.
[TestClass]
public class LiteralTests : ParserTestBase
{
    [TestMethod]
    public void TypeLiteral_Pointer_Should_Pass()
    {
        var (node, _) = ParseTypeLiteral("int32*");

        var pointer = node as PointerTypeName;
        Assert.IsNotNull(pointer);
        Assert.AreEqual(PointerKind.Transient, pointer.Kind);
        Assert.AreEqual("int32", ((SimpleTypeName)pointer.Type).Name);
    }

    [TestMethod]
    public void TypeLiteral_Reference_Should_Pass()
    {
        var (node, _) = ParseTypeLiteral("int32&");

        var reference = node as PointerTypeName;
        Assert.IsNotNull(reference);
        Assert.AreEqual(PointerKind.Reference, reference.Kind);
    }

    [TestMethod]
    public void TypeLiteral_Should_Pass()
    {
        var (node, _) = ParseTypeLiteral("int32");

        Assert.AreEqual("int32", ((SimpleTypeName)node).Name);
    }

    [TestMethod]
    public void TypeLiteral_With_Type_Argument_Should_Pass()
    {
        var (node, _) = ParseTypeLiteral("list<i32>");

        Assert.IsInstanceOfType<GenericTypeName>(node);
    }

    [TestMethod]
    public void TypeLiteral_With_Type_Arguments_Should_Pass()
    {
        var (node, _) = ParseTypeLiteral("list<i32, bool>");

        Assert.IsInstanceOfType<GenericTypeName>(node);
    }

    private static (TypeName node, List<Socordia.CodeAnalysis.Parsing.Message> errors) ParseTypeLiteral(string src)
    {
        var unit = Socordia.CodeAnalysis.AST.CompilationUnit.FromText($"let t : {src} = 0;");
        var variable = (Socordia.CodeAnalysis.AST.Statements.VariableStatement)unit.Declarations.Children.First();

        return (variable.Type!, unit.Messages);
    }
}