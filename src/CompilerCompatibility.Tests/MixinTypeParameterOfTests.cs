using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins;
using Xunit;

namespace CompilerCompatibility.Tests;

// A type parameter of the mixin in `of:` and `$hasMemberOf` stands for the type argument of the include.
public class MixinTypeParameterOfTests
{
    private static List<string> TargetFields(string source)
    {
        var unit = CompilationUnit.FromText("mixins.scs", source);
        var expander = new MixinExpander(unit.Messages) { ReferenceAssemblies = [typeof(Version).Assembly.Location] };
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Empty(unit.Messages);
        return unit.Declarations.Children.OfType<ClassDeclaration>().Single(type => type.Name == "Target")
            .Children.OfType<VariableStatement>().Select(field => $"{field.Name}:{field.Type}").ToList();
    }

    [Theory]
    [InlineData("Holder<TSource>", "class Holder<TItem> { let Value: TItem; }", "CopyValue:Person")]
    [InlineData("Holder<TSource>", "class Holder<TItem> { let Value: List<TItem>; }", "CopyValue:List<Person>")]
    [InlineData("Holder<TSource>", "class Base<T> { let Value: T; } class Holder<TItem> : Base<TItem> { }",
        "CopyValue:Person")]
    [InlineData("Holder", "class Base<T> { let Value: T; } class Holder : Base<Person> { }", "CopyValue:Person")]
    [InlineData("Holder<TSource>", "class Holder { let Plain: i32; } class Holder<TItem> { let Value: TItem; }",
        "CopyValue:Person")]
    public void DeclaredGenericType_TakesTheArguments(string of, string types, string expected)
    {
        var fields = TargetFields($$"""
            {{types}}
            class Person { }
            mixin Copies<TSource> for class { $fields(of: {{of}}) { let Copy$field: $fieldType; } }
            class Target includes Copies<Person> { }
            """);

        Assert.Equal([expected], fields);
    }

    [Fact]
    public void Typeof_ReadsThroughAGenericMember()
    {
        var fields = TargetFields("""
            class Box<TItem> { let Value: TItem; }
            class Person { let Name: string; }
            class Source { let Boxed: Box<Person>; }
            mixin Checks for class { $if $typeof(Source.Boxed.Value) == "Person" { let IsPerson: bool; } }
            class Target includes Checks { }
            """);

        Assert.Equal(["IsPerson:bool"], fields);
    }

    [Fact]
    public void ReferencedGenericType_TakesTheArguments()
    {
        var fields = TargetFields("""
            mixin Copies<A, B> for class
            {
                $properties(of: System.Collections.Generic.KeyValuePair<A, B>) { let Copy$property: $propertyType; }
            }
            class Target includes Copies<i32, string> { }
            """);

        Assert.Equal(["CopyKey:i32", "CopyValue:string"], fields);
    }

    [Fact]
    public void TwoTypeParameters_AndHasMemberOf_UseTheirOwnArgument()
    {
        var fields = TargetFields("""
            class X { let Id: i32; }
            class Y { let Name: string; }
            mixin Both<A, B> for class
            {
                $fields(of: A) { let First$field: bool; }
                $fields(of: B) { let Second$field: bool; }
                $if $hasMemberOf(A, "Id") { let HasId: bool; }
                $if $hasMemberOf(B, "Id") { let Wrong: bool; }
            }
            class Target includes Both<X, Y> { }
            """);

        Assert.Equal(["FirstId:bool", "HasId:bool", "SecondName:bool"], fields.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void DefaultedTypeParameter_IsBound()
    {
        var fields = TargetFields("""
            class Person { let Id: i32; }
            mixin Copies<TSource = Person> for class { $fields(of: TSource) { let Copy$field: bool; } }
            class Target includes Copies { }
            """);

        Assert.Equal(["CopyId:bool"], fields);
    }
}