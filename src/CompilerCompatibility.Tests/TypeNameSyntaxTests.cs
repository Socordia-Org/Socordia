using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Semantics.Binding;
using Xunit;

namespace CompilerCompatibility.Tests;

public class TypeNameSyntaxTests
{
    [Fact]
    public void Split_ReadsSimpleQualifiedAndGenericNames()
    {
        Assert.Equal((string.Empty, "Box"), TypeNameSyntax.Split(new SimpleTypeName("Box")));

        var qualified = new QualifiedTypeName(
            new BinaryOperatorExpression(".", new Identifier("Lib"), new Identifier("Box")));
        Assert.Equal(("Lib", "Box"), TypeNameSyntax.Split(qualified));

        var generic = new GenericTypeName("Lib", "Box", [new SimpleTypeName("i32")]);
        Assert.Equal(("Lib", "Box"), TypeNameSyntax.Split(generic));
    }

    [Fact]
    public void NormalizeName_MatchesTheCanonicalTypeName()
    {
        Assert.Equal("Box", TypeNameSyntax.NormalizeName("box"));
        Assert.Equal("M2", TypeNameSyntax.NormalizeName("m\u00B2"));
    }

    [Fact]
    public void MatchesDefinition_IgnoresArityAndMissingNamespaceButChecksWrittenNamespace()
    {
        Assert.True(TypeNameSyntax.MatchesDefinition(new SimpleTypeName("m\u00B2"), string.Empty, "M2"));
        Assert.True(TypeNameSyntax.MatchesDefinition(new SimpleTypeName("box"), "Lib", "Box`1"));
        Assert.True(TypeNameSyntax.MatchesDefinition(
            new GenericTypeName("Lib", "box", [new SimpleTypeName("i32")]), "Lib", "Box`1"));

        Assert.False(TypeNameSyntax.MatchesDefinition(
            new GenericTypeName("Other", "box", [new SimpleTypeName("i32")]), "Lib", "Box`1"));
        Assert.False(TypeNameSyntax.MatchesDefinition(new SimpleTypeName("other"), "Lib", "Box"));
    }

    [Fact]
    public void DefinitionName_AddsArityOnlyForGenericDefinitions()
    {
        Assert.Equal("Box", TypeNameSyntax.DefinitionName("Box", 0));
        Assert.Equal("Box`2", TypeNameSyntax.DefinitionName("Box", 2));
        Assert.Equal("Box", TypeNameSyntax.StripArity("Box`2"));
        Assert.Equal("Box", TypeNameSyntax.StripArity("Box"));
    }

    [Fact]
    public void LastSegment_ReadsTheNameWithoutItsQualifiers()
    {
        Assert.Equal("Box", TypeNameSyntax.LastSegment("Box"));
        Assert.Equal("Box", TypeNameSyntax.LastSegment("Lib.Box"));
        Assert.Equal("Box", TypeNameSyntax.LastSegment("A.B.Box"));
    }

    [Fact]
    public void SplitQualifiedName_ReadsTheNameAndNamespace()
    {
        Assert.Equal(("Box", null), TypeNameSyntax.SplitQualifiedName("Box"));
        Assert.Equal(("Box", "Lib"), TypeNameSyntax.SplitQualifiedName("Lib.Box"));
        Assert.Equal(("Box", "A.B"), TypeNameSyntax.SplitQualifiedName("A.B.Box"));
    }
}
