using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins;
using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.Parsing;
using Xunit;

namespace CompilerCompatibility.Tests;

// Expanding an `includes` clause: the members of the mixin become members of the type, with `SELF` replaced.
public class MixinTests
{
    private static CompilationUnit Expand(string source)
    {
        var unit = CompilationUnit.FromText("mixins.scs", source);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        return unit;
    }

    [Fact]
    public void Hygiene_RenamesLocalAndRewritesReferencesWithoutRenamingParameter()
    {
        var unit = Expand("""
            mixin Hyg for class
            {
                implement SELF
                {
                    func Run(value: i32) -> i32
                    {
                        let value: i32 = value + 1;
                        return value;
                    }
                }
            }
            class Target includes Hyg { }
            """);

        var function = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>())
            .Members.OfType<FunctionDefinition>().Single();
        Assert.Equal("value", function.Signature.Parameters.Single().Name);
        var local = Assert.Single(function.Body!.Children.OfType<VariableStatement>());
        Assert.EndsWith("$1", local.Name, StringComparison.Ordinal);
        Assert.Equal(local.Name, function.Body.Children.OfType<ReturnStatement>().Single().Children.Single().ToString());
    }

    [Fact]
    public void Hygiene_RenamesLoopAndLambdaBindersInInitializerScopes()
    {
        var unit = Expand("""
            mixin Hyg for class
            {
                implement SELF
                {
                    func Run(value: i32) -> i32
                    {
                        let make = (value: i32) => { for value in 1..2 { return value; } return value; };
                        return value;
                    }
                }
            }
            class Target includes Hyg { }
            """);

        var function = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>())
            .Members.OfType<FunctionDefinition>().Single();
        var lambda = AstTraversal.Descendants(function).OfType<LambdaExpression>().Single();
        Assert.Contains("$", lambda.Parameters.Single().Name, StringComparison.Ordinal);
        var loop = AstTraversal.Descendants(lambda).OfType<Socordia.CodeAnalysis.AST.Statements.Loops.ForStatement>().Single();
        Assert.IsType<Identifier>(loop.VarExpr);
        Assert.Contains("$", ((Identifier)loop.VarExpr).Name, StringComparison.Ordinal);
        Assert.DoesNotContain(unit.Messages, message => message.Severity == MessageSeverity.Error);
    }

    [Fact]
    public void GeneratedNodeSources_CaptureRetainedMembersAttributesAndDescendants()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            @Category("outer")
            mixin Sample for class
            {
                let Value: i32;
                implement SELF
                {
                    @Category("inner")
                    func Read() -> i32 { return 42; }
                    func Existing() -> i32 { return 1; }
                }
            }
            class Point includes Sample { }
            implement Point { func Existing() -> i32 { return 2; } }
            """);
        Assert.Empty(unit.Messages);
        var expander = new MixinExpander(unit.Messages) { CaptureGeneratedNodeSources = true };
        expander.Collect(unit);
        expander.Expand(unit);
        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var field = Assert.Single(point.Children.OfType<VariableStatement>());
        Assert.Equal("let Value: i32;", expander.GeneratedNodeSources[field]);
        Assert.Equal("@Category(\"outer\")", expander.GeneratedNodeSources[Assert.Single(point.Attributes)]);

        var function = unit.Declarations.Children.OfType<ImplementationDeclaration>()
            .SelectMany(block => block.Members).OfType<FunctionDefinition>()
            .Single(member => member.Signature.Name.Name == "Read");
        var functionSource = expander.GeneratedNodeSources[function];
        Assert.StartsWith("@Category(\"inner\")", functionSource);
        Assert.EndsWith("func Read() -> i32 { return 42; }", functionSource);
        Assert.Contains(functionSource, Assert.Single(expander.GeneratedSources).Source);
        Assert.Equal("@Category(\"inner\")", expander.GeneratedNodeSources[Assert.Single(function.Attributes)]);
        var statement = Assert.Single(function.Body!.Children.OfType<ReturnStatement>());
        Assert.Equal("return 42;", expander.GeneratedNodeSources[statement]);
        Assert.Null(function.Span);
        var existing = unit.Declarations.Children.OfType<ImplementationDeclaration>()
            .SelectMany(block => block.Members).OfType<FunctionDefinition>()
            .Single(member => member.Signature.Name.Name == "Existing");
        Assert.False(expander.GeneratedNodeSources.ContainsKey(existing));
    }

    [Fact]
    public void GeneratedNodeSources_IncludeRepeatedMembersInIncludedImplementation()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin Sample for class
            {
                implement SELF
                {
                    $fields { func Get$field() -> i32 { return 1; } }
                }
            }
            class Point { let X: i32; let Y: i32; }
            implement Point includes Sample;
            """);
        Assert.Empty(unit.Messages);
        var expander = new MixinExpander(unit.Messages) { CaptureGeneratedNodeSources = true };
        expander.Collect(unit);
        expander.Expand(unit);
        Assert.Empty(unit.Messages);
        var functions = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>())
            .Members.OfType<FunctionDefinition>().ToList();
        Assert.Equal(2, functions.Count);
        foreach (var function in functions)
        {
            var text = expander.GeneratedNodeSources[function];
            Assert.Contains($"func {function.Signature.Name.Name}() -> i32", text);
            Assert.Contains(text, Assert.Single(expander.GeneratedSources).Source);
        }
    }

    [Fact]
    public void GeneratedNodeSources_PersistAcrossExpandedUnits()
    {
        var first = CompilationUnit.FromText("first.scs", """
            mixin Sample for class { let Value: i32; }
            class First includes Sample { }
            """);
        var second = CompilationUnit.FromText("second.scs", "class Second includes Sample { }");
        var expander = new MixinExpander(first.Messages) { CaptureGeneratedNodeSources = true };
        expander.Collect(first);
        expander.Collect(second);
        expander.Expand(first);
        var field = Assert.Single(Assert.Single(first.Declarations.Children.OfType<ClassDeclaration>())
            .Children.OfType<VariableStatement>());
        var sources = expander.GeneratedNodeSources;
        Assert.Equal("let Value: i32;", sources[field]);
        expander.Expand(second);
        Assert.Equal("let Value: i32;", sources[field]);
        var secondField = Assert.Single(Assert.Single(second.Declarations.Children.OfType<ClassDeclaration>())
            .Children.OfType<VariableStatement>());
        Assert.Equal("let Value: i32;", sources[secondField]);
        Assert.NotSame(field, secondField);
    }

    [Fact]
    public void Members_AreAddedToTheType()
    {
        var unit = Expand("""
            mixin Equality for class, struct
            {
                implement SELF
                {
                    func Equals(other: SELF) -> bool
                    {
                        return true;
                    }
                }
            }

            class Point includes Equality
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        Assert.Equal("Point", implementation.Target.ToString());

        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));
        Assert.Equal("Equals", function.Signature.Name.Name);

        // SELF stands for the type the mixin is applied to.
        Assert.Equal("Point", function.Signature.Parameters.Single().Type.ToString());
    }

    [Fact]
    public void InterfacesAndAttributes_AreAddedToTheType()
    {
        var unit = Expand("""
            mixin Equality for class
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

            class Point includes Equality
            {
                let X: i32;
            }
            """);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Equal(["IEquatable"], point.Implementations.Select(name => name.ToString()));
    }

    [Fact]
    public void AttributeOfTheMixin_IsAddedToTheType()
    {
        var unit = Expand("""
            @Serializable
            mixin Marked
            {
                let Field: i32;
            }

            class Point includes Marked
            {
                let X: i32;
            }
            """);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Equal("Serializable", Assert.Single(point.Attributes).Name.ToString());
    }

    [Fact]
    public void AttributeArguments_PlaceholdersAreRendered()
    {
        var unit = Expand("""
            @Category($label, 3)
            mixin Marked(label: expr)
            {
                implement SELF
                {
                    func Tag() -> i32
                    {
                        return 0;
                    }
                }
            }

            class Point includes Marked("core")
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var attribute = Assert.Single(point.Attributes);
        Assert.Equal("Category", attribute.Name.ToString());
        Assert.Equal(2, attribute.Children.Count);
        Assert.Equal("core", Assert.IsType<LiteralNode>(attribute.Children[0]).Value);
        Assert.Equal(3, Assert.IsType<LiteralNode>(attribute.Children[1]).Value);
    }

    [Fact]
    public void AttributesWithArguments_AppearOnceWithTheirArguments()
    {
        var unit = Expand("""
            @Leading("lead")
            mixin Marked(label: expr)
            {
                @Body($label, true)

                implement SELF
                {
                    func Tag() -> i32
                    {
                        return 0;
                    }
                }
            }

            class Point includes Marked("body")
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Equal(["Body", "Leading"], point.Attributes.Select(attribute => attribute.Name.ToString()));

        var leading = Assert.Single(point.Attributes, attribute => attribute.Name.ToString() == "Leading");
        Assert.Equal("lead", Assert.IsType<LiteralNode>(Assert.Single(leading.Children)).Value);

        var body = Assert.Single(point.Attributes, attribute => attribute.Name.ToString() == "Body");
        Assert.Equal("body", Assert.IsType<LiteralNode>(body.Children[0]).Value);
        Assert.Equal(true, Assert.IsType<LiteralNode>(body.Children[1]).Value);
    }

    [Fact]
    public void Logic_Attributes_ExposeArgumentsAndSupportMatching()
    {
        var unit = Expand("""
            mixin Rules for class
            {
                $if $hasAttribute(Category, "core", 3) { let HasCategory: bool; }
                $if $hasAttribute(Category, "core", 4) { let WrongCategory: bool; }
                $attributes(where: $arguments == "core,3") { let Iterated$index: bool; }
                $attributes(where: $attributeText.Contains("core")) { let ContainsText$index: bool; }
            }

            @Category("core", 3)
            class Point includes Rules
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = point.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("HasCategory", names);
        Assert.DoesNotContain("WrongCategory", names);
        Assert.Contains("Iterated0", names);
        Assert.Contains("ContainsText0", names);
    }

    // A value with a comma stays one argument: `$arg0` and `$arg1` are the two values, and `$argCount` their number.
    [Fact]
    public void Logic_Attributes_ReadEachArgumentOnItsOwn()
    {
        var unit = Expand("""
            mixin Reads for class
            {
                $attributes(where: $argCount == "2") { let Two$index: bool; }
                $attributes(where: $arg0 == "Address, City") { let Split$index: bool; }
                $attributes(where: $arg1 == "City") { let Second$index: bool; }
            }

            @Map("Address, City", "City")
            class Point includes Reads
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = point.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("Two0", names);
        Assert.Contains("Split0", names);
        Assert.Contains("Second0", names);
    }

    // Each `@Map` of a class is read on its own: the arguments of one attribute do not leak into the next.
    [Fact]
    public void Logic_Attributes_ReadEachOfSeveralMapAttributesOnItsOwn()
    {
        var unit = Expand("""
            mixin Maps for class
            {
                $attributes(where: $attributeText.Contains("Map")) { let Source$index: string = $arg0|quote; }
                $attributes(where: $attributeText.Contains("Map")) { let Target$index: string = $arg1|quote; }
            }

            @Map("Address.City", "City")
            @Map("Name", "FullName")
            class Person includes Maps
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var person = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var members = person.Children.OfType<VariableStatement>().ToDictionary(member => member.Name);

        Assert.Equal("Address.City", Assert.IsType<LiteralNode>(members["Source0"].Initializer).Value);
        Assert.Equal("City", Assert.IsType<LiteralNode>(members["Target0"].Initializer).Value);
        Assert.Equal("Name", Assert.IsType<LiteralNode>(members["Source1"].Initializer).Value);
        Assert.Equal("FullName", Assert.IsType<LiteralNode>(members["Target1"].Initializer).Value);
    }

    // `$attributeCount` counts the mappings whose target is the given name, so a field without one counts 0.
    [Fact]
    public void Logic_AttributeCount_CountsMappingsOfTheTargetName()
    {
        var unit = Expand("""
            mixin Counts for class
            {
                $fields
                {
                    $if $attributeCount($name) == 1 { let Mapped$name: i32; }
                }
            }

            @Map("Name", "FullName")
            class Person includes Counts
            {
                let FullName: string;
                let Age: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var person = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = person.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("MappedFullName", names);
        Assert.DoesNotContain("MappedAge", names);
    }

    // `$attributeCountByHead(Attribute, head)` counts the attributes of that name whose first argument starts with `head`,
    // so a nested source field counts its mappings and a flat one with none counts 0.
    [Fact]
    public void Logic_AttributeCountByHead_CountsAttributesByTheirFirstArgumentHead()
    {
        var unit = Expand("""
            mixin Counts for class
            {
                $fields
                {
                    $if $attributeCountByHead(Map, $name) == 2 { let Pair$name: i32; }
                }
            }

            @Map("Address.City", "City")
            @Map("Address.Street", "Street")
            @Map("Name", "FullName")
            class PersonDto includes Counts
            {
                let Address: string;
                let Name: string;
            }
            """);

        Assert.Empty(unit.Messages);

        var dto = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = dto.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("PairAddress", names);
        Assert.DoesNotContain("PairName", names);
    }

    // `$head` and `$tail` split a dotted path at its first dot. `distinct:` repeats the body once per group, in order of
    // first appearance, so two paths under one head give one group.
    [Fact]
    public void Logic_Distinct_RepeatsOncePerHeadInOrder()
    {
        var unit = Expand("""
            mixin Groups for class
            {
                $attributes(distinct: $head($arg0)) { let Group$group: i32; }
            }

            @Map("Address.City", "City")
            @Map("Name", "FullName")
            @Map("Address.Street", "Street")
            class Person includes Groups
            {
                let FullName: string;
                let City: string;
                let Street: string;
            }
            """);

        Assert.Empty(unit.Messages);

        var person = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = person.Children.OfType<VariableStatement>().Select(member => member.Name).Where(name => name.StartsWith("Group", StringComparison.Ordinal)).ToList();

        Assert.Equal(["GroupAddress", "GroupName"], names);
    }

    // `$head` and `$tail` split a path at its first dot. A path without a dot has an empty tail.
    [Fact]
    public void Logic_HeadAndTail_SplitAtTheFirstDot()
    {
        var unit = Expand("""
            mixin Paths for class
            {
                $attributes
                {
                    $if $head($arg0) == "Address" { let Under$arg1: i32; }
                    $if $tail($arg0) == "" { let Bare$arg1: i32; }
                }
            }

            @Map("Address.City.Zip", "Zip")
            @Map("Name", "FullName")
            class Person includes Paths
            {
                let Zip: i32;
                let FullName: string;
            }
            """);

        Assert.Empty(unit.Messages);

        var person = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = person.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("UnderZip", names);
        Assert.Contains("BareFullName", names);
        Assert.DoesNotContain("BareZip", names);
        Assert.DoesNotContain("UnderFullName", names);
    }

    // A mixin that requires an attribute class applies only to a type that carries one of that class.
    [Fact]
    public void Requires_AttributeClass_IsCheckedOnTheType()
    {
        var unit = Expand("""
            mixin Mapped for class requires MapAttribute;
            {
                implement SELF
                {
                    func Mapped() -> bool { return true; }
                }
            }

            @Map("Name", "FullName")
            class Carried includes Mapped
            {
                let FullName: string;
            }

            class Bare includes Mapped
            {
                let FullName: string;
            }
            """);

        Assert.Single(unit.Messages, message => message.Text.Contains("requires 'MapAttribute'", StringComparison.Ordinal)
            && message.Text.Contains("'Bare' does not carry", StringComparison.Ordinal));
        Assert.DoesNotContain(unit.Messages, message => message.Text.Contains("'Carried'", StringComparison.Ordinal));
    }

    // `$outer` outside a field or property loop names no member, so it is an error at the mixin.
    [Fact]
    public void Logic_Outer_OutsideAFieldLoop_IsAnError()
    {
        var unit = Expand("""
            mixin Labels for class
            {
                $attributes(where: $arg0 == $outer) { let Label$index: bool; }
            }

            @Label("Name")
            class Person includes Labels
            {
                let Name: string;
            }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains("$outer", StringComparison.Ordinal)
            && message.Text.Contains("outside", StringComparison.Ordinal));
    }

    // `@Ignore` and `@Constant` of the base library are ordinary attributes: a mixin reads their arguments like any other.
    [Fact]
    public void Logic_Attributes_ReadMapperConfiguration()
    {
        var unit = Expand("""
            mixin Configured for class
            {
                $attributes(where: $attributeText.Contains("Ignore")) { let Skip$index: string = $arg0|quote; }
                $attributes(where: $attributeText.Contains("Constant")) { let Fixed$index: string = $arg1|quote; }
            }

            @Ignore("Birthday")
            @Constant("Origin", "crm")
            class PersonDto includes Configured
            {
                let Origin: string;
            }
            """);

        Assert.Empty(unit.Messages);

        var dto = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var members = dto.Children.OfType<VariableStatement>().ToDictionary(member => member.Name);

        Assert.Equal("Birthday", Assert.IsType<LiteralNode>(members["Skip0"].Initializer).Value);
        Assert.Equal("crm", Assert.IsType<LiteralNode>(members["Fixed0"].Initializer).Value);
    }

    // An inner attribute loop in a field loop sees the field it runs for as `$outer`, so it can pick the attribute of that
    // field and not of another.
    [Fact]
    public void Logic_NestedLoop_OuterNameIsTheEnclosingItem()
    {
        var unit = Expand("""
            mixin Labels for class
            {
                $fields {
                    $attributes(where: $arg0 == $outer) { let Label$outer: string = $arg1|quote; }
                }
            }

            @Label("Name", "Full name")
            @Label("Age", "Years")
            class Person includes Labels
            {
                let Name: string;
                let Age: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var person = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = person.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("LabelName", names);
        Assert.Contains("LabelAge", names);
        Assert.Equal("Full name", Assert.IsType<LiteralNode>(
            person.Children.OfType<VariableStatement>().Single(member => member.Name == "LabelName").Initializer).Value);
    }

    // An `$argN` past the last argument is an error at the attribute, not the text of the placeholder.
    [Fact]
    public void Logic_Attributes_ArgumentOutOfRangeIsAnError()
    {
        var unit = Expand("""
            mixin Reads for class
            {
                $attributes(where: $argCount == "1") { let Probe$index: bool; }
                $attributes(where: $argCount == "1") { let Value$index: string = $arg5; }
            }

            @Label("only")
            class Point includes Reads
            {
                let X: i32;
            }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains("arg5", StringComparison.Ordinal)
            && message.Text.Contains("out of range", StringComparison.Ordinal));
    }

    // `$hasMemberOf` reads the members of another type of the compilation, not of the type the mixin is applied to.
    [Fact]
    public void Logic_HasMemberOf_ReadsAnotherTypesMembers()
    {
        var unit = Expand("""
            class Source
            {
                let Id: i32;
            }

            mixin Checks for class
            {
                $if $hasMemberOf(Source, "Id") { let HasId: bool; }
                $if $hasMemberOf(Source, "Missing") { let HasMissing: bool; }
            }

            class Target includes Checks
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var target = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(), type => type.Name == "Target");
        var names = target.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("HasId", names);
        Assert.DoesNotContain("HasMissing", names);
    }

    // `$fields(of: Type)` repeats over the fields of another type, once per field, in the target.
    [Fact]
    public void Logic_FieldsOf_RepeatsOverAnotherTypesFields()
    {
        var unit = Expand("""
            class Source
            {
                let Id: i32;
                let Name: string;
            }

            mixin Copies for class
            {
                $fields(of: Source) { let Copy$name: bool; }
            }

            class Target includes Copies
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var target = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(), type => type.Name == "Target");
        var names = target.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.True(names.Contains("CopyId") && names.Contains("CopyName"), $"Members: [{string.Join(",", names)}]");
    }

    // `$error` reports an error with its text, so the use of the mixin fails to compile.
    [Fact]
    public void Logic_Error_ReportsItsText()
    {
        var unit = Expand("""
            mixin Strict for class
            {
                $if !$hasMemberOf(Missing, "Id") { $error("no Id to copy") }
            }

            class Target includes Strict
            {
                let X: i32;
            }
            """);

        // The text of the error is reported, and the function is not an unknown one.
        Assert.Contains(unit.Messages, message => message.Severity == MessageSeverity.Error
            && message.Text.Contains("no Id to copy", StringComparison.Ordinal));
        Assert.DoesNotContain(unit.Messages, message => message.Text.Contains("Unknown compile-time function", StringComparison.Ordinal));
    }

    // A mixin's `$error` carries the position of the `includes` that applies the mixin, so the user finds the place.
    [Fact]
    public void Logic_Error_CarriesThePositionOfTheApplyingMixin()
    {
        var unit = Expand("""
            mixin Strict for class
            {
                $if !$hasMemberOf(Missing, "Id") { $error("no Id to copy") }
            }

            class Target includes Strict
            {
                let X: i32;
            }
            """);

        // The condition is evaluated more than once, but the same error is reported once, at the applying mixin.
        var errors = unit.Messages.Where(message => message.Text.Contains("no Id to copy", StringComparison.Ordinal)
            && message.Severity == MessageSeverity.Error).ToList();

        var error = Assert.Single(errors);
        Assert.NotNull(error.Range);
    }

    // An `$error` whose condition is false reports nothing.
    [Fact]
    public void Logic_Error_NotReachedReportsNothing()
    {
        var unit = Expand("""
            class Source
            {
                let Id: i32;
            }

            mixin Strict for class
            {
                $if !$hasMemberOf(Source, "Id") { $error("no Id to copy") }
            }

            class Target includes Strict
            {
                let X: i32;
            }
            """);

        Assert.DoesNotContain(unit.Messages, message => message.Text.Contains("no Id to copy", StringComparison.Ordinal));
    }

    // `$warning` reports a warning, not an error, with its text.
    [Fact]
    public void Logic_Warning_ReportsAWarningNotAnError()
    {
        var unit = Expand("""
            mixin Cautious for class
            {
                $if true { $warning("check this") }
            }

            class Target includes Cautious
            {
                let X: i32;
            }
            """);

        Assert.Contains(unit.Messages, message => message.Severity == MessageSeverity.Warning
            && message.Text.Contains("check this", StringComparison.Ordinal));
        Assert.DoesNotContain(unit.Messages, message => message.Severity == MessageSeverity.Error);
    }

    // The proposal's example: `$fields(of:)` and `$typeof` in one mixin, checked together.
    [Fact]
    public void Logic_ProposalExample_CombinesFieldsOfAndTypeOf()
    {
        var unit = Expand("""
            class Person
            {
                let Name: string;
                let Address: string;
            }

            mixin Copies for class
            {
                $fields(of: Person) { let Copy$name: bool; }
                $if $typeof(Person.Address) == "string" { let HasAddress: bool; }
            }

            class PersonCopy includes Copies
            {
                let Extra: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var copy = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(), type => type.Name == "PersonCopy");
        var names = copy.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("CopyName", names);
        Assert.Contains("CopyAddress", names);
        Assert.Contains("HasAddress", names);
    }

    // `$typeof(Type.member)` yields the declared type of the member, here the `string` of `Name`.
    [Fact]
    public void Logic_TypeOf_YieldsTheTypeOfAMember()
    {
        var unit = Expand("""
            class Source
            {
                let Name: string;
            }

            mixin Typed for class
            {
                $if $typeof(Source.Name) == "string" { let IsString: bool; }
            }

            class Target includes Typed
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var target = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(), type => type.Name == "Target");
        var names = target.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();
        Assert.Contains("IsString", names);
    }

    // A `$typeof` path that names no member is reported, not turned into a type.
    [Fact]
    public void Logic_TypeOf_MissingMemberIsReported()
    {
        var unit = Expand("""
            class Source
            {
                let Name: string;
            }

            mixin Typed for class
            {
                $if $typeof(Source.Missing) == "string" { let IsString: bool; }
            }

            class Target includes Typed
            {
                let X: i32;
            }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains("Missing", StringComparison.Ordinal));
    }

    // `$parameters(of:)` repeats over the parameters of the widest constructor of another type.
    [Fact]
    public void Logic_ParametersOf_ReadsTheWidestConstructorOfAnotherType()
    {
        var unit = Expand("""
            class Source
            {
                let Id: i32;

                constructor() { }
                constructor(id: i32, name: string) { }
            }

            mixin Copies for class
            {
                $parameters(of: Source) { let Param$name: bool; }
            }

            class Target includes Copies
            {
                let X: i32;
            }
            """);

        var target = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(), type => type.Name == "Target");
        var names = target.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("Paramid", names);
        Assert.Contains("Paramname", names);
    }

    // `$members(of:)` repeats over the mutable instance fields of another type, the members a value is built from.
    [Fact]
    public void Logic_MembersOf_ReadsAnotherTypesMembers()
    {
        var unit = Expand("""
            class Source
            {
                let Id: i32;
            }

            mixin Copies for class
            {
                $members(of: Source) { let Copy$name: bool; }
            }

            class Target includes Copies
            {
                let X: i32;
            }
            """);

        var target = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(), type => type.Name == "Target");
        var names = target.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("CopyId", names);
    }

    // A member inherited from a base type of the other type counts as a member of it.
    [Fact]
    public void Logic_HasMemberOf_SeesInheritedMembers()
    {
        var unit = Expand("""
            class Base
            {
                let Id: i32;
            }

            class Source : Base
            {
                let Name: string;
            }

            mixin Checks for class
            {
                $if $hasMemberOf(Source, "Id") { let HasInheritedId: bool; }
            }

            class Target includes Checks
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var target = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(), type => type.Name == "Target");
        var names = target.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("HasInheritedId", names);
    }

    // An unknown type name is reported at the mixin, not taken as a false answer.
    [Fact]
    public void Logic_HasMemberOf_UnknownTypeIsReported()
    {
        var unit = Expand("""
            mixin Checks for class
            {
                $if $hasMemberOf(Nowhere, "Id") { let HasId: bool; }
            }

            class Target includes Checks
            {
                let X: i32;
            }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains("Nowhere", StringComparison.Ordinal));
    }

    // Outside an attribute loop no attribute is read, so `$arg0` there is an error rather than the word `arg0`.
    [Fact]
    public void Logic_Attributes_ArgumentOutsideALoopIsAnError()
    {
        var unit = Expand("""
            mixin Bare for class
            {
                let Name: string = $arg0|quote;
            }

            @Label("only")
            class Point includes Bare
            {
                let X: i32;
            }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains("arg0", StringComparison.Ordinal)
            && message.Text.Contains("out of range", StringComparison.Ordinal));
    }

    // An attribute without arguments has an `argCount` of zero, so a loop over it still compiles.
    [Fact]
    public void Logic_Attributes_ArgumentCountIsZeroWithoutArguments()
    {
        var unit = Expand("""
            mixin Counts for class
            {
                $attributes(where: $argCount == "0") { let Bare$index: bool; }
            }

            @Flag
            class Point includes Counts
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = point.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("Bare0", names);
    }

    // `|quote` writes a value as an escaped string literal, so a quote and a backslash stay inside the value.
    [Fact]
    public void Logic_Attributes_QuoteEscapesTheArgument()
    {
        var unit = Expand("""
            mixin Quoted for class
            {
                $attributes(where: $argCount == "1") { let Text$index: string = $arg0|quote; }
            }

            @Label("say \"hi\"\\")
            class Point includes Quoted
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var text = Assert.Single(point.Children.OfType<VariableStatement>(), member => member.Name == "Text0");
        // The quoted text is a literal in the generated code, so its value is the original argument.
        Assert.Equal("say \"hi\"\\", Assert.IsType<LiteralNode>(text.Initializer).Value);
    }

    [Fact]
    public void AttributeArguments_SurviveTheLibraryTemplate()
    {
        const string mixinSource = """
            @Category($label, 3)
            mixin Marked(label: expr)
            {
                implement SELF
                {
                    func Tag() -> i32
                    {
                        return 0;
                    }
                }
            }
            """;

        var mixinUnit = CompilationUnit.FromText("mixins.scs", mixinSource);
        Assert.Empty(mixinUnit.Messages);

        var declaration = Assert.Single(mixinUnit.Declarations.Children.OfType<MixinDeclaration>());
        var template = MixinTemplateModelBuilder.FromDeclaration(declaration, mixinSource);
        Assert.Equal("@Category($label, 3)", Assert.Single(template.Attributes));

        var unit = CompilationUnit.FromText("use.scs", """
            class Point includes Marked("library")
            {
                let X: i32;
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(template);
        expander.Expand(unit);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var attribute = Assert.Single(point.Attributes);
        Assert.Equal("Category", attribute.Name.ToString());
        Assert.Equal("library", Assert.IsType<LiteralNode>(attribute.Children[0]).Value);
        Assert.Equal(3, Assert.IsType<LiteralNode>(attribute.Children[1]).Value);
    }

    [Fact]
    public void Fields_AreAddedToTheType()
    {
        var unit = Expand("""
            mixin Versioned
            {
                let Version: i32;
            }

            class Point includes Versioned
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = point.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("Version", names);
        Assert.Contains("X", names);
    }

    // A `$`-placeholder is replaced by the argument text, here inside the body of a generated function.
    [Fact]
    public void Argument_ReplacesThePlaceholderInTheBody()
    {
        var unit = Expand("""
            mixin Scale(factor: expr) for class
            {
                implement SELF
                {
                    func Scaled(value: i32) -> i32
                    {
                        return value * $factor;
                    }
                }
            }

            class Point includes Scale(2)
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));

        Assert.Equal("Scaled", function.Signature.Name.Name);

        // The argument stands where the placeholder was: `return value * 2;` holds the literal 2.
        Assert.Contains(AstTraversal.Descendants(function.Body!), node => node is LiteralNode { Value: 2 });
    }

    // `implement Point includes Equality;` adds the mixin to a type declared elsewhere in the same compilation.
    [Fact]
    public void ImplementBlock_CanIncludeAMixin()
    {
        var unit = Expand("""
            mixin Equality
            {
                implement SELF
                {
                    func Equals(other: SELF) -> bool
                    {
                        return true;
                    }
                }
            }

            class Point
            {
                let X: i32;
            }

            implement Point includes Equality;
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));

        Assert.Equal("Equals", function.Signature.Name.Name);
        Assert.Equal("Point", function.Signature.Parameters.Single().Type.ToString());
    }

    // The interface of the mixin belongs to the declared type, even when the mixin is included by an implement block.
    [Fact]
    public void ImplementBlock_AddsInterfacesToTheDeclaredType()
    {
        var unit = Expand("""
            mixin Equality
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

            class Point
            {
                let X: i32;
            }

            implement Point includes Equality;
            """);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Equal(["IEquatable"], point.Implementations.Select(name => name.ToString()));
    }

    [Fact]
    public void Interface_ReadsIncludes()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin Marker
            {
                let Field: i32;
            }

            interface IShape includes Marker
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var shape = Assert.Single(unit.Declarations.Children.OfType<InterfaceDeclaration>());
        Assert.Equal(["Marker"], shape.Includes.Select(mixin => mixin.Name));
    }

    // Two mixins that generate the same signature are an error instead of silently picking one.
    [Fact]
    public void TwoMixins_WithTheSameSignature_AreAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin First
            {
                implement SELF
                {
                    func Value() -> i32
                    {
                        return 1;
                    }
                }
            }

            mixin Second
            {
                implement SELF
                {
                    func Value() -> i32
                    {
                        return 2;
                    }
                }
            }

            class Point includes First, Second
            {
                let X: i32;
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages, message => message.Text.Contains("both declare 'Value'"));
    }

    // Public generated members must report a collision with a member declared by the target type.
    [Fact]
    public void DeclaredPublicMember_CollidingWithGeneratedMember_ReportsAnError()
    {
        var unit = Expand("""
            mixin Versioned
            {
                let Version: i32;
            }

            class Point includes Versioned
            {
                let Version: i32;
                let X: i32;
            }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains("Version", StringComparison.Ordinal)
            && message.Text.Contains("collides", StringComparison.Ordinal)
            && message.Text.Contains("Public generated members", StringComparison.Ordinal));

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var versions = point.Children.OfType<VariableStatement>().Where(field => field.Name == "Version");

        Assert.Single(versions);
    }

    [Fact]
    public void UnfulfilledRequirement_IsAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin Equality
            {
                requires IComparable;

                let Field: i32;
            }

            interface IComparable
            {
            }

            class Point includes Equality
            {
                let X: i32;
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages,
            message => message.Text.Contains("requires 'IComparable', which 'Point' does not implement"));
    }

    [Fact]
    public void FulfilledRequirement_IsNoError()
    {
        var unit = Expand("""
            mixin Equality
            {
                requires IComparable;

                let Field: i32;
            }

            class Point : IComparable includes Equality
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);
    }

    [Fact]
    public void MemberRequirements_AreCheckedAgainstTargetMembers()
    {
        var unit = Expand("""
            mixin Cloning
            {
                requires func Clone() -> Self;
                requires prop Count: i32;
                requires let Value: string;

                func Copy() -> SELF
                {
                    return self.Clone();
                }
            }

            class Point includes Cloning
            {
                let Value: string;

                prop Count: i32 => 3;

                func Clone() -> Point
                {
                    return self;
                }
            }
            """);

        Assert.Empty(unit.Messages);
    }

    [Fact]
    public void MissingMemberRequirement_IsAnError()
    {
        var unit = Expand("""
            mixin Named
            {
                requires func Name() -> string;
                requires prop Count: i32;
                requires let Value: string;

                let Marker: bool;
            }

            class Person includes Named
            {
                let Value: string;

                func Name(value: i32) -> string
                {
                    return "";
                }
            }
            """);

        Assert.Contains(unit.Messages,
            message => message.Text.Contains("requires 'prop Count: i32', which 'Person' does not provide"));
        Assert.Contains(unit.Messages,
            message => message.Text.Contains("requires 'func Name() -> string', which 'Person' does not provide"));
        Assert.DoesNotContain(unit.Messages,
            message => message.Text.Contains("requires 'let Value: string'"));
    }

    [Fact]
    public void MemberRequirement_CanBeSatisfiedByAnotherMixin()
    {
        var unit = Expand("""
            mixin ProvidesCount
            {
                implement SELF
                {
                    prop Count: i32 => 2;
                }
            }

            mixin NeedsCount
            {
                requires prop Count: i32;

                implement SELF
                {
                    func Twice() -> i32
                    {
                        return self.Count * 2;
                    }
                }
            }

            class Point includes ProvidesCount, NeedsCount
            {
            }
            """);

        Assert.Empty(unit.Messages);
    }

    [Fact]
    public void Union_Includes_AddsMembersToTheUnion()
    {
        var unit = Expand("""
            mixin Described
            {
                implement SELF
                {
                    func Describe() -> string
                    {
                        return "shape";
                    }
                }
            }

            union Shape(Circle, Square) includes Described;

            class Circle
            {
            }

            class Square
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        Assert.Equal("Shape", implementation.Target.ToString());
        Assert.Contains(implementation.Children.OfType<FunctionDefinition>(),
            function => function.Signature.Name.Name == "Describe");
    }

    [Fact]
    public void Union_MixinInterfaces_AreAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            interface IMarker
            {
            }

            mixin Marked
            {
                implements IMarker;
            }

            union Shape(Circle, Square) includes Marked;

            class Circle
            {
            }

            class Square
            {
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages,
            message => message.Text.Contains("adds interfaces to union 'Shape'"));
    }
    // A `$fields { ... $field ... }` block is written once per field of the type, so a mixin can name the fields it
    // has never seen.
    [Fact]
    public void FieldsBlock_IsRepeatedPerField()
    {
        var unit = Expand("""
            mixin Hashing for class, struct
            {
                implement SELF
                {
                    func GetHashCode() -> i32
                    {
                        let mut hash: i32 = 17;
                        $fields { hash = hash * 31 + $field; }
                        return hash;
                    }
                }
            }

            class Point includes Hashing
            {
                let X: i32;
                let Y: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));

        // One statement per field: two assignments inside the body of `GetHashCode`, one naming X and one naming Y.
        var body = AstTraversal.Descendants(function.Body!).ToList();
        var assignments = body.OfType<BinaryOperatorExpression>().Where(expression => expression.Operator == "=").ToList();
        var identifiers = body.OfType<Identifier>().Select(identifier => identifier.Name).ToList();

        Assert.Equal(2, assignments.Count);
        Assert.Contains("X", identifiers);
        Assert.Contains("Y", identifiers);
    }

    // A separator between the repetitions builds a list: `$fields(", ") { $field }` is `X, Y`, which a constructor
    // call or an array can take.
    [Fact]
    public void FieldsBlock_WithSeparator_BuildsAList()
    {
        var unit = Expand("""
            mixin Copy for class, struct
            {
                implement SELF
                {
                    func Copy() -> SELF
                    {
                        return SELF::new($fields(", ") { $field });
                    }
                }
            }

            class Point includes Copy
            {
                let X: i32;
                let Y: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));

        // `SELF::new(X, Y)`: one argument per field, in the order of the fields.
        var call = AstTraversal.Descendants(function.Body!).OfType<CallExpression>().Single(expression => expression.Callee.Name == "new");
        var names = call.Arguments.OfType<Identifier>().Select(identifier => identifier.Name).ToList();

        Assert.Equal(["X", "Y"], names);
    }

    [Fact]
    public void MixinOfAnotherKind_IsAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin Equality for struct
            {
                let Field: i32;
            }

            class Point includes Equality
            {
                let X: i32;
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages, message => message.Text.Contains("cannot be used on class 'Point'"));
    }

    [Fact]
    public void UnknownMixin_IsAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            class Point includes Unknown
            {
                let X: i32;
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages, message => message.Text.Contains("Mixin 'Unknown' is not known"));
    }

    // An enum has no methods of its own, so the members a mixin generates become an implementation block and reach
    // the enum as extension members.
    [Fact]
    public void Enum_Members_AreAddedAsExtensionBlock()
    {
        var unit = Expand("""
            mixin EnumExtras for enum
            {
                implement SELF
                {
                    func IsRed() -> bool
                    {
                        return self == Color::Red;
                    }

                    prop IsGreen: bool
                    {
                        get { return self == Color::Green; }
                    }
                }
            }

            enum Color includes EnumExtras
            {
                Red,
                Green
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        Assert.Equal("Color", implementation.Target.ToString());
        Assert.Contains(implementation.Members, member => member is FunctionDefinition function
                                                          && function.Signature.Name.Name == "IsRed");
        Assert.Contains(implementation.Members, member => member is PropertyDeclaration property
                                                          && property.Name == "IsGreen");
    }

    [Fact]
    public void Enum_TopLevelMixinMembers_AreAddedAsExtensionBlock()
    {
        var unit = Expand("""
            mixin EnumExtras for enum
            {
                func IsRed() -> bool
                {
                    return self == Color::Red;
                }
            }

            enum Color includes EnumExtras
            {
                Red
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        Assert.Equal("Color", implementation.Target.ToString());
        Assert.Contains(implementation.Members, member => member is FunctionDefinition function
                                                          && function.Signature.Name.Name == "IsRed");
    }

    [Fact]
    public void ImplementDeclaredEnum_WithMixin_AddsExtensionMembers()
    {
        var unit = Expand("""
            enum Color
            {
                Red,
                Green
            }

            mixin LocalExtras for enum
            {
                func IsRed() -> bool
                {
                    return self == Color::Red;
                }
            }

            implement Color includes LocalExtras;
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        Assert.Equal("Color", implementation.Target.ToString());
        Assert.Contains(implementation.Members, member => member is FunctionDefinition function
                                                          && function.Signature.Name.Name == "IsRed");
    }

    [Fact]
    public void Enum_MixinOfAnotherKind_IsAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin Equality for class
            {
                implement SELF
                {
                    func IsRed() -> bool
                    {
                        return true;
                    }
                }
            }

            enum Color includes Equality
            {
                Red
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages, message => message.Text.Contains("cannot be used on enum 'Color'"));
    }

    [Fact]
    public void Enum_MixinWithField_IsAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin WithField for enum
            {
                implement SELF
                {
                    let Value: i32;
                }
            }

            enum Color includes WithField
            {
                Red
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages, message => message.Text.Contains("adds the field 'Value' to enum 'Color'"));
    }

    [Fact]
    public void Enum_MixinWithInterface_IsAnError()
    {
        var unit = CompilationUnit.FromText("mixins.scs", """
            mixin WithInterface for enum
            {
                implements System.IComparable<SELF>;
            }

            enum Color includes WithInterface
            {
                Red
            }
            """);
        Assert.Empty(unit.Messages);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Contains(unit.Messages,
            message => message.Text.Contains("adds interfaces to enum 'Color'"));
    }

    [Fact]
    public void Enum_TypeCondition_MatchesItsName()
    {
        var unit = Expand("""
            mixin RedOnly for enum
            {
                implement SELF
                {
                    func IsRed() -> bool
                    {
                        $if $type.StartsWith("Col") { return true; }
                        return false;
                    }
                }
            }

            enum Color includes RedOnly
            {
                Red
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));
        Assert.Equal(2, function.Body!.Children.OfType<ReturnStatement>().Count());
    }

    [Fact]
    public void Logic_IfElseAndPredicates_SelectMembers()
    {
        var unit = Expand("""
            mixin Rules for class
            {
                $let hasX = $has(field, X);
                $if $hasX && $is(class) { let HasX: bool; }
                $else { let MissingX: bool; }
                $if !$has(field, Y) { let NoY: bool; }
            }

            class Point includes Rules
            {
                let X: i32;
                let Z: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = point.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("HasX", names);
        Assert.Contains("NoY", names);
        Assert.DoesNotContain("MissingX", names);
    }

    [Fact]
    public void Logic_LoopOptionsAndTransforms_GenerateMembers()
    {
        var unit = Expand("""
            mixin Listing for class
            {
                $fields(where: $name != "X", order: $name, descending: true) {
                    let Extra$name: i32;
                }
            }

            class Point includes Listing
            {
                let X: i32;
                let A: i32;
                let B: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var extraNames = point.Children.OfType<VariableStatement>()
            .Select(member => member.Name)
            .Where(name => name.StartsWith("Extra", StringComparison.Ordinal))
            .ToList();

        Assert.Equal(["ExtraB", "ExtraA"], extraNames);
    }

    [Fact]
    public void Logic_Init_GeneratesConstructor()
    {
        var unit = Expand("""
            mixin Auto for class
            {
                $init {
                    $fields { self.$name = $name; }
                }
            }

            class Point includes Auto
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var constructor = point.Children.OfType<ConstructorDefinition>().SingleOrDefault();
        Assert.NotNull(constructor);
        Assert.NotEmpty(constructor!.Body!.Children);
    }

    [Fact]
    public void Logic_Init_AppliesFieldDefaults()
    {
        var unit = Expand("""
            mixin Auto for class
            {
                $init {
                }
            }

            class Point includes Auto
            {
                let X: i32 = 5;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var constructor = Assert.Single(point.Children.OfType<ConstructorDefinition>());
        var assignment = Assert.Single(constructor.Body!.Children.OfType<BinaryOperatorExpression>(),
            expression => expression.Operator == "=");
        var value = Assert.IsType<LiteralNode>(assignment.Right);

        Assert.Equal(5, value.Value);
    }

    [Fact]
    public void Logic_Init_SynthesizesPrimaryParameters()
    {
        var unit = Expand("""
            mixin Auto for class
            {
                $init {
                }
            }

            class Counter(mut count: i32) includes Auto
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var counter = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var constructor = Assert.Single(counter.Children.OfType<ConstructorDefinition>());
        var parameter = Assert.Single(constructor.Signature.Parameters);

        Assert.Equal("count", parameter.Name);
        Assert.Equal("i32", parameter.Type.ToString());
        Assert.True(parameter.IsMutable);
    }

    [Fact]
    public void Logic_Init_ExplicitHeaderIsKept()
    {
        var unit = Expand("""
            mixin Auto for class
            {
                $init(other: i32) {
                    self.X = other;
                }
            }

            class Point(value: i32) includes Auto
            {
                let mut X: i32 = 0;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var constructor = Assert.Single(point.Children.OfType<ConstructorDefinition>());

        Assert.Equal("other", Assert.Single(constructor.Signature.Parameters).Name);
    }

    [Fact]
    public void Logic_Factory_GeneratesStaticMethod()
    {
        var unit = Expand("""
            mixin Polar for class
            {
                $factory FromX(X: i32) {
                    return SELF::new(X);
                }

                $factory Empty {
                    return SELF::new(0);
                }
            }

            class Point includes Polar
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var factory = Assert.Single(point.Children.OfType<FunctionDefinition>(),
            function => function.Signature.Name.Name == "FromX");
        Assert.True(factory.HasModifier(Modifier.Static));
        Assert.Equal("Point", factory.Signature.ReturnType?.ToString());
        Assert.Equal("X", Assert.Single(factory.Signature.Parameters).Name);

        var identifiers = AstTraversal.Descendants(factory.Body!).OfType<Identifier>()
            .Select(identifier => identifier.Name).ToList();
        Assert.Contains("Point", identifiers);
        Assert.Contains("X", identifiers);

        var empty = Assert.Single(point.Children.OfType<FunctionDefinition>(),
            function => function.Signature.Name.Name == "Empty");
        Assert.Empty(empty.Signature.Parameters);
    }

    [Fact]
    public void Logic_Factory_RendersPlaceholdersInHeaderAndBody()
    {
        var unit = Expand("""
            mixin CopyFactories for class
            {
                $fields {
                    $factory Copy$name(value: $type) {
                        return SELF::new(value);
                    }
                }
            }

            class Point includes CopyFactories
            {
                let X: i32;
                let Y: string;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var copyX = Assert.Single(point.Children.OfType<FunctionDefinition>(),
            function => function.Signature.Name.Name == "CopyX");
        Assert.Equal("i32", Assert.Single(copyX.Signature.Parameters).Type.ToString());
        Assert.Equal("Point", copyX.Signature.ReturnType?.ToString());

        var copyY = Assert.Single(point.Children.OfType<FunctionDefinition>(),
            function => function.Signature.Name.Name == "CopyY");
        Assert.Equal("string", Assert.Single(copyY.Signature.Parameters).Type.ToString());
    }

    [Fact]
    public void Logic_Gensym_IsUniquePerExpansion()
    {
        var unit = Expand("""
            mixin Fresh for class
            {
                func Get() -> string
                {
                    return $gensym(temp);
                }
            }

            class Point includes Fresh
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(point.Children.OfType<FunctionDefinition>()
            .Single(member => member.Signature.Name.Name == "Get"));
        var identifier = Assert.Single(AstTraversal.Descendants(function.Body!).OfType<Identifier>(),
            node => node.Name.StartsWith("temp", StringComparison.Ordinal));
        Assert.NotEqual("temp", identifier.Name);
    }

    [Fact]
    public void Logic_GensymName_IsNotRehygienizedWhenUsedAsLocal()
    {
        var unit = Expand("""
            mixin Fresh for class
            {
                func Get() -> string
                {
                    let temp1: string = "kept";
                    return $gensym(temp);
                }
            }
            class Point includes Fresh { }
            """);

        Assert.Empty(unit.Messages);
        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var function = Assert.Single(point.Children.OfType<FunctionDefinition>());
        var local = Assert.Single(function.Body!.Children.OfType<VariableStatement>());
        Assert.NotEqual("temp1", local.Name);
        Assert.DoesNotContain(AstTraversal.Descendants(function.Body).OfType<Identifier>(), identifier => identifier.Name == "temp1");
    }

    [Fact]
    public void Doc_IsAddedToGeneratedMember_WithPlaceholders()
    {
        var unit = Expand("""
            mixin Documented for class
            {
                $fields {
                    $doc("The $field field.")
                    let Copy$field: i32;
                }
            }

            class Point includes Documented
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var field = Assert.Single(point.Children.OfType<VariableStatement>(),
            member => member.Name == "CopyX");
        Assert.NotNull(field.DocCommentOrDefault);
        Assert.Contains("<summary>The X field.</summary>",
            field.DocCommentOrDefault!.Document.DocumentElement!.InnerXml);
    }

    [Fact]
    public void Doc_ExpandsMixinArguments_AndKeepsRawXml()
    {
        var unit = Expand("""
            mixin Copied(member: name) for class
            {
                $doc("<summary>Copies $member <see cref=\"Point\"/>.</summary>")
                let Added: i32;
            }

            class Point includes Copied(Value)
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var field = Assert.Single(point.Children.OfType<VariableStatement>(),
            member => member.Name == "Added");
        Assert.NotNull(field.DocCommentOrDefault);
        Assert.Contains("Copies Value <see cref=\"Point\" />.",
            field.DocCommentOrDefault!.Document.DocumentElement!.InnerXml);
    }

    [Theory]
    [InlineData("implement SELF { func F() -> i32 { return 1; }\n/// end\n }")]
    [InlineData("implement SELF { func F() -> i32 {\n/// inner\nreturn 1;\n/// end\n } }")]
    [InlineData("implement SELF { $fields { func Get$field() -> i32 { return 1; }\n/// end\n } }")]
    [InlineData("let A: i32;\n/// end\n")]
    [InlineData("@Obsolete\n/// late\nlet A: i32;")]
    public void DocComment_WithoutFollowingDeclaration_IsAccepted(string body)
    {
        Expand("mixin M for class {\n" + body + "\n}\nclass Point includes M { let X: i32; }\n/// end\n");
    }

    [Fact]
    public void MemberDocInMixinBody_WinsOverMixinDescription()
    {
        var unit = Expand("""
            /// Mixin description.
            mixin Counted for class
            {
                /// Member description.
                let Count: i32;
            }

            class Point includes Counted
            {
            }
            """);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var field = Assert.Single(point.Children.OfType<VariableStatement>());
        Assert.Contains("Member description.", field.DocCommentOrDefault!.Document.DocumentElement!.InnerXml);
    }

    [Fact]
    public void MixinDescription_GeneratesDocsForMembers()
    {
        var unit = Expand("""
            /// <summary>Generated for $field.</summary>
            mixin Described for class
            {
                $fields {
                    let Copy$field: i32;
                }
            }

            class Point includes Described
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var field = Assert.Single(point.Children.OfType<VariableStatement>(),
            member => member.Name == "CopyX");
        Assert.NotNull(field.DocCommentOrDefault);
        Assert.Contains("<summary>Generated for X.</summary>",
            field.DocCommentOrDefault!.Document.DocumentElement!.InnerXml);
    }

    [Fact]
    public void MultiLineMixinDescription_StandsBeforeAPlaceholderModifier()
    {
        var unit = Expand("""
            /// <summary>
            /// First line.
            /// Second line.
            /// </summary>
            mixin Described(access: accessModifier = public) for class
            {
                implement SELF
                {
                    $access func Run()
                    {
                    }

                    // A line comment before the member.
                    operator func equality(lhs: SELF, rhs: SELF) -> bool
                    {
                        return true;
                    }
                }
            }

            class Point includes Described(access: internal)
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var functions = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>())
            .Members.OfType<FunctionDefinition>().ToList();

        Assert.Equal(2, functions.Count);
        Assert.All(functions, function => Assert.Contains("Second line.",
            function.DocCommentOrDefault!.Document.DocumentElement!.InnerXml));
    }

    [Fact]
    public void OwnDoc_OverridesMixinDescription()
    {
        var unit = Expand("""
            /// <summary>Mixin description.</summary>
            mixin Described for class
            {
                /// <summary>Own doc.</summary>
                let X: i32;

                let Y: i32;
            }

            class Point includes Described
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var own = Assert.Single(point.Children.OfType<VariableStatement>(), member => member.Name == "X");
        var generated = Assert.Single(point.Children.OfType<VariableStatement>(), member => member.Name == "Y");
        Assert.Contains("<summary>Own doc.</summary>", own.DocCommentOrDefault!.Document.DocumentElement!.InnerXml);
        Assert.Contains("<summary>Mixin description.</summary>",
            generated.DocCommentOrDefault!.Document.DocumentElement!.InnerXml);
        Assert.DoesNotContain("Mixin description", own.DocCommentOrDefault!.Document.DocumentElement!.InnerXml);
    }

    [Fact]
    public void MixinDescription_GeneratesDocsForImplementationMembers()
    {
        var unit = Expand("""
            /// <summary>Generated for SELF.</summary>
            mixin Described for class
            {
                implement SELF
                {
                    func Value() -> i32
                    {
                        return 1;
                    }
                }
            }

            class Point includes Described
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var function = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>())
            .Members.OfType<FunctionDefinition>().Single(member => member.Signature.Name.Name == "Value");
        Assert.Contains("<summary>Generated for Point.</summary>",
            function.DocCommentOrDefault!.Document.DocumentElement!.InnerXml);
    }

    [Fact]
    public void Logic_IsMutable_MatchesTargetMutability()
    {
        var unit = Expand("""
            mixin Tracked for class, struct
            {
                $if $isMutable() { let MutableTarget: bool; }
                $else { let ImmutableTarget: bool; }
            }

            mut struct Counter includes Tracked
            {
                let mut N: i32;
            }

            struct Point includes Tracked
            {
                let X: i32;
            }

            class Holder includes Tracked
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var counter = Assert.Single(unit.Declarations.Children.OfType<StructDeclaration>(),
            type => type.Name == "Counter");
        var point = Assert.Single(unit.Declarations.Children.OfType<StructDeclaration>(),
            type => type.Name == "Point");
        var holder = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(),
            type => type.Name == "Holder");

        Assert.Contains(counter.Children.OfType<VariableStatement>(), field => field.Name == "MutableTarget");
        Assert.DoesNotContain(counter.Children.OfType<VariableStatement>(), field => field.Name == "ImmutableTarget");

        Assert.Contains(point.Children.OfType<VariableStatement>(), field => field.Name == "ImmutableTarget");
        Assert.DoesNotContain(point.Children.OfType<VariableStatement>(), field => field.Name == "MutableTarget");

        Assert.Contains(holder.Children.OfType<VariableStatement>(), field => field.Name == "MutableTarget");
    }

    [Fact]
    public void Logic_IsMutable_MatchesMembers()
    {
        var unit = Expand("""
            mixin Inspect for class, struct
            {
                $if $isMutable(field, Count) { let MutableField: bool; }
                $if $isMutable(field, Id) { let ImmutableField: bool; }
                $if $isMutable(field, Missing) { let MissingField: bool; }
                $if $isMutable(property, Value) { let MutableProperty: bool; }
                $if $isMutable(method, Bump) { let MutableMethod: bool; }
                $fields(where: $isMutable) { let MutableLoop$name: bool; }
                $methods(where: $isMutable) { let MutableMethodLoop$name: bool; }
            }

            mut struct Counter includes Inspect
            {
                let mut Count: i32;
                let Id: i32;

                prop Value: i32
                {
                    get { return Count; }
                    set { Count = value; }
                }

                mut func Bump() { Count = Count + 1; }
                func Read() -> i32 { return Count; }
            }
            """);

        Assert.Empty(unit.Messages);

        var counter = Assert.Single(unit.Declarations.Children.OfType<StructDeclaration>());
        var names = counter.Children.OfType<VariableStatement>().Select(field => field.Name).ToList();

        Assert.Contains("MutableField", names);
        Assert.DoesNotContain("ImmutableField", names);
        Assert.DoesNotContain("MissingField", names);
        Assert.Contains("MutableProperty", names);
        Assert.Contains("MutableMethod", names);
        Assert.Contains("MutableLoopCount", names);
        Assert.DoesNotContain("MutableLoopId", names);
        Assert.Contains("MutableMethodLoopBump", names);
        Assert.DoesNotContain("MutableMethodLoopRead", names);
    }

    [Fact]
    public void Logic_IsMutable_RendersAsExpression()
    {
        var unit = Expand("""
            mixin Probe for class, struct
            {
                implement SELF
                {
                    func HasMutableCount() -> bool
                    {
                        return $isMutable(field, Count);
                    }
                }
            }

            mut struct MutableCounter includes Probe
            {
                let mut Count: i32;
            }

            struct ImmutableCounter includes Probe
            {
                let Count: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var mutable = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>(),
            implementation => implementation.Target.ToString() == "MutableCounter");
        var immutable = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>(),
            implementation => implementation.Target.ToString() == "ImmutableCounter");

        var mutableFunction = mutable.Members.OfType<FunctionDefinition>().Single();
        var immutableFunction = immutable.Members.OfType<FunctionDefinition>().Single();

        var mutableLiteral = Assert.IsType<LiteralNode>(
            Assert.Single(AstTraversal.Descendants(mutableFunction.Body!).OfType<LiteralNode>()));
        var immutableLiteral = Assert.IsType<LiteralNode>(
            Assert.Single(AstTraversal.Descendants(immutableFunction.Body!).OfType<LiteralNode>()));
        Assert.Equal(true, mutableLiteral.Value);
        Assert.Equal(false, immutableLiteral.Value);
    }

    [Fact]
    public void Logic_IsStatic_MatchesTargetStaticness()
    {
        var unit = Expand("""
            mixin Probe for class, struct
            {
                $if $isStatic() { let StaticTarget: bool; }
                $else { let InstanceTarget: bool; }
            }

            static class Registry includes Probe
            {
                static let Offset: i32 = 1;
            }

            class Holder includes Probe
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var registry = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(),
            type => type.Name == "Registry");
        var holder = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(),
            type => type.Name == "Holder");

        Assert.Contains(registry.Children.OfType<VariableStatement>(), field => field.Name == "StaticTarget");
        Assert.DoesNotContain(registry.Children.OfType<VariableStatement>(), field => field.Name == "InstanceTarget");
        Assert.Contains(holder.Children.OfType<VariableStatement>(), field => field.Name == "InstanceTarget");
        Assert.DoesNotContain(holder.Children.OfType<VariableStatement>(), field => field.Name == "StaticTarget");
    }

    // Static members of a mixin become static members of the type, not extension methods.
    [Fact]
    public void StaticMembers_BecomeStaticMembersOfTheType()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "static-mixins.scs"));
        var assembly = Assembly.LoadFrom(dll);
        var holder = assembly.GetTypes().Single(type => type.Name == "Holder");
        var globals = CompilerRunner.ProgramGlobals(assembly);

        var getter = holder.GetMethod("get_Count", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(getter);
        Assert.Empty(getter!.GetParameters());

        var setter = holder.GetMethod("set_Count", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(setter);
        Assert.Equal(typeof(int), setter!.GetParameters().Single().ParameterType);

        var doubled = holder.GetMethod("Doubled", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(doubled);
        Assert.False(doubled!.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute)));

        globals.GetMethod("setCount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [4]);
        Assert.Equal(4, (int)globals.GetMethod("getCount", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static)!.Invoke(null, null)!);
        Assert.Equal(8, (int)globals.GetMethod("doubled", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static)!.Invoke(null, null)!);

        var instance = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(holder);
        holder.GetMethod("WriteCount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(instance, [11]);
        Assert.Equal(11, (int)holder.GetMethod("ReadCount", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance)!.Invoke(instance, null)!);
    }

    [Fact]
    public void GeneratedFactories_BuildTargetInstance()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "generated-factories.scs"));
        var assembly = Assembly.LoadFrom(dll);
        var point = assembly.GetTypes().Single(type => type.Name == "Point");
        var globals = CompilerRunner.ProgramGlobals(assembly);

        var create = point.GetMethod("Create", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(create);
        Assert.Equal(point, create!.ReturnType);
        Assert.Equal(typeof(int), Assert.Single(create.GetParameters()).ParameterType);

        var created = globals.GetMethod("createPoint", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static)!.Invoke(null, [7]);
        Assert.Equal(7, (int)point.GetMethod("GetX", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance)!.Invoke(created, null)!);

        var origin = globals.GetMethod("originPoint", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static)!.Invoke(null, null);
        Assert.Equal(0, (int)point.GetMethod("GetX", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance)!.Invoke(origin, null)!);
    }

    [Fact]
    public void Logic_IsStatic_MatchesMembers()
    {
        var unit = Expand("""
            mixin Inspect for class, struct
            {
                $if $isStatic(field, Offset) { let StaticField: bool; }
                $if $isStatic(field, Count) { let InstanceField: bool; }
                $if $isStatic(field, Missing) { let MissingField: bool; }
                $if $isStatic(property, Version) { let StaticProperty: bool; }
                $if $isStatic(method, Prefix) { let StaticMethod: bool; }
                $fields(where: $isStatic) { let StaticLoop$name: bool; }
                $properties(where: $isStatic) { let StaticPropertyLoop$name: bool; }
                $methods(where: $isStatic) { let StaticMethodLoop$name: bool; }
                $constants(where: $isStatic) { let StaticConstantLoop$name: bool; }
            }

            struct Counter includes Inspect
            {
                static let Offset: i32 = 100;
                let Count: i32;
                static prop Version: i32 { get { return 1; } }
                static func Prefix() -> i32 { return 1; }
                func Read() -> i32 { return Count; }
            }
            """);

        Assert.Empty(unit.Messages);

        var counter = Assert.Single(unit.Declarations.Children.OfType<StructDeclaration>());
        var names = counter.Children.OfType<VariableStatement>().Select(field => field.Name).ToList();

        Assert.Contains("StaticField", names);
        Assert.DoesNotContain("InstanceField", names);
        Assert.DoesNotContain("MissingField", names);
        Assert.Contains("StaticProperty", names);
        Assert.Contains("StaticMethod", names);
        Assert.Contains("StaticLoopOffset", names);
        Assert.DoesNotContain("StaticLoopCount", names);
        Assert.Contains("StaticPropertyLoopVersion", names);
        Assert.Contains("StaticMethodLoopPrefix", names);
        Assert.DoesNotContain("StaticMethodLoopRead", names);
        Assert.Contains("StaticConstantLoopOffset", names);
        Assert.DoesNotContain("StaticConstantLoopCount", names);
    }

    [Fact]
    public void Logic_IsStatic_RendersAsExpression()
    {
        var unit = Expand("""
            mixin Probe for class, struct
            {
                implement SELF
                {
                    func HasStaticOffset() -> bool
                    {
                        return $isStatic(field, Offset);
                    }
                }
            }

            struct StaticCounter includes Probe
            {
                static let Offset: i32 = 1;
                let Count: i32;
            }

            struct PlainCounter includes Probe
            {
                let Count: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var staticCounter = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>(),
            implementation => implementation.Target.ToString() == "StaticCounter");
        var plainCounter = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>(),
            implementation => implementation.Target.ToString() == "PlainCounter");

        var staticFunction = staticCounter.Members.OfType<FunctionDefinition>().Single();
        var plainFunction = plainCounter.Members.OfType<FunctionDefinition>().Single();

        var staticLiteral = Assert.IsType<LiteralNode>(
            Assert.Single(AstTraversal.Descendants(staticFunction.Body!).OfType<LiteralNode>()));
        var plainLiteral = Assert.IsType<LiteralNode>(
            Assert.Single(AstTraversal.Descendants(plainFunction.Body!).OfType<LiteralNode>()));
        Assert.Equal(true, staticLiteral.Value);
        Assert.Equal(false, plainLiteral.Value);
    }

    [Fact]
    public void Logic_IsStatic_AsLoopVariableInBody()
    {
        var unit = Expand("""
            mixin Mark for class, struct
            {
                $fields {
                    $if $isStatic { let Static$name: bool; }
                    $else { let Instance$name: bool; }
                }
                $properties {
                    $if $isStatic { let StaticProp$name: bool; }
                    $else { let InstanceProp$name: bool; }
                }
            }

            struct Mixed includes Mark
            {
                static let Offset: i32 = 1;
                let Count: i32;
                static prop Version: i32 { get { return 1; } }
                prop Value: i32 { get { return Count; } }
            }
            """);

        Assert.Empty(unit.Messages);

        var mixed = Assert.Single(unit.Declarations.Children.OfType<StructDeclaration>());
        var names = mixed.Children.OfType<VariableStatement>().Select(field => field.Name).ToList();

        Assert.Contains("StaticOffset", names);
        Assert.DoesNotContain("InstanceOffset", names);
        Assert.Contains("InstanceCount", names);
        Assert.DoesNotContain("StaticCount", names);
        Assert.Contains("StaticPropVersion", names);
        Assert.DoesNotContain("InstancePropVersion", names);
        Assert.Contains("InstancePropValue", names);
        Assert.DoesNotContain("StaticPropValue", names);
    }

    [Fact]
    public void Quote_Splice_GeneratesMembers()
    {
        var unit = Expand("""
            mixin Quoted for class
            {
                $const body = $quote { let Added: i32; };
                $splice($body)
            }

            class Point includes Quoted
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Contains(point.Children.OfType<VariableStatement>(), member => member.Name == "Added");
    }

    [Fact]
    public void Quote_Splice_ResolvesPlaceholdersAndLoopsInTheCurrentContext()
    {
        var unit = Expand("""
            mixin QuotedLoop for class
            {
                $let body = $quote { let Extra$name: i32; };
                $fields { $splice($body) }
            }

            class Point includes QuotedLoop
            {
                let X: i32;
                let Y: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = point.Children.OfType<VariableStatement>().Select(member => member.Name).ToList();

        Assert.Contains("ExtraX", names);
        Assert.Contains("ExtraY", names);
    }

    [Fact]
    public void Quote_Splice_CanBeUsedRepeatedly()
    {
        var unit = Expand("""
            mixin Repeated for class
            {
                $let body = $quote { func Get$name() -> i32 { return 1; } };
                $fields { $splice($body) }
            }

            class Point includes Repeated
            {
                let A: i32;
                let B: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = point.Children.OfType<FunctionDefinition>()
            .Concat(unit.Declarations.Children.OfType<ImplementationDeclaration>()
                .SelectMany(implementation => implementation.Members).OfType<FunctionDefinition>())
            .Select(function => function.Signature.Name.Name)
            .ToList();
        Assert.True(names.Contains("GetA") && names.Contains("GetB") && names.Count == 2,
            "Names: " + string.Join(",", names));
    }

    // A member that is only a splice has its graph from the quoted fragment, so the expansion builds it without text.
    [Fact]
    public void Quote_Splice_SingleSplice_HasAGraph()
    {
        const string source = """
            mixin Single for class
            {
                $let body = $quote { func Answer() -> i32 { return 42; } };
                $splice($body)
            }
            """;

        var unit = CompilationUnit.FromText("mixins.scs", source);
        var mixin = Assert.Single(unit.Declarations.Children.OfType<MixinDeclaration>());
        var model = MixinTemplateModelBuilder.FromDeclaration(mixin, source);

        var member = Assert.Single(model.Members, candidate => candidate.Body.OfType<TemplateSplice>().Any());
        Assert.NotNull(member.Graph);
    }

    // A member that is only a splice takes its syntax from the quoted fragment, so the member comes out as written.
    [Fact]
    public void Quote_Splice_SingleSplice_KeepsTheQuotedMember()
    {
        var unit = Expand("""
            mixin Single for class
            {
                $let body = $quote { func Answer() -> i32 { return 42; } };
                $splice($body)
            }

            class Point includes Single
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Contains(point.Children.OfType<FunctionDefinition>(), function => function.Signature.Name.Name == "Answer");
    }

    // A statement quote with a field placeholder is spliced into a method body once per field, as `CopyFrom` does.
    [Fact]
    public void Quote_Splice_StatementQuote_SplicesOncePerField()
    {
        var unit = Expand("""
            mixin Assign for class
            {
                $let assignField = $quote { self.$field = other.$field; };

                implement SELF
                {
                    mut func CopyFrom(other: SELF) -> none
                    {
                        $fields { $splice($assignField) }
                    }
                }
            }

            class Point includes Assign
            {
                let X: i32;
                let Y: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));
        var assignments = function.Body!.Children.OfType<BinaryOperatorExpression>()
            .Where(expression => expression.Operator == "=")
            .ToList();
        Assert.Equal(2, assignments.Count);
    }

    // A `$name` placeholder in a statement quote takes the field name in each loop iteration.
    [Fact]
    public void Quote_Splice_StatementQuote_UsesTheFieldNameInEachIteration()
    {
        var unit = Expand("""
            mixin Extra for class
            {
                $let body = $quote { let Extra$name: i32; };

                implement SELF
                {
                    func Probe() -> none
                    {
                        $fields { $splice($body) }
                    }
                }
            }

            class Point includes Extra
            {
                let X: i32;
                let Y: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));
        var names = function.Body!.Children.OfType<VariableStatement>().Select(statement => statement.Name).ToList();

        Assert.Contains("ExtraX", names);
        Assert.Contains("ExtraY", names);
    }

    // A doc comment of a generated member is kept in the graph, so the member does not fall back to its text.
    [Fact]
    public void Documented_Member_HasAGraph()
    {
        const string source = """
            mixin Documented for class
            {
                implement SELF
                {
                    /// Answers the question.
                    func Answer() -> i32
                    {
                        return 42;
                    }
                }
            }
            """;

        var unit = CompilationUnit.FromText("mixins.scs", source);
        var mixin = Assert.Single(unit.Declarations.Children.OfType<MixinDeclaration>());
        var model = MixinTemplateModelBuilder.FromDeclaration(mixin, source);

        var member = Assert.Single(model.Members);
        Assert.NotNull(member.Graph);
    }

    [Fact]
    public void Loop_LetWithNameInTheMemberName_ExpandsEachField()
    {
        var unit = Expand("""
            mixin Named for class
            {
                $fields {
                    let Copy$name: i32;
                }
            }

            class Point includes Named
            {
                let X: i32;
                let Y: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = point.Children.OfType<VariableStatement>().Select(field => field.Name).ToList();
        Assert.Contains("CopyX", names);
        Assert.Contains("CopyY", names);
    }

    // A transform after a loop variable applies to its text, so `$name|pascal` names the member `Value`, not `value|pascal`.
    [Fact]
    public void Loop_NameWithTransform_AppliesTheTransform()
    {
        var unit = Expand("""
            mixin Named for class
            {
                $fields {
                    let $name|pascal: i32;
                }
            }

            class Point includes Named
            {
                let value: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var names = point.Children.OfType<VariableStatement>().Select(field => field.Name).ToList();
        Assert.Contains("Value", names);
        Assert.DoesNotContain(names, name => name.Contains('|', StringComparison.Ordinal));
    }

    // A `$name` in the doc comment of a member in a field loop takes the field name in each iteration.
    [Fact]
    public void Documented_Member_InALoop_ResolvesTheNameInItsDoc()
    {
        var unit = Expand("""
            mixin Named for class
            {
                $fields {
                    /// Returns the $name field.
                    let Copy$name: i32;
                }
            }

            class Point includes Named
            {
                let X: i32;
                let Y: i32;
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var docs = point.Children.OfType<VariableStatement>()
            .ToDictionary(field => field.Name, field => field.DocCommentOrDefault?.Document.DocumentElement?.InnerXml.Trim());

        Assert.Equal("Returns the X field.", docs["CopyX"]);
        Assert.Equal("Returns the Y field.", docs["CopyY"]);
    }

    [Fact]
    public void Condition_AtMemberLevel_GeneratesTheMember()
    {
        var unit = Expand("""
            mixin Optional(flag: bool = true) for class
            {
                $if $flag { let Extra: i32; }
            }

            class Point includes Optional
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Contains(point.Children.OfType<VariableStatement>(), field => field.Name == "Extra");
    }

    [Fact]
    public void Parameter_DefaultNumber_StaysANumber()
    {
        var unit = Expand("""
            mixin Counted(count: i32 = 5) for class
            {
                implement SELF
                {
                    func Count() -> i32 { return $count; }
                }
            }

            class Point includes Counted
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));
        var result = Assert.Single(function.Body!.Children.OfType<ReturnStatement>());
        Assert.Equal(5, Convert.ToInt32(Assert.IsType<LiteralNode>(result.Children.First()).Value));
        Assert.IsNotType<string>(Assert.IsType<LiteralNode>(result.Children.First()).Value);
    }

    [Theory]
    [InlineData("$else if", "true", 2)]
    [InlineData("$else if", "false", 1)]
    [InlineData("$else $if", "true", 2)]
    [InlineData("$else $if", "false", 1)]
    public void Condition_WithElseIfInABody_ChoosesByTheSecondCondition(string chain, string second, int returns)
    {
        var unit = Expand("""
            mixin Chained(first: bool = false, second: bool = false) for class
            {
                implement SELF
                {
                    func Value() -> i32
                    {
                        $if $first { return 1; } CHAIN $second { return 2; }
                        return 3;
                    }
                }
            }

            class Point includes Chained(second: SECOND)
            {
            }
            """.Replace("SECOND", second).Replace("CHAIN", chain));

        Assert.Empty(unit.Messages);

        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        var function = Assert.IsType<FunctionDefinition>(Assert.Single(implementation.Members));
        Assert.Equal(returns, function.Body!.Children.OfType<ReturnStatement>().Count());
    }

    [Fact]
    public void Loop_AtMemberLevel_IsBuiltFromTheGraph()
    {
        const string source = """
            mixin Copies for class
            {
                $fields { let Copy$name: i32; }

                implement SELF
                {
                    $fields { func Read$name() -> i32 { return self.$field; } }
                }
            }

            class Point includes Copies
            {
                let X: i32;
                let Y: i32;
            }
            """;
        var declared = CompilationUnit.FromText("mixins.scs", source);
        var mixin = Assert.Single(declared.Declarations.Children.OfType<MixinDeclaration>());
        Assert.All(MixinTemplateModelBuilder.FromDeclaration(mixin, source).Members,
            member => Assert.NotNull(member.Graph));

        var unit = Expand(source);

        Assert.Empty(unit.Messages);
        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Equal(["X", "Y", "CopyX", "CopyY"],
            point.Children.OfType<VariableStatement>().Select(field => field.Name));
        var implementation = Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>());
        Assert.Equal(["ReadX", "ReadY"],
            implementation.Members.OfType<FunctionDefinition>().Select(function => function.Signature.Name.Name));
    }

    [Fact]
    public void Generated_FieldWithoutInitializer_HasNoInitializer()
    {
        var unit = Expand("""
            mixin Plain for class
            {
                let Version: i32;
            }

            class Point includes Plain
            {
            }
            """);

        Assert.Empty(unit.Messages);

        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        var field = Assert.Single(point.Children.OfType<VariableStatement>());
        Assert.IsType<EmptyNode>(field.Initializer);
    }

    [Fact]
    public void Rule_InsideAFunctionBody_IsFound()
    {
        var unit = Expand("""
            mixin Texted for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        let mut text = "";
                        $fields { text = $code(text, $field); }
                        return text;
                        $rule(text, i32) { "number" }
                    }
                }
            }

            class Point includes Texted
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);
    }

    [Theory]
    [InlineData("X", "First,Second")]
    [InlineData("Y", "Other")]
    public void Condition_OnAPredicate_AtMemberLevel_IsBuiltFromTheGraph(string field, string expected)
    {
        var source = $$"""
            mixin Optional for class
            {
                $if $has(field, {{field}}) { let First: bool; let Second: bool; } $else { let Other: bool; }
            }

            class Point includes Optional
            {
                let X: i32;
            }
            """;
        var declared = CompilationUnit.FromText("mixins.scs", source);
        var mixin = Assert.Single(declared.Declarations.Children.OfType<MixinDeclaration>());
        Assert.NotNull(Assert.Single(MixinTemplateModelBuilder.FromDeclaration(mixin, source).Members).Graph);

        var unit = Expand(source);

        Assert.Empty(unit.Messages);
        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Equal(expected, string.Join(",",
            point.Children.OfType<VariableStatement>().Select(member => member.Name).Where(name => name != "X")));
    }

    [Fact]
    public void Condition_OnACompileTimeVariable_SeesItsValue()
    {
        var unit = Expand("""
            mixin Declared for class
            {
                $let wanted = $has(field, X);
                $if $wanted { let Extra: bool; }
            }

            class Point includes Declared
            {
                let X: i32;
            }
            """);

        Assert.Empty(unit.Messages);
        var point = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Contains(point.Children.OfType<VariableStatement>(), member => member.Name == "Extra");
    }

    [Theory]
    [InlineData("/// Shared.\n", "", "")]
    [InlineData("", "$doc(\"Shared.\")\n", "")]
    [InlineData("/// Shared.\n", "", "implement SELF")]
    public void DocOfTheMixin_ReachesAGeneratedMember(string mixinDoc, string memberDoc, string block)
    {
        var member = block.Length == 0
            ? memberDoc + "let Extra: i32;"
            : block + " { func Extra() -> i32 { return 1; } }";
        var unit = Expand(mixinDoc + "mixin Documented for class\n{\n" + member
                          + "\n}\n\nclass Point includes Documented\n{\n}\n");

        Assert.Empty(unit.Messages);
        Declaration generated = block.Length == 0
            ? Assert.Single(Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>()).Children
                .OfType<VariableStatement>())
            : Assert.IsType<FunctionDefinition>(Assert.Single(
                Assert.Single(unit.Declarations.Children.OfType<ImplementationDeclaration>()).Members));
        Assert.Contains("Shared.", generated.DocCommentOrDefault?.Document.DocumentElement?.InnerXml ?? "");
    }

    [Fact]
    public void Quote_Splice_UnknownName_ReportsAnError()
    {
        var unit = Expand("""
            mixin Unknown for class
            {
                $splice($missing)
            }

            class Point includes Unknown
            {
            }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains(
            "Mixin 'Unknown' has no quoted fragment named 'missing' to splice."));
    }
}
