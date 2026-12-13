using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Xunit;

namespace CompilerCompatibility.Tests;

// Mixins are read by the parser but not expanded yet (docs/ROADMAP.md, phase 13). These tests cover the syntax:
// the `includes` clause, its arguments and the `mixin` declaration.
public class MixinParsingTests
{
    private static T Parse<T>(string source) where T : Declaration
    {
        var unit = CompilationUnit.FromText("mixins.scs", source);

        Assert.Empty(unit.Messages);
        return Assert.IsType<T>(unit.Declarations.Children.OfType<T>().Single());
    }

    [Fact]
    public void Type_KeepsIncludedMixinsInOrder()
    {
        var type = Parse<ClassDeclaration>("""
            class Point includes Equality, Hashing
            {
                let X: i32;
            }
            """);

        Assert.Equal(["Equality", "Hashing"], type.Includes.Select(mixin => mixin.Name));
    }

    [Fact]
    public void Include_KeepsNamedArgument()
    {
        var type = Parse<StructDeclaration>("""
            struct Point includes Serialize(ignore_fields: true)
            {
                let X: i32;
            }
            """);

        var argument = Assert.Single(type.Includes.Single().Arguments);
        Assert.Equal("ignore_fields", argument.Name);
        Assert.Equal(true, Assert.IsType<LiteralNode>(argument.Value).Value);
    }

    [Fact]
    public void Includes_MayFollowImplements()
    {
        var type = Parse<ClassDeclaration>("""
            class Point implements IComparable includes Equality
            {
                let X: i32;
            }
            """);

        Assert.Equal(["IComparable"], type.Implementations.Select(name => name.ToString()));
        Assert.Equal(["Equality"], type.Includes.Select(mixin => mixin.Name));
    }

    [Fact]
    public void Mixin_KeepsParametersTargetsAndRequirements()
    {
        var mixin = Parse<MixinDeclaration>("""
            mixin Serialize(ignore_fields: bool = false) for class, struct requires IComparable;
            {
                let Field: i32;
            }
            """);

        Assert.Equal("Serialize", mixin.Name);
        Assert.Equal(["class", "struct"], mixin.TargetKinds);
        Assert.Equal(["IComparable"], mixin.Requirements.Select(name => name.ToString()));
        Assert.Equal("ignore_fields", Assert.Single(mixin.Parameters).Name);
        Assert.Single(mixin.Members);
    }

    // The body names the interfaces the target gains and holds the members in an `implement SELF` block.
    [Fact]
    public void Mixin_KeepsInterfacesAndImplementationMembers()
    {
        var mixin = Parse<MixinDeclaration>("""
            mixin Equality for class, struct
            {
                implements IEquatable;

                implement SELF
                {
                    func Equals(other: SELF) -> bool
                    {
                        return true;
                    }
                }
            }
            """);

        Assert.Equal(["IEquatable"], mixin.Implementations.Select(name => name.ToString()));

        var implementation = Assert.IsType<ImplementationDeclaration>(Assert.Single(mixin.Members));
        Assert.Equal("SELF", implementation.Target.ToString());
    }

    // An annotation that starts the body belongs to the type that includes the mixin, not to a member.
    [Fact]
    public void Mixin_KeepsAnnotationForTheTarget()
    {
        var mixin = Parse<MixinDeclaration>("""
            mixin Serializable
            {
                @Serializable

                implement SELF
                {
                    func Serialize() -> string
                    {
                        return "";
                    }
                }
            }
            """);

        Assert.Equal("Serializable", Assert.Single(mixin.Annotations).Name.ToString());
    }

    [Fact]
    public void Mixin_WithoutTargetKinds_FitsEveryType()
    {
        var mixin = Parse<MixinDeclaration>("""
            mixin Marker
            {
                let Field: i32;
            }
            """);

        Assert.Empty(mixin.TargetKinds);
        Assert.Empty(mixin.Requirements);
        Assert.Empty(mixin.Implementations);
    }
}