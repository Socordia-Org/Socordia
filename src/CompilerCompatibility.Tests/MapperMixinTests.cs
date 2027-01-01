using System.Collections;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// The `Mapper` mixin of Socordia.Base: every program is compiled against the real base library and then run.
public class MapperMixinTests
{
    private const string Header = """
        module Lib;

        import Socordia.Base.Mixins;
        import Socordia.Base.Attributes;
        import System.Collections.Generic;

        """;

    private const string PersonTypes = """
        public class Address includes Constructor
        {
            let City: string;
            let Street: string;
        }

        public class Person includes Constructor
        {
            let Name: string;
            let Address: Address;
            let Born: System.DateTime;
        }

        public class PersonDto includes Constructor
        {
            let FullName: string;
            let City: string;
            let Street: string;
            let Birthday: string;
            let Origin: string;
        }

        // The mappings are written in the opposite order of the fields of Address on purpose.
        @Map("Name", "FullName")
        @Map("Address.Street", "Street")
        @Map("Address.City", "City")
        @Map("Born", "Birthday", "FormatDate", "ParseDate")
        @Constant("Origin", "crm")
        public class PersonMapper includes Mapper<Person, PersonDto>
        {
            static func FormatDate(value: System.DateTime) -> string { return value.ToString("yyyy-MM-dd"); }
            static func ParseDate(value: string) -> System.DateTime { return System.DateTime::Parse(value); }
        }

        func main() { }
        """;

    private static readonly Lazy<Assembly> People = new(() => Compile(PersonTypes));

    private static string Write(string code)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"mapper_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "mapper-test.scs");
        File.WriteAllText(path, Header + code);
        return path;
    }

    private static Assembly Compile(string code) =>
        Assembly.LoadFrom(CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write(code)]));

    private static string Errors(string code) =>
        Assert.Throws<InvalidOperationException>(() => Compile(code)).Message;

    // The type of the test program; Socordia.Base has types of its own in the same assembly.
    private static Type TypeOf(Assembly assembly, string name) =>
        assembly.GetTypes().Single(type => type.Name == name && type.Namespace?.StartsWith("Socordia.Base") != true);

    private static object New(Assembly assembly, string name, params object?[] arguments) =>
        TypeOf(assembly, name).GetConstructors().Single(constructor => constructor.GetParameters().Length == arguments.Length)
            .Invoke(arguments);

    private static object? Get(object instance, string member) =>
        instance.GetType().GetField(member) is { } field
            ? field.GetValue(instance)
            : instance.GetType().GetProperty(member)!.GetValue(instance);

    private static object? Call(Assembly assembly, string mapper, string method, object? argument) =>
        TypeOf(assembly, mapper).GetMethod(method, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [argument]);

    [Fact]
    public void ToPersonDto_FlattensRenamesConvertsAndSetsConstants()
    {
        var assembly = People.Value;
        var address = New(assembly, "Address", "Berlin", "Elm");
        var person = New(assembly, "Person", "Ada", address, new DateTime(1815, 12, 10));

        var dto = Call(assembly, "PersonMapper", "ToPersonDto", person)!;

        Assert.Equal("Ada", Get(dto, "FullName"));
        Assert.Equal("Berlin", Get(dto, "City"));
        Assert.Equal("Elm", Get(dto, "Street"));
        Assert.Equal("1815-12-10", Get(dto, "Birthday"));
        Assert.Equal("crm", Get(dto, "Origin"));
    }

    [Fact]
    public void ToPerson_RebuildsTheNestedObjectInItsOwnFieldOrder()
    {
        var assembly = People.Value;
        var dto = New(assembly, "PersonDto", "Ada", "Berlin", "Elm", "1815-12-10", "crm");

        var person = Call(assembly, "PersonMapper", "ToPerson", dto)!;

        Assert.Equal("Ada", Get(person, "Name"));
        Assert.Equal("Berlin", Get(Get(person, "Address")!, "City"));
        Assert.Equal("Elm", Get(Get(person, "Address")!, "Street"));
        Assert.Equal(new DateTime(1815, 12, 10), Get(person, "Born"));
    }

    [Fact]
    public void NoneSourcesAndNoneObjectsOnAPathDoNotThrow()
    {
        var assembly = People.Value;
        var person = New(assembly, "Person", "Ada", null, new DateTime(2000, 1, 2));

        var dto = Call(assembly, "PersonMapper", "ToPersonDto", person)!;

        Assert.Null(Get(dto, "City"));
        Assert.Equal("Ada", Get(dto, "FullName"));
        Assert.Null(Call(assembly, "PersonMapper", "ToPersonDto", null));
        Assert.Null(Call(assembly, "PersonMapper", "ToPerson", null));
    }

    [Fact]
    public void Default_IsUsedForANoneLeafAndANoneObjectOnThePath()
    {
        var assembly = Compile("""
            public class Inner includes Constructor { let Text: string; let Number: i32; }
            public class Source includes Constructor { let Inner: Inner; }
            public class Target includes Constructor { let Text: string; let Number: i32; }

            @Map("Inner.Text", "Text")
            @Map("Inner.Number", "Number")
            @Default("Text", "unknown")
            @Default("Number", "-1")
            public class M includes Mapper<Source, Target>(forward) { }

            func main() { }
            """);

        var missing = Call(assembly, "M", "ToTarget", New(assembly, "Source", [null]))!;
        var emptyLeaf = Call(assembly, "M", "ToTarget",
            New(assembly, "Source", New(assembly, "Inner", null, 7)))!;

        Assert.Equal("unknown", Get(missing, "Text"));
        Assert.Equal(-1, Get(missing, "Number"));
        Assert.Equal("unknown", Get(emptyLeaf, "Text"));
        Assert.Equal(7, Get(emptyLeaf, "Number"));
    }

    [Fact]
    public void ConstantsAreWrittenAsValuesOfTheMemberType()
    {
        var assembly = Compile("""
            public enum Color { Red, Green }
            public class Source includes Constructor { let Id: i32; }
            public class Target
            {
                let mut Id: i32;
                let mut Flag: bool;
                let mut Big: i64;
                let mut Small: u8;
                let mut Ratio: f64;
                let mut Price: decimal;
                let mut Letter: char;
                let mut Color: Color;
                let mut Quote: string;
            }

            @Constant("Flag", "true")
            @Constant("Big", "5000000000")
            @Constant("Small", "200")
            @Constant("Ratio", "2")
            @Constant("Price", "12.50")
            @Constant("Letter", "x")
            @Constant("Color", "Green")
            @Constant("Quote", "say \"hi\"")
            public class M includes Mapper<Source, Target>(forward) { }

            func main() { }
            """);

        var target = Call(assembly, "M", "ToTarget", New(assembly, "Source", 3))!;

        Assert.Equal(3, Get(target, "Id"));
        Assert.Equal(true, Get(target, "Flag"));
        Assert.Equal(5000000000L, Get(target, "Big"));
        Assert.Equal((byte)200, Get(target, "Small"));
        Assert.Equal(2.0, Get(target, "Ratio"));
        Assert.Equal(12.50m, Get(target, "Price"));
        Assert.Equal('x', Get(target, "Letter"));
        Assert.Equal("Green", Get(target, "Color")!.ToString());
        Assert.Equal("say \"hi\"", Get(target, "Quote"));
    }

    [Fact]
    public void Ignore_And_IgnoreSource_LeaveMembersAtTheirDefault()
    {
        var assembly = Compile("""
            public class Source includes Constructor { let Name: string; let Secret: string; }
            public class Target { let mut Name: string; let mut Audit: string; let mut Secret: string; }

            @Ignore("Audit")
            @IgnoreSource("Secret")
            public class M includes Mapper<Source, Target> { }

            func main() { }
            """);

        var target = Call(assembly, "M", "ToTarget", New(assembly, "Source", "Ada", "pw"))!;
        var source = Call(assembly, "M", "ToSource", target)!;

        Assert.Null(Get(target, "Audit"));
        Assert.Equal("pw", Get(target, "Secret"));
        Assert.Equal("Ada", Get(source, "Name"));
        Assert.Null(Get(source, "Secret"));
    }

    [Fact]
    public void ThreeLevelPathsAreFlattenedAndRebuilt()
    {
        var assembly = Compile("""
            public class Geo includes Constructor { let Code: string; }
            public class Address includes Constructor { let Geo: Geo; let City: string; }
            public class Person includes Constructor { let Address: Address; }
            public class Dto includes Constructor { let Code: string; let City: string; }

            @Map("Address.Geo.Code", "Code")
            @Map("Address.City", "City")
            public class M includes Mapper<Person, Dto> { }

            func main() { }
            """);
        var dto = New(assembly, "Dto", "DE", "Berlin");

        var person = Call(assembly, "M", "ToPerson", dto)!;
        var again = Call(assembly, "M", "ToDto", person)!;

        Assert.Equal("DE", Get(Get(Get(person, "Address")!, "Geo")!, "Code"));
        Assert.Equal("DE", Get(again, "Code"));
        Assert.Equal("Berlin", Get(again, "City"));
    }

    [Fact]
    public void PathsInTheTargetBuildNestedTargetObjects()
    {
        var assembly = Compile("""
            public class Flat includes Constructor { let City: string; let Street: string; }
            public class Address { let mut City: string; let mut Street: string; }
            public class Person { let mut Address: Address; }

            @Map("City", "Address.City")
            @Map("Street", "Address.Street")
            public class M includes Mapper<Flat, Person>(forward) { }

            func main() { }
            """);

        var person = Call(assembly, "M", "ToPerson", New(assembly, "Flat", "Berlin", "Elm"))!;

        Assert.Equal("Berlin", Get(Get(person, "Address")!, "City"));
        Assert.Equal("Elm", Get(Get(person, "Address")!, "Street"));
    }

    [Fact]
    public void Uses_MapsNestedObjectsArraysAndLists()
    {
        var assembly = Compile("""
            public class Item includes Constructor { let Name: string; }
            public class ItemDto includes Constructor { let Name: string; }

            public class ItemMapper includes Mapper<Item, ItemDto> { }

            public class Order includes Constructor
            {
                let First: Item;
                let Items: Item[];
                let More: List<Item>;
                let Numbers: i32[];
            }

            public class OrderDto includes Constructor
            {
                let First: ItemDto;
                let Items: List<ItemDto>;
                let More: ItemDto[];
                let Numbers: i64[];
            }

            // Reading i64 back into i32 would lose information, so the way back leaves the numbers out.
            @Uses("ItemMapper")
            @IgnoreSource("Numbers")
            public class M includes Mapper<Order, OrderDto> { }

            func make() -> Order
            {
                let more = List<Item>::new();
                more.Add(Item::new("c"));
                let items: mut Item[] = Item[2];
                items[0] = Item::new("b");
                let numbers: mut i32[] = i32[2];
                numbers[0] = 4;
                numbers[1] = 5;
                return Order::new(Item::new("a"), items, more, numbers);
            }

            func forward() -> OrderDto { return M::ToOrderDto(make()); }
            func back() -> Order { return M::ToOrder(M::ToOrderDto(make())); }

            func main() { }
            """);
        var globals = CompilerRunner.ProgramGlobals(assembly);

        var dto = globals.GetMethod("forward")!.Invoke(null, null)!;
        var order = globals.GetMethod("back")!.Invoke(null, null)!;

        Assert.Equal("a", Get(Get(dto, "First")!, "Name"));
        var items = ((IEnumerable)Get(dto, "Items")!).Cast<object?>().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal("b", Get(items[0]!, "Name"));
        Assert.Null(items[1]);
        Assert.Equal("c", Get(((IEnumerable)Get(dto, "More")!).Cast<object>().Single(), "Name"));
        Assert.Equal([4L, 5L], ((IEnumerable)Get(dto, "Numbers")!).Cast<long>());

        Assert.Equal("a", Get(Get(order, "First")!, "Name"));
        Assert.Equal("c", Get(((IList)Get(order, "More")!)[0]!, "Name"));
        Assert.Equal("b", Get(((IEnumerable)Get(order, "Items")!).Cast<object?>().First()!, "Name"));
        Assert.True((bool)Get(Get(order, "Numbers")!, "IsDefault")!);
    }

    [Fact]
    public void MutableAndImmutableArraysAreCopiedAndMayBeUnset()
    {
        var assembly = Compile("""
            public class Source includes Constructor { let Fixed: i32[]; let Changing: mut string[]; }
            public class Target includes Constructor { let Fixed: mut i32[]; let Changing: string[]; }

            public class M includes Mapper<Source, Target>(forward) { }

            func copied() -> Target
            {
                let numbers: mut i32[] = i32[1];
                numbers[0] = 7;
                let names: mut string[] = string[1];
                names[0] = "a";
                return M::ToTarget(Source::new(numbers, names));
            }

            func unset() -> Target { return M::ToTarget(Source::new(default(i32[]), default(mut string[]))); }

            func main() { }
            """);
        var globals = CompilerRunner.ProgramGlobals(assembly);

        var copied = globals.GetMethod("copied")!.Invoke(null, null)!;
        var unset = globals.GetMethod("unset")!.Invoke(null, null)!;

        Assert.Equal([7], ((IEnumerable)Get(copied, "Fixed")!).Cast<int>());
        Assert.Equal(["a"], ((IEnumerable)Get(copied, "Changing")!).Cast<string>());
        Assert.Null(Get(unset, "Fixed"));
        Assert.True((bool)Get(Get(unset, "Changing")!, "IsDefault")!);
    }

    [Fact]
    public void ALossyConversionIsAnError()
    {
        var errors = Errors("""
            public class Source includes Constructor { let Value: i64; }
            public class Target includes Constructor { let Value: i32; }

            public class M includes Mapper<Source, Target>(forward) { }

            func main() { }
            """);

        Assert.Contains("Cannot map 'Value' from 'i64' to 'i32'", errors);
    }

    [Fact]
    public void StructsPropertiesAndBaseClassMembersAreMapped()
    {
        var assembly = Compile("""
            public class Entity { let mut Id: i32; }
            public class Source : Entity
            {
                let mut Name: string;
                prop Shout: string => self.Name;
            }
            public struct Target { let Id: i32; let Name: string; let Shout: string; }
            public class TargetHolder { prop Id: i32 { get; set; } let mut Name: string; let mut Shout: string; }

            public class ToStruct includes Mapper<Source, Holder>(forward) { }
            public class Holder includes Constructor { let Id: i32; let Name: string; let Shout: string; }
            public class ToProperties includes Mapper<Source, TargetHolder>(forward) { }

            func make() -> Source
            {
                let source = Source::new();
                source.Id = 9;
                source.Name = "Ada";
                return source;
            }

            func constructed() -> Holder { return ToStruct::ToHolder(make()); }
            func assigned() -> TargetHolder { return ToProperties::ToTargetHolder(make()); }

            func main() { }
            """);
        var globals = CompilerRunner.ProgramGlobals(assembly);

        foreach (var method in new[] { "constructed", "assigned" })
        {
            var target = globals.GetMethod(method)!.Invoke(null, null)!;

            Assert.Equal(9, Get(target, "Id"));
            Assert.Equal("Ada", Get(target, "Name"));
            Assert.Equal("Ada", Get(target, "Shout"));
        }
    }

    [Theory]
    [InlineData("forward", true, false)]
    [InlineData("reverse", false, true)]
    [InlineData("both", true, true)]
    public void Direction_ChoosesTheGeneratedMethods(string direction, bool hasToTarget, bool hasToSource)
    {
        var assembly = Compile($$"""
            public class Source includes Constructor { let Name: string; }
            public class Target includes Constructor { let Name: string; }

            public class M includes Mapper<Source, Target>({{direction}}) { }

            func main() { }
            """);
        var mapper = TypeOf(assembly, "M");

        Assert.Equal(hasToTarget, mapper.GetMethod("ToTarget") is not null);
        Assert.Equal(hasToSource, mapper.GetMethod("ToSource") is not null);
    }

    [Fact]
    public void AMethodOfTheMapperReplacesTheGeneratedOne()
    {
        var assembly = Compile("""
            public class Source includes Constructor { let Name: string; }
            public class Target includes Constructor { let Label: string; }

            public class M includes Mapper<Source, Target>
            {
                static func ToTarget(source: Source) -> Target { return Target::new("own " + source.Name); }
                static func ToSource(target: Target) -> Source { return Source::new(target.Label); }
            }

            func main() { }
            """);

        var target = Call(assembly, "M", "ToTarget", New(assembly, "Source", "x"))!;

        Assert.Equal("own x", Get(target, "Label"));
    }

    [Fact]
    public void AnIgnoredNestedPathIsLeftOut()
    {
        var assembly = Compile("""
            public class Flat includes Constructor { let City: string; }
            public class Address { let mut City: string; let mut Street: string; }
            public class Person { let mut Address: Address; }

            @Map("City", "Address.City")
            @Ignore("Address.Street")
            public class M includes Mapper<Flat, Person>(forward) { }

            func main() { }
            """);

        var person = Call(assembly, "M", "ToPerson", New(assembly, "Flat", "Berlin"))!;

        Assert.Equal("Berlin", Get(Get(person, "Address")!, "City"));
        Assert.Null(Get(Get(person, "Address")!, "Street"));
    }

    [Fact]
    public void AMapperUsesItselfForARecursiveType()
    {
        var assembly = Compile("""
            public class Node includes Constructor { let Name: string; let Next: Node; }
            public class NodeDto includes Constructor { let Name: string; let Next: NodeDto; }

            @Uses("M")
            public class M includes Mapper<Node, NodeDto> { }

            func make() -> NodeDto { return M::ToNodeDto(Node::new("a", Node::new("b", default(Node)))); }

            func main() { }
            """);

        var dto = CompilerRunner.ProgramGlobals(assembly).GetMethod("make")!.Invoke(null, null)!;

        Assert.Equal("b", Get(Get(dto, "Next")!, "Name"));
        Assert.Null(Get(Get(dto, "Next")!, "Next"));
    }

    // The types stand in a file that is read after the one of the mapper.
    [Fact]
    public void TheMappedTypesMayStandInAnotherFile()
    {
        var mapper = Write("""
            public class M includes Mapper<Source, Target> { }

            func main() { }
            """);
        var types = Write("""
            public class Source includes Constructor { let Name: string; }
            public class Target includes Constructor { let Name: string; }
            """);
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, mapper, types]));

        var target = Call(assembly, "M", "ToTarget", New(assembly, "Source", "Ada"))!;

        Assert.Equal("Ada", Get(target, "Name"));
    }

    [Fact]
    public void TypesOfAReferencedLibraryAreMapped()
    {
        var library = CompilerRunner.CompileWith(
            [.. CompilerRunner.BaseLibrarySources, Write("""
                public class Address includes Constructor { let City: string; }
                public class Person includes Constructor { let Name: string; let Address: Address; }
                """)],
            "--output-type", "Library", "--root-namespace", "Lib");
        var program = Path.Combine(Path.GetTempPath(), $"mapper_app_{Guid.NewGuid():N}.scs");
        File.WriteAllText(program, """
            module App;

            import Lib;
            import Socordia.Base.Mixins;
            import Socordia.Base.Attributes;

            public class Dto includes Constructor { let Name: string; let City: string; }

            @Map("Address.City", "City")
            public class M includes Mapper<Person, Dto> { }

            func run() -> string
            {
                let back = M::ToPerson(M::ToDto(Person::new("Ada", Address::new("Berlin"))));
                return back.Name + " " + back.Address.City;
            }

            func main() { }
            """);

        var output = CompilerRunner.Compile(program, library, "Lib", null);

        var globals = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(output));
        Assembly.LoadFrom(library);
        Assert.Equal("Ada Berlin", globals.GetMethod("run")!.Invoke(null, null));
    }

    [Fact]
    public void TypesOfTheSameNameGetToTargetAndToSource()
    {
        var assembly = Compile("""
            public class Person includes Constructor { let Name: string; let Nick: string; }

            @Map("Name", "Nick")
            @Map("Nick", "Name")
            public class M includes Mapper<Person, Person> { }

            func main() { }
            """);
        var person = New(assembly, "Person", "Ada", "Countess");

        var swapped = Call(assembly, "M", "ToTarget", person)!;

        Assert.Equal("Countess", Get(swapped, "Name"));
        Assert.Equal("Ada", Get(Call(assembly, "M", "ToSource", swapped)!, "Name"));
    }

    // The mapper stands before the types it maps, and their constructors come from a mixin that is not applied yet.
    [Fact]
    public void TheMapperMayStandBeforeTheMappedTypes()
    {
        var assembly = Compile("""
            public class M includes Mapper<Source, Target> { }

            public class Source includes Constructor { let Name: string; }
            public class Target includes Constructor(use: fields) { let Name: string; }

            func main() { }
            """);

        var target = Call(assembly, "M", "ToTarget", New(assembly, "Source", "Ada"))!;

        Assert.Equal("Ada", Get(target, "Name"));
    }

    [Theory]
    [InlineData("""@Map("Nmae", "Name")""", "Path 'Nmae' does not exist: 'Source' has no public member 'Nmae'")]
    [InlineData("""@Map("Name", "Name.Missing")""", "Path 'Name.Missing' does not exist")]
    [InlineData("""@Ignore("Nope")""", "Path 'Nope' does not exist")]
    [InlineData("""@IgnoreSource("Nope")""", "Path 'Nope' does not exist")]
    [InlineData("""@Constant("Count", "many")""", "'many' is no value of type 'i32' for 'Count'")]
    [InlineData("""@Map("Name", "Name", "Missing")""", "has no static method 'Missing' with one parameter")]
    [InlineData("""@Map("Name", "Name", "Wrong", "Wrong")""", "Converter 'Wrong' takes 'i32' and returns 'i32'")]
    [InlineData("""@Map("Name", "Name", "Same")""", "has a converter but no reverse converter")]
    [InlineData("""@Map("Name", "Name")  @Map("Other", "Name")""", "'Name' is the target of more than one mapping")]
    [InlineData("""@Map("Name", "Name")  @Map("Name", "Copy")""", "is mapped to several target paths")]
    [InlineData("""@Constant("Name", "a")  @Map("Name", "Name")""", "has both a mapping and a constant")]
    [InlineData("""@Uses("Nobody")  @Map("Count", "Name")""", "'Nobody' named by @Uses is no mapper")]
    public void WrongConfigurationIsReported(string attributes, string message)
    {
        var errors = Errors($$"""
            public class Source includes Constructor { let Name: string; let Other: string; let Count: i32; }
            public class Target { let mut Name: string; let mut Copy: string; let mut Other: string; let mut Count: i32; }

            {{attributes}}
            public class M includes Mapper<Source, Target>
            {
                static func Same(value: string) -> string { return value; }
                static func Wrong(value: i32) -> i32 { return value; }
            }

            func main() { }
            """);

        Assert.Contains(message, errors);
    }

    [Fact]
    public void UnmappedMembersAreReportedInBothDirections()
    {
        var errors = Errors("""
            public class Source includes Constructor { let Name: string; let Secret: string; }
            public class Target includes Constructor { let Name: string; let Extra: string; }

            public class M includes Mapper<Source, Target> { }

            func main() { }
            """);

        Assert.Contains("Target member 'Extra' has no source", errors);
        Assert.Contains("Source member 'Secret' has no target", errors);
    }

    [Fact]
    public void AnUnknownDirectionAndAnImmutableMemberWithoutConstructorAreReported()
    {
        var errors = Errors("""
            public class Source includes Constructor { let Name: string; }
            public class Target { let Name: string; }

            public class M includes Mapper<Source, Target>(sideways) { }

            func main() { }
            """);

        Assert.Contains("The direction of a mapper is both, forward or reverse, not 'sideways'", errors);
        Assert.Contains("'Name' cannot be set", errors);
    }
}
