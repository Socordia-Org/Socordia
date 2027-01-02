using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins;
using Xunit;

namespace CompilerCompatibility.Tests;

// Parameterized quotes: the general features behind a scripted mixin, independent of any mixin of the base library.
public class MixinScriptTests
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

    private static List<string> FieldsOf(CompilationUnit unit, string type) =>
        unit.Declarations.Children.OfType<ClassDeclaration>()
            .Where(declaration => declaration.Name == type)
            .SelectMany(declaration => declaration.Children.OfType<VariableStatement>())
            .Select(field => field.Name)
            .ToList();

    [Fact]
    public void InterfaceMethodsAndEvents_AreVisibleToMixinScripts()
    {
        var unit = Expand("""
            delegate Changed(value: i32) -> none;

            interface IRepository
            {
                func Find(id: i32) -> i32;
                event Changed: Changed;
            }

            mixin Snapshot for class
            {
                $let reflect = $quote()
                {
                    $for m in methods("IRepository")
                    {
                        let MethodFound: i32 = 1;
                    }

                    $for e in events("IRepository")
                    {
                        let EventFound: i32 = 1;
                    }
                };

                implement SELF
                {
                    $splice(reflect)
                }
            }

            class Store includes Snapshot { }
            """);

        Assert.Empty(unit.Messages);
        var store = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>(),
            declaration => declaration.Name == "Store");
        Assert.Contains(store.Children.OfType<VariableStatement>(), field => field.Name == "MethodFound");
        Assert.Contains(store.Children.OfType<VariableStatement>(), field => field.Name == "EventFound");
    }

    [Fact]
    public void InterfaceMethods_GenerateFunctionsFromQuotedLoops()
    {
        var unit = Expand("""
            interface IRepository
            {
                func Count() -> i32;
            }

            mixin Forward for class
            {
                $let forwarding = $quote()
                {
                    $for m in methods("IRepository")
                    {
                        $let methodName = m.name;
                        $let returnType = m.returnType;
                        $if count(m.parameters) == 0
                        {
                            func $(methodName)() -> $(returnType) { return default($(returnType)); }
                        }
                    }
                };

                implement SELF { $splice(forwarding) }
            }

            class Store includes Forward { }
            """);

        Assert.Empty(unit.Messages);
        Assert.Contains(unit.Declarations.ThisAndDescendents.OfType<FunctionDefinition>(), function =>
            function.Parent is not InterfaceDeclaration && function.Signature.Name.Name == "Count");
    }

    [Fact]
    public void InterfaceEvents_AreExpandedAsHostEvents()
    {
        var unit = Expand("""
            delegate Changed(value: i32) -> none;

            interface IRepository
            {
                event Changed: Changed;
            }

            mixin Notify for class
            {
                $let forwarding = $quote()
                {
                    $for e in events("IRepository")
                    {
                        $let eventName = e.name;
                        $let handlerType = e.handlerType;
                        event $eventName: $handlerType;
                    }
                };

                implement SELF
                {
                    $splice(forwarding)
                }
            }

            class Store includes Notify { }
            """);

        Assert.Empty(unit.Messages);
        var events = unit.Declarations.ThisAndDescendents.OfType<EventDeclaration>().ToList();
        Assert.Equal(2, events.Count);
        Assert.All(events, @event =>
        {
            Assert.Equal("Changed", @event.Name);
            Assert.Equal("Changed", @event.HandlerType.ToString());
        });
    }

    [Fact]
    public void AQuoteSplicesItselfWithArgumentsOverTheMembersOfOtherTypes()
    {
        var unit = Expand("""
            mixin Paths<TRoot> for class
            {
                $let walk = $quote(type: type, prefix: string) {
                    $for m in members(type) {
                        $if isKnownType(m.type) { $splice(walk, m.type, prefix + m.name + "_"); }
                        $else { let $(prefix + m.name): i32; }
                    }
                };

                implement SELF { $splice(walk, TRoot, "p_") }
            }

            class Leaf { let X: i32; let Y: i32; }
            class Root { let A: Leaf; let B: i32; }
            class Holder includes Paths<Root> { }
            """);

        Assert.Empty(unit.Messages);
        Assert.Equal(["p_A_X", "p_A_Y", "p_B"], FieldsOf(unit, "Holder"));
    }

    [Fact]
    public void AnEndlessSpliceIsReported()
    {
        var unit = Expand("""
            mixin Loops for class
            {
                $let again = $quote(n: string) { $splice(again, n); };

                implement SELF { $splice(again, "x") }
            }

            class Holder includes Loops { }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains("splices itself more than 64 times"));
    }

    [Fact]
    public void AnErrorPointsAtTheAttributeItNames()
    {
        var unit = Expand("""
            mixin Checks for class
            {
                $let check = $quote() {
                    $for a in attributes("Check") { $error("bad " + argument(a, 0), at: a); }
                };

                implement SELF { $splice(check) }
            }

            @Check("one")
            class Holder includes Checks { }
            """);

        var message = Assert.Single(unit.Messages);
        Assert.Equal("bad one", message.Text);
        Assert.Equal(10, message.Range!.StartLineNumber);
    }

    [Theory]
    [InlineData("$splice()", "needs the name of a quoted fragment")]
    [InlineData("$splice(nothing)", "no quoted fragment named 'nothing'")]
    [InlineData("$splice(part, 1)", "takes 0 argument(s), but 1 were given")]
    public void AWrongSpliceIsReported(string splice, string expected)
    {
        var unit = Expand($$"""
            mixin Wrong for class
            {
                $let part = $quote() { };

                implement SELF { {{splice}} }
            }

            class Holder includes Wrong { }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains(expected));
    }

    [Fact]
    public void AMistakeInAScriptIsReportedAndDoesNotThrow()
    {
        var unit = Expand("""
            mixin Wrong for class
            {
                $let part = $quote() { $nobody(1) };

                implement SELF { $splice(part) }
            }

            class Holder includes Wrong { }
            """);

        Assert.Contains(unit.Messages, message => message.Text.Contains("Unknown compile-time function 'nobody'"));
    }
}
