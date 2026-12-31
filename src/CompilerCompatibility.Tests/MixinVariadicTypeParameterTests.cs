using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Xunit;

namespace CompilerCompatibility.Tests;

// `mixin Visitor<...TNode>` declares one variadic type parameter, which must be the last one and cannot have a default.
public class MixinVariadicTypeParameterTests
{
    private static CompilationUnit Read(string source) => CompilationUnit.FromText("mixins.scs", source);

    [Fact]
    public void VariadicParameter_IsReadAsTheLastTypeParameter()
    {
        var unit = Read("mixin Visitor<...TNode> for interface { }");

        Assert.Empty(unit.Messages);
        var mixin = Assert.IsType<MixinDeclaration>(unit.Declarations.Children.Single());
        Assert.Equal(["TNode"], mixin.TypeParameters);
        Assert.True(mixin.VariadicTypeParameter);
    }

    [Fact]
    public void VariadicParameter_NotLast_IsRejected()
    {
        var unit = Read("mixin Visitor<...TNode, TResult> for interface { }");

        Assert.Contains(unit.Messages, message => message.Text.Contains("last", StringComparison.Ordinal));
    }

    [Fact]
    public void SecondVariadicParameter_IsRejected()
    {
        var unit = Read("mixin Visitor<...TNode, ...TOther> for interface { }");

        Assert.Contains(unit.Messages, message => message.Text.Contains("one variadic", StringComparison.Ordinal));
    }

    [Fact]
    public void VariadicParameter_WithDefault_IsRejected()
    {
        var unit = Read("mixin Visitor<...TNode = string> for interface { }");

        Assert.Contains(unit.Messages, message => message.Text.Contains("default", StringComparison.Ordinal));
    }

    [Fact]
    public void FixedMixin_HasNoVariadicParameter()
    {
        var unit = Read("mixin Holds<T, U = string> for class { }");

        Assert.Empty(unit.Messages);
        var mixin = Assert.IsType<MixinDeclaration>(unit.Declarations.Children.Single());
        Assert.False(mixin.VariadicTypeParameter);
    }
}
