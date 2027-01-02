using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins;
using Socordia.CodeAnalysis.Parsing;
using Xunit;

namespace CompilerCompatibility.Tests;

// `of:`, `$hasMemberOf`, `$typeof` and `at:`: a mixin reads types it is not applied to.
public class MixinTypeReflectionTests
{
    private static List<CompilationUnit> Expand(params string[] sources)
    {
        var units = sources.Select(source => CompilationUnit.FromText("mixins.scs", source)).ToList();
        Assert.All(units, unit => Assert.Empty(unit.Messages));

        var expander = new MixinExpander(units[0].Messages);
        units.ForEach(expander.Collect);
        units.ForEach(unit => expander.Expand(unit));

        return units;
    }

    private static List<string> FieldsOfTarget(IEnumerable<CompilationUnit> units) =>
        units.SelectMany(unit => unit.Declarations.Children.OfType<ClassDeclaration>())
            .Single(type => type.Name == "Target")
            .Children.OfType<VariableStatement>().Select(field => field.Name.ToString()).ToList();

    [Theory]
    [InlineData("$fields(of: Source) { let Copy$field: bool; }")]
    [InlineData("$members(of: Source) { let Copy$name: bool; }")]
    public void Loops_SeeInheritedMembers(string loop)
    {
        var units = Expand($$"""
            class Base { let Id: i32; private let Secret: i32; constructor(Id: i32) { } }
            class Source : Base { let Name: string; }
            mixin Copies for class { {{loop}} }
            class Target includes Copies { }
            """);

        Assert.Empty(units[0].Messages);
        var names = FieldsOfTarget(units);
        Assert.Contains("CopyId", names);
        Assert.Contains("CopyName", names);
        Assert.DoesNotContain("CopySecret", names);
    }

    [Fact]
    public void Of_AndTypeof_TakeATypeArgument()
    {
        var units = Expand("""
            class Source { let Name: string; }
            mixin Copies<TSource> for class
            {
                $fields(of: TSource) { let Copy$field: bool; }
                $if $typeof(TSource.Name) == "string" { let IsString: bool; }
            }
            class Target includes Copies<Source> { }
            """);

        Assert.Empty(units[0].Messages);
        Assert.Equal(["CopyName", "IsString"], FieldsOfTarget(units).Order());
    }

    [Fact]
    public void Parameters_OfAType_ComeFromItsBaseWhenItDeclaresNone()
    {
        var units = Expand("""
            class Base { constructor(Id: i32) { } }
            class Source : Base { }
            mixin Copies for class { $parameters(of: Source) { let Copy$name: bool; } }
            class Target includes Copies { }
            """);

        Assert.Empty(units[0].Messages);
        Assert.Equal(["CopyId"], FieldsOfTarget(units));
    }

    [Theory]
    [InlineData("$fields(of: Person) { let Copy$field: bool; }")]
    [InlineData("$if $hasMemberOf(Person, \"A\") { let Has: bool; }")]
    public void ShortName_InTwoModules_IsAmbiguous(string member)
    {
        var units = Expand(
            "module One; public class Person { let A: i32; }",
            "module Two; public class Person { let A: i32; }",
            $$"""
            mixin Copies for class { {{member}} }
            class Target includes Copies { }
            """);

        var error = Assert.Single(units[0].Messages);
        Assert.Contains("ambiguous between 'One.Person', 'Two.Person'", error.Text);
        Assert.NotNull(error.Range);
    }

    [Fact]
    public void FullName_ResolvesAnAmbiguousType()
    {
        var units = Expand(
            "module One; public class Person { let A: i32; }",
            "module Two; public class Person { let B: i32; }",
            """
            mixin Copies for class
            {
                $fields(of: Two.Person) { let Copy$field: bool; }
                $if $typeof(One.Person.A) == "i32" { let IsInt: bool; }
            }
            class Target includes Copies { }
            """);

        Assert.Empty(units[0].Messages);
        Assert.Equal(["CopyB", "IsInt"], FieldsOfTarget(units).Order());
    }

    [Fact]
    public void CompilationType_WinsOverReferencedType()
    {
        var units = Expand("""
            class StringBuilder { let Own: i32; }
            mixin Copies for class { $fields(of: StringBuilder) { let Copy$field: bool; } }
            class Target includes Copies { }
            """);

        Assert.Equal(["CopyOwn"], FieldsOfTarget(units));
    }

    // The type that is read stands later in the compilation, and its members come from its own mixins.
    [Theory]
    [InlineData("class Source includes Adds { }")]
    [InlineData("class Source { } implement Source includes Adds;")]
    public void Of_SeesMembersThatMixinsAdd(string source)
    {
        var units = Expand(
            """
            mixin Adds for class { implement SELF { prop Added: i32 { get; set; } } }
            mixin Copies for class { $properties(of: Source) { let Copy$property: bool; } }
            class Target includes Copies { }
            """,
            source);

        Assert.Empty(units[0].Messages);
        Assert.Equal(["CopyAdded"], FieldsOfTarget(units));
    }

    [Theory]
    [InlineData("$attributes(where: $name == \"Map\") { $if !$hasMemberOf(Source, $arg0) { $error(\"no \" + $arg0, at: $attribute) } }", 2)]
    [InlineData("$attributes { $if !$hasMemberOf(Source, $arg0) { $error(\"no \" + $arg0) } }", 1)]
    public void Error_StandsAtTheAttributeOnlyWithAt(string member, int positions)
    {
        var units = Expand($$"""
            class Source { let Id: i32; }
            mixin Maps for class { {{member}} }
            @Map("Nme")
            @Map("Cty")
            class Target includes Maps { }
            """);

        Assert.Equal(["no Nme", "no Cty"], units[0].Messages.Select(message => message.Text));
        Assert.Equal(positions, units[0].Messages.Select(message => message.Range!.ToString()).Distinct().Count());
    }

    [Fact]
    public void Warning_WithAt_NamesTheAttribute()
    {
        var units = Expand("""
            mixin Old for class { $if true { $warning("old", at: Obsolete) } }
            @Obsolete
            class Target
                includes Old { }
            """);

        var warning = Assert.Single(units[0].Messages);
        Assert.Equal(MessageSeverity.Warning, warning.Severity);
        Assert.NotNull(warning.Range);
    }

    [Fact]
    public void Typeof_StandsInAMemberBody()
    {
        var units = Expand("""
            class Source { let Name: string; }
            mixin Kinds for class
            {
                implement SELF
                {
                    func Make() -> none { let value: $typeof(Source.Name) = ""; }
                }
            }
            class Target includes Kinds { }
            """);

        Assert.Empty(units[0].Messages);
        var generated = units[0].Declarations.Children.OfType<ImplementationDeclaration>().Single();
        Assert.DoesNotContain("typeof", string.Join(",", generated.Members
            .OfType<FunctionDefinition>().Select(function => function.Body!.ToString())));
    }

    private static CompilationUnit ExpandWithReferences(string source, params Type[] references)
    {
        var unit = CompilationUnit.FromText("mixins.scs", source);
        var expander = new MixinExpander(unit.Messages)
        {
            ReferenceAssemblies = references.Select(type => type.Assembly.Location).ToList()
        };
        expander.Collect(unit);
        expander.Expand(unit);
        return unit;
    }

    [Fact]
    public void ScriptReflectionFunctionsInspectTypesAndMembers()
    {
        var units = Expand("""
            class Source : Base { public static let Count: i32; private let Hidden: i32; func Reset() -> none { } }
            class Base { func Inherited() -> none { } }
            enum Choice { A, B }
            mixin Inspect for class
            {
                $if isKind(Source, "class") { let Kind: bool; }
                $if isKind(Choice, "enum") { let EnumKind: bool; }
                $if namespaceOf(Source) == "" { let Namespace: bool; }
                $if fullNameOf(Source) == "Source" { let FullName: bool; }
                $if hasMember(Source, "Count", "field", "public", true) { let StaticField: bool; }
                $if hasMember(Source, "Hidden", "field", "private") { let PrivateField: bool; }
                $if hasMethod(Source, "Inherited") { let Inherited: bool; }
                $if hasModifier(Source, "Count", "static") { let Modifier: bool; }
                $if memberAccess(Source, "Hidden") == "private" { let Access: bool; }
            }
            class Target includes Inspect { }
            """);

        Assert.Empty(units[0].Messages);
        var names = FieldsOfTarget(units);
        Assert.Contains("Kind", names);
        Assert.Contains("EnumKind", names);
        Assert.Contains("Namespace", names);
        Assert.Contains("FullName", names);
        Assert.Contains("StaticField", names);
        Assert.Contains("PrivateField", names);
        Assert.Contains("Inherited", names);
        Assert.Contains("Modifier", names);
        Assert.Contains("Access", names);
    }

    [Fact]
    public void Of_ReadsAReferencedType()
    {
        var unit = ExpandWithReferences("""
            mixin Copies for class
            {
                $properties(of: System.Version) { let Copy$property: bool; }
                $if $typeof(System.Version.Major) == "i32" { let IsInt: bool; }
                $parameters(of: System.Version) { let From$name: bool; }
            }
            class Target includes Copies { }
            """, typeof(Version));

        Assert.Empty(unit.Messages);
        var names = FieldsOfTarget([unit]);
        Assert.Contains("CopyMajor", names);
        Assert.Contains("IsInt", names);
        Assert.Contains("Fromrevision", names);
    }

    [Fact]
    public void ShortName_OfTwoReferencedTypes_IsAmbiguous()
    {
        var unit = ExpandWithReferences("""
            mixin Copies for class { $fields(of: Timer) { let Copy$field: bool; } }
            class Target includes Copies { }
            """, typeof(System.Threading.Timer), typeof(System.Timers.Timer));

        Assert.Contains("ambiguous between 'System.Threading.Timer', 'System.Timers.Timer'",
            Assert.Single(unit.Messages).Text);
    }

    [Fact]
    public void Of_KeepsTheSeparator()
    {
        var units = Expand("""
            class Source { let A: i32; let B: i32; }
            mixin Sums for class
            {
                implement SELF
                {
                    func Names() -> string { return $fields(of: Source, separator: " + ") { "$field" }; }
                }
            }
            class Target includes Sums { }
            """);

        Assert.Empty(units[0].Messages);
        var function = units[0].Declarations.Children.OfType<ImplementationDeclaration>().Single()
            .Members.OfType<FunctionDefinition>().Single();
        var returned = function.Body!.Children.OfType<ReturnStatement>().Single().Children.First();
        Assert.IsType<BinaryOperatorExpression>(returned);
    }
}
