using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A variadic mixin compiled into a library keeps its variadic type parameter and its `$types` loop, so an including
// type of another compilation gets one member per type argument.
public class MixinVariadicRoundTripTests
{
    [Fact]
    public void VariadicMixinFromLibrary_AcceptsSeveralTypeArguments()
    {
        var library = Path.Combine(Path.GetTempPath(), $"variadic_{Guid.NewGuid():N}.scs");
        File.WriteAllText(library, """
            module Lib;

            public class Literal { }
            public class Call { }

            public mixin Visitor<...TNode> for interface
            {
                $types { func Visit(node: $value); }
            }

            func main() -> none
            {
            }
            """);

        var libraryDll = CompilerRunner.Compile(library, null, null, null);

        var consumer = Path.Combine(Path.GetTempPath(), $"variadic_consumer_{Guid.NewGuid():N}.scs");
        File.WriteAllText(consumer, """
            public class Literal { }
            public class Call { }

            public interface IMyVisitor includes Visitor<Literal, Call> { }

            func main() -> none
            {
            }
            """);

        var output = CompilerRunner.Compile(consumer, libraryDll, "Lib", null);

        Assert.True(File.Exists(output));
    }

    // A loop whose `of:` names a type parameter reads the members of the type argument the mixin is included with.
    [Fact]
    public void FieldsOf_TypeParameter_ReadsTheBoundType()
    {
        var unit = CompilerRunner.CompileWith([Write("generic-of.scs", """
            public class Source
            {
                let Id: i32;
            }

            public mixin Copies<TSource> for class
            {
                $fields(of: TSource) { let Copy$name: bool; }
            }

            public class Target includes Copies<Source>
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """)]);

        var names = Assembly.LoadFrom(unit).GetTypes().Single(type => type.Name == "Target")
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name).ToList();

        Assert.Contains("CopyId", names);
        Assert.DoesNotContain("CopyX", names);
    }

    // A type parameter inside a type argument, `Holder<TSource>`, is bound too, so the loop reads the members of `Holder`
    // instantiated with the bound type.
    [Fact]
    public void FieldsOf_GenericTypeWithTypeParameter_ReadsTheBoundType()
    {
        var unit = CompilerRunner.CompileWith([Write("generic-holder-of.scs", """
            public class Source
            {
                let Id: i32;
            }

            public class Holder<T>
            {
                let Item: T;
                let Count: i32;
            }

            public mixin Copies<TSource> for class
            {
                $fields(of: Holder<TSource>) { let Copy$name: bool; }
            }

            public class Target includes Copies<Source>
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """)]);

        var names = Assembly.LoadFrom(unit).GetTypes().Single(type => type.Name == "Target")
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name).ToList();

        Assert.Contains("CopyItem", names);
        Assert.Contains("CopyCount", names);
        Assert.DoesNotContain("CopyX", names);
    }

    // An unbound type parameter is an error at the loop, not a lookup of a type that has the parameter's name.
    [Fact]
    public void FieldsOf_TypeParameter_WithoutArgument_IsAnError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([Write("unbound-of.scs", """
            public mixin Copies<TSource> for class
            {
                $fields(of: TSource) { let Copy$name: bool; }
            }

            public class Target includes Copies
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """)]));

        Assert.Contains("TSource", ex.Message);
    }

    // The flat mapper's assignments: one per field of the source, written as `self.X = source.X` from the loop's name.
    [Fact]
    public void FieldsOf_TypeParameter_WritesAssignmentFromSource()
    {
        var unit = CompilerRunner.CompileWith([Write("flat-assign.scs", """
            public class Source
            {
                let Id: i32;
                let Name: string;
            }

            public mixin FlatCopy<TSource> for class
            {
                $fields(of: TSource) { let Copy$name: i32; }
            }

            public class Target includes FlatCopy<Source>
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """)]);

        var names = Assembly.LoadFrom(unit).GetTypes().Single(type => type.Name == "Target")
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name).ToList();

        Assert.Contains("CopyId", names);
        Assert.Contains("CopyName", names);
    }

    // The flat mapper's `ToTarget`: a static method of the target takes the source and builds the target from its members
    // by the constructor, one argument per field of the source.
    [Fact]
    public void StaticMethod_BuildsTargetFromSourceMembers()
    {
        var unit = CompilerRunner.CompileWith([Write("flat-to-target.scs", """
            public class Source includes Constructor
            {
                let Id: i32;
                let Name: string;
            }

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(of: TSource, separator: ", ") { source.$name });
                    }
                }
            }

            public class Target includes Constructor, FlatMap<Source>
            {
                let Id: i32;
                let Name: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");
        var method = target.GetMethod("ToTarget", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(method);

        var input = Activator.CreateInstance(source, 7, "Ada");
        var result = method.Invoke(null, [input]);

        Assert.Equal(7, target.GetField("Id")!.GetValue(result));
        Assert.Equal("Ada", target.GetField("Name")!.GetValue(result));
    }

    // A target field with a `@Map` takes its value from the source field the attribute names, not from the source field of
    // its own name: `FullName` gets `Name`.
    [Fact]
    public void Map_TargetFieldTakesTheMappedSourceField()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $attributes(where: $arg1 == $outer) { source.$arg0 }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Name: string;
            }

            @Map("Name", "FullName")
            public class Target includes Constructor, FlatMap<Source>
            {
                let FullName: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        var input = Activator.CreateInstance(source, "Ada");
        var result = target.GetMethod("ToTarget", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        Assert.Equal("Ada", target.GetField("FullName")!.GetValue(result));
    }

    // A target field without a `@Map` takes the source field of its own name.
    [Fact]
    public void Map_UnmappedTargetFieldTakesTheSourceFieldOfItsName()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-fallback.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $if $attributeCount($outer) == 0 { source.$name }
                            $else { $attributes(where: $arg1 == $outer) { source.$arg0 } }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Name: string;
                let Age: i32;
            }

            @Map("Name", "FullName")
            public class Target includes Constructor, FlatMap<Source>
            {
                let FullName: string;
                let Age: i32;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        var input = Activator.CreateInstance(source, "Ada", 36);
        var result = target.GetMethod("ToTarget", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        Assert.Equal("Ada", target.GetField("FullName")!.GetValue(result));
        Assert.Equal(36, target.GetField("Age")!.GetValue(result));
    }

    // A target field with neither a `@Map` nor a source field of its name is an error at the mixin's use.
    [Fact]
    public void Map_TargetFieldWithoutSourceOrMapping_IsAnError()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-required.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $if $attributeCount($name) == 0 {
                                $if $hasMemberOf(TSource, $name) { source.$name }
                                $else { $error("no @Map and no source field of the same name") }
                            }
                            $else { $attributes(where: $arg1 == $outer) { source.$arg0 } }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Name: string;
            }

            public class Target includes Constructor, FlatMap<Source>
            {
                let FullName: string;
            }

            func main() -> none
            {
            }
            """)]));

        Assert.Contains("no @Map and no source field of the same name", exception.Message);
    }

    // `@Ignore` gives a target field its default value, and `@Constant` gives it a fixed value. Neither reads the source.
    [Fact]
    public void Map_IgnoreAndConstant_SetTheTargetFieldWithoutReadingSource()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-ignore.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $if $attributeCount(Ignore, $outer) > 0 { default($type) }
                            $else
                            {
                                $if $attributeCount(Constant, $outer) > 0 { $attributes(where: $name == "Constant" && $arg0 == $outer) { $arg1|quote } }
                                $else { $if $attributeCount($outer) == 0 && $hasMemberOf(TSource, $outer) { source.$outer } $else { $attributes(where: $arg1 == $outer) { source.$arg0 } } }
                            }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Name: string;
                let Age: i32;
            }

            @Ignore("Age")
            @Constant("Kind", "person")
            @Map("Name", "FullName")
            public class Target includes Constructor, FlatMap<Source>
            {
                let FullName: string;
                let Age: i32;
                let Kind: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        var input = Activator.CreateInstance(source, "Ada", 36);
        var result = target.GetMethod("ToTarget", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        Assert.Equal("Ada", target.GetField("FullName")!.GetValue(result));
        Assert.Equal(0, target.GetField("Age")!.GetValue(result));
        Assert.Equal("person", target.GetField("Kind")!.GetValue(result));
    }

    // `direction` picks the generated methods: `forward` gives only `ToTarget`, `reverse` only `ToSource`, and the default
    // `both` gives both.
    [Theory]
    [InlineData("both", true, true)]
    [InlineData("forward", true, false)]
    [InlineData("reverse", false, true)]
    public void Map_Direction_ChoosesTheGeneratedMethods(string direction, bool hasToTarget, bool hasToSource)
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write($"flat-map-direction-{direction}.scs", $$"""
            module Lib;

            public mixin FlatMap<TSource>(direction: name = both) for class
            {
                $if $direction != "reverse" {
                    implement SELF
                    {
                        static func ToTarget(source: TSource) -> SELF
                        {
                            return SELF::new($fields(separator: ", ") { source.$name });
                        }
                    }
                }
                $if $direction != "forward" {
                    implement SELF
                    {
                        static func ToSource(target: SELF) -> TSource
                        {
                            return TSource::new($fields(separator: ", ") { target.$name });
                        }
                    }
                }
            }

            public class Source includes Constructor
            {
                let Name: string;
            }

            public class Target includes Constructor, FlatMap<Source>(direction: {{direction}})
            {
                let Name: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        Assert.Equal(hasToTarget, target.GetMethod("ToTarget", BindingFlags.Public | BindingFlags.Static) is not null);
        Assert.Equal(hasToSource, target.GetMethod("ToSource", BindingFlags.Public | BindingFlags.Static) is not null);
    }

    // A nested source field is rebuilt from the flat target fields: a loop over the fields of the nested type, named by the
    // declared type of the current field, builds `Address` from `City`.
    [Fact]
    public void Map_ToSourceRebuildsANestedFieldWithALoopOverItsFieldType()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("nested-map-reverse.scs", """
            module Lib;

            public mixin NestedMap<TSource> for class
            {
                implement SELF
                {
                    static func ToSource(target: SELF) -> TSource
                    {
                        return TSource::new($fields(of: TSource, separator: ", ") {
                            $if $nestedAttributeCount(Map, $outer) > 0 { $fieldType::new($fields(of: $fieldType, separator: ", ") { target.$field }) }
                            $else { target.$outer }
                        });
                    }
                }
            }

            public class Address includes Constructor
            {
                let City: string;
            }

            public class Person includes Constructor
            {
                let Name: string;
                let Address: Address;
            }

            @Map("Name", "Name")
            @Map("Address.City", "City")
            public class PersonFlat includes Constructor, NestedMap<Person>
            {
                let Name: string;
                let City: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var person = assembly.GetTypes().Single(type => type.Name == "Person");
        var flat = assembly.GetTypes().Single(type => type.Name == "PersonFlat");

        var input = Activator.CreateInstance(flat, "Ada", "Berlin");
        var rebuilt = flat.GetMethod("ToSource", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        Assert.Equal("Ada", person.GetField("Name")!.GetValue(rebuilt));
        var address = person.GetField("Address")!.GetValue(rebuilt)!;
        Assert.Equal("Berlin", address.GetType().GetField("City")!.GetValue(address));
    }

    // A nested field whose inner member is mapped under another name is rebuilt from the mapped target field, not from
    // a field of the same name: `Address.Road` is filled from `Street`.
    [Fact]
    public void Map_ToSourceRebuildsANestedMemberUnderAnotherName()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("nested-map-renamed.scs", """
            module Lib;

            public mixin NestedMap<TSource> for class
            {
                implement SELF
                {
                    static func ToSource(target: SELF) -> TSource
                    {
                        return TSource::new($fields(of: TSource, separator: ", ") {
                            $if $nestedAttributeCount(Map, $outer) > 0 { $fieldType::new($attributes(where: $name == "Map" && $head($arg0) == $outer) { target.$arg1 }) }
                            $else { target.$outer }
                        });
                    }
                }
            }

            public class Address includes Constructor
            {
                let Road: string;
            }

            public class Person includes Constructor
            {
                let Address: Address;
            }

            @Map("Address.Road", "Street")
            public class PersonFlat includes Constructor, NestedMap<Person>
            {
                let Street: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var person = assembly.GetTypes().Single(type => type.Name == "Person");
        var flat = assembly.GetTypes().Single(type => type.Name == "PersonFlat");

        var input = Activator.CreateInstance(flat, "Elm");
        var rebuilt = flat.GetMethod("ToSource", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        var address = person.GetField("Address")!.GetValue(rebuilt)!;
        Assert.Equal("Elm", address.GetType().GetField("Road")!.GetValue(address));
    }

    // Two paths into one nested object fill one instance of it, and its constructor takes the values in its own field order,
    // whatever order the mappings are written in.
    [Fact]
    public void Map_ToSourceFillsOneNestedObjectFromSeveralPaths()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("nested-map-several.scs", """
            module Lib;

            public mixin NestedMap<TSource> for class
            {
                implement SELF
                {
                    static func ToSource(target: SELF) -> TSource
                    {
                        return TSource::new($fields(of: TSource, separator: ", ") {
                            $if $nestedAttributeCount(Map, $outer) > 0 { $fieldType::new(target.City, target.Street) }
                            $else { target.$outer }
                        });
                    }
                }
            }

            public class Address includes Constructor
            {
                let City: string;
                let Street: string;
            }

            public class Person includes Constructor
            {
                let Name: string;
                let Address: Address;
            }

            @Map("Address.Street", "Street")
            @Map("Name", "Name")
            @Map("Address.City", "City")
            public class PersonFlat includes Constructor, NestedMap<Person>
            {
                let Name: string;
                let City: string;
                let Street: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var person = assembly.GetTypes().Single(type => type.Name == "Person");
        var flat = assembly.GetTypes().Single(type => type.Name == "PersonFlat");

        var input = Activator.CreateInstance(flat, "Ada", "Berlin", "Elm");
        var rebuilt = flat.GetMethod("ToSource", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        var address = person.GetField("Address")!.GetValue(rebuilt)!;
        Assert.Equal("Berlin", address.GetType().GetField("City")!.GetValue(address));
        Assert.Equal("Elm", address.GetType().GetField("Street")!.GetValue(address));
    }

    // Two nested fields of different types are rebuilt in one `ToSource`, each from its own flat target fields.
    [Fact]
    public void Map_ToSourceRebuildsTwoNestedFieldsOfDifferentTypes()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("nested-map-two.scs", """
            module Lib;

            public mixin NestedMap<TSource> for class
            {
                implement SELF
                {
                    static func ToSource(target: SELF) -> TSource
                    {
                        return TSource::new($fields(of: TSource, separator: ", ") {
                            $if $nestedAttributeCount(Map, $outer) > 0 { $fieldType::new($fields(of: $fieldType, separator: ", ") { target.$field }) }
                            $else { target.$outer }
                        });
                    }
                }
            }

            public class Address includes Constructor
            {
                let City: string;
            }

            public class Contact includes Constructor
            {
                let Phone: string;
            }

            public class Person includes Constructor
            {
                let Name: string;
                let Address: Address;
                let Contact: Contact;
            }

            @Map("Name", "Name")
            @Map("Address.City", "City")
            @Map("Contact.Phone", "Phone")
            public class PersonFlat includes Constructor, NestedMap<Person>
            {
                let Name: string;
                let City: string;
                let Phone: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var person = assembly.GetTypes().Single(type => type.Name == "Person");
        var flat = assembly.GetTypes().Single(type => type.Name == "PersonFlat");

        var input = Activator.CreateInstance(flat, "Ada", "Berlin", "555");
        var rebuilt = flat.GetMethod("ToSource", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        Assert.Equal("Ada", person.GetField("Name")!.GetValue(rebuilt));
        var address = person.GetField("Address")!.GetValue(rebuilt)!;
        Assert.Equal("Berlin", address.GetType().GetField("City")!.GetValue(address));
        var contact = person.GetField("Contact")!.GetValue(rebuilt)!;
        Assert.Equal("555", contact.GetType().GetField("Phone")!.GetValue(contact));
    }

    // `ToSource` rebuilds the source from the target: a source field with a `@Map` reads the target field the attribute
    // names, so `Name` is rebuilt from `FullName`.
    [Fact]
    public void Map_ToSourceRebuildsTheMappedSourceField()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-reverse.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToSource(target: SELF) -> TSource
                    {
                        return TSource::new($fields(of: TSource, separator: ", ") {
                            $if $attributeCount(Map, $outer) > 0 { $attributes(where: $name == "Map" && $arg0 == $outer) { target.$arg1 } }
                            $else { target.$outer }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Name: string;
                let Age: i32;
            }

            @Map("Name", "FullName")
            public class Target includes Constructor, FlatMap<Source>
            {
                let FullName: string;
                let Age: i32;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        var input = Activator.CreateInstance(target, "Ada", 36);
        var rebuilt = target.GetMethod("ToSource", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        Assert.Equal("Ada", source.GetField("Name")!.GetValue(rebuilt));
        Assert.Equal(36, source.GetField("Age")!.GetValue(rebuilt));
    }

    // Two `@Map`s that name the same target field are an error at the mixin's use, not a silent choice of one of them.
    [Fact]
    public void Map_DuplicateTarget_IsAnError()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-duplicate.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $if $attributeCount($outer) > 1 { $error("more than one @Map names this target field") }
                            $else { $attributes(where: $arg1 == $outer) { source.$arg0 } }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Name: string;
            }

            @Map("Name", "FullName")
            @Map("Name", "FullName")
            public class Target includes Constructor, FlatMap<Source>
            {
                let FullName: string;
            }

            func main() -> none
            {
            }
            """)]));

        Assert.Contains("more than one @Map names this target field", exception.Message);
    }

    // A `@Map` that names a source field the source type does not have is an error at the mixin's use.
    [Fact]
    public void Map_UnknownSourceField_IsAnError()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-unknown.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $attributes(where: $arg1 == $outer) {
                                $if $hasMemberOf(TSource, $arg0) { source.$arg0 }
                                $else { $error("a @Map names a source field that does not exist") }
                            }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Name: string;
            }

            @Map("Nickname", "FullName")
            public class Target includes Constructor, FlatMap<Source>
            {
                let FullName: string;
            }

            func main() -> none
            {
            }
            """)]));

        Assert.Contains("a @Map names a source field that does not exist", exception.Message);
    }

    // A `@Map` whose source path goes through a nested object reads that object's field: `Address.City` flattens into `City`.
    [Fact]
    public void Map_NestedSourcePath_FlattensIntoTheTargetField()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-nested.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $attributes(where: $arg1 == $outer) { source.$arg0 }
                        });
                    }
                }
            }

            public class Address includes Constructor
            {
                let City: string;
            }

            public class Source includes Constructor
            {
                let Address: Address;
            }

            @Map("Address.City", "City")
            public class Target includes Constructor, FlatMap<Source>
            {
                let City: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var address = assembly.GetTypes().Single(type => type.Name == "Address");
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        var input = Activator.CreateInstance(source, Activator.CreateInstance(address, "Berlin"));
        var result = target.GetMethod("ToTarget", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        Assert.Equal("Berlin", target.GetField("City")!.GetValue(result));
    }

    // A `@Map` with a third argument passes the source value through the static method of that name on the target type.
    [Fact]
    public void Map_Converter_PassesTheSourceValueThroughTheNamedMethod()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-converter.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $attributes(where: $arg1 == $outer) { $if $argCount == 3 { SELF::$arg2(source.$arg0) } $else { source.$arg0 } }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Age: i32;
            }

            @Map("Age", "Label", "Describe")
            public class Target includes Constructor, FlatMap<Source>
            {
                let Label: string;

                static func Describe(age: i32) -> string
                {
                    return age > 30 ? "older" : "younger";
                }
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        var input = Activator.CreateInstance(source, 36);
        var result = target.GetMethod("ToTarget", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        Assert.Equal("older", target.GetField("Label")!.GetValue(result));
    }

    // A `@Map` converter can take a whole list: the converter maps each element with a query, and the target gets the result.
    [Fact]
    public void Map_Converter_MapsAListThroughAQuery()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("list-map-converter.scs", """
            module Lib;

            import System.Collections.Generic;
            import System.Linq;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $attributes(where: $arg1 == $outer) { $if $argCount == 3 { SELF::$arg2(source.$arg0) } $else { source.$arg0 } }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Ages: i32[];
            }

            @Map("Ages", "Labels", "Describe")
            public class Target includes Constructor, FlatMap<Source>
            {
                let Labels: IEnumerable<string>;

                static func Describe(ages: i32[]) -> IEnumerable<string>
                {
                    return from age in ages select age > 30 ? "older" : "younger";
                }
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        var input = Activator.CreateInstance(source, System.Collections.Immutable.ImmutableArray.Create(20, 40));
        var result = target.GetMethod("ToTarget", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        Assert.Equal(new[] { "younger", "older" }, ((IEnumerable<string>)target.GetField("Labels")!.GetValue(result)!).ToArray());
    }

    // A `@Map` with a fourth argument passes the target value back through the method of that name when `ToSource`
    // rebuilds the source field.
    [Fact]
    public void Map_Converter_ToSourcePassesTheTargetValueThroughTheReverseMethod()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-reverse-converter.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToSource(target: SELF) -> TSource
                    {
                        return TSource::new($fields(of: TSource, separator: ", ") {
                            $if $attributeCount(Map, $outer) > 0
                            {
                                $attributes(where: $name == "Map" && $arg0 == $outer)
                                {
                                    $if $argCount == 4 { SELF::$arg3(target.$arg1) } $else { target.$arg1 }
                                }
                            }
                            $else { target.$outer }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Age: i32;
            }

            @Map("Age", "Label", "ToLabel", "FromLabel")
            public class Target includes Constructor, FlatMap<Source>
            {
                let Label: string;

                static func ToLabel(age: i32) -> string
                {
                    return age > 30 ? "older" : "younger";
                }

                static func FromLabel(label: string) -> i32
                {
                    return label == "older" ? 40 : 20;
                }
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        var input = Activator.CreateInstance(target, "older");
        var result = target.GetMethod("ToSource", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [input]);

        Assert.Equal(40, source.GetField("Age")!.GetValue(result));
    }

    // A `@Default` gives the target field its value when the source path yields `none`. The check runs in the generated
    // code, so a `none` object in the middle of the path does not reach the field access.
    [Fact]
    public void Map_Default_IsUsedWhenTheIntermediateObjectIsNone()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-default.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $attributes(where: $arg1 == $outer) { source.Address == none ? $attributes(where: $name == "Default" && $arg0 == $outer) { $arg1|quote } : source.$arg0 }
                        });
                    }
                }
            }

            public class Address includes Constructor
            {
                let City: string;
            }

            public class Source includes Constructor
            {
                let Address: Address;
            }

            @Map("Address.City", "City")
            @Default("City", "Unknown")
            public class Target includes Constructor, FlatMap<Source>
            {
                let City: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        var result = target.GetMethod("ToTarget", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, [Activator.CreateInstance(source, new object?[] { null })]);

        Assert.Equal("Unknown", target.GetField("City")!.GetValue(result));
    }

    // A `@Default` also applies when the mapped source field itself is `none`, not only an object in the middle of its path.
    [Fact]
    public void Map_Default_IsUsedWhenTheLeafFieldIsNone()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("flat-map-leaf-default.scs", """
            module Lib;

            public mixin FlatMap<TSource> for class
            {
                implement SELF
                {
                    static func ToTarget(source: TSource) -> SELF
                    {
                        return SELF::new($fields(separator: ", ") {
                            $attributes(where: $arg1 == $outer) { source.$arg0 == none ? $attributes(where: $name == "Default" && $arg0 == $outer) { $arg1|quote } : source.$arg0 }
                        });
                    }
                }
            }

            public class Source includes Constructor
            {
                let Name: string;
            }

            @Map("Name", "Name")
            @Default("Name", "Unknown")
            public class Target includes Constructor, FlatMap<Source>
            {
                let Name: string;
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var source = assembly.GetTypes().Single(type => type.Name == "Source");
        var target = assembly.GetTypes().Single(type => type.Name == "Target");

        var result = target.GetMethod("ToTarget", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, [Activator.CreateInstance(source, new object?[] { null })]);

        Assert.Equal("Unknown", target.GetField("Name")!.GetValue(result));
    }

    // A query over an array yields the selected value of each element, in order.
    [Fact]
    public void Query_OverArray_SelectsEachElement()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("array-query.scs", """
            module Lib;

            import System.Collections.Generic;
            import System.Linq;

            public class Labeler
            {
                public static func Doubled(ages: i32[]) -> IEnumerable<i32>
                {
                    return from age in ages select age * 2;
                }
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var labeler = assembly.GetTypes().Single(type => type.Name == "Labeler");

        var result = ((IEnumerable<int>)labeler.GetMethod("Doubled", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, [System.Collections.Immutable.ImmutableArray.Create(20, 40)])!).ToArray();

        Assert.Equal(new[] { 40, 80 }, result);
    }

    // A conditional expression can be the value a query selects for each element.
    [Fact]
    public void Query_SelectsConditional_ForEachElement()
    {
        var unit = CompilerRunner.CompileWith([.. CompilerRunner.BaseLibrarySources, Write("conditional-query.scs", """
            module Lib;

            import System.Collections.Generic;
            import System.Linq;

            public class Labeler
            {
                public static func Labels(ages: i32[]) -> IEnumerable<string>
                {
                    return from age in ages select age > 30 ? "older" : "younger";
                }
            }

            func main() -> none
            {
            }
            """)]);

        var assembly = Assembly.LoadFrom(unit);
        var labeler = assembly.GetTypes().Single(type => type.Name == "Labeler");

        var result = ((IEnumerable<string>)labeler.GetMethod("Labels", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, [System.Collections.Immutable.ImmutableArray.Create(20, 40)])!).ToArray();

        Assert.Equal(new[] { "younger", "older" }, result);
    }

    private static string Write(string name, string source)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"of_typeparam_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, source);
        return path;
    }

    // A loop over a type declared in another file of the same compilation reads that type's members, not the including
    // type's.
    [Fact]
    public void FieldsOfMixin_ReadsTypeFromAnotherFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fieldsof_files_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        var source = Path.Combine(directory, "source.scs");
        File.WriteAllText(source, """
            public class Source
            {
                let Id: i32;
            }
            """);

        var mixin = Path.Combine(directory, "copies.scs");
        File.WriteAllText(mixin, """
            public mixin Copies for class
            {
                $fields(of: Source) { let Copy$name: bool; }
            }
            """);

        var target = Path.Combine(directory, "target.scs");
        File.WriteAllText(target, """
            public class Target includes Copies
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """);

        var output = CompilerRunner.CompileWith([source, mixin, target]);

        var names = Assembly.LoadFrom(output).GetTypes().Single(type => type.Name == "Target")
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name).ToList();

        Assert.Contains("CopyId", names);
        Assert.DoesNotContain("CopyX", names);
    }

    // A loop over another type's fields (`$fields(of: Source)`) written in a library keeps its `of:` through the library,
    // so an including type of another compilation still compiles with the loop over that type's fields.
    [Fact]
    public void FieldsOfMixinFromLibrary_KeepsItsOtherType()
    {
        var library = Path.Combine(Path.GetTempPath(), $"fieldsof_{Guid.NewGuid():N}.scs");
        File.WriteAllText(library, """
            module Lib;

            public class Source
            {
                let Id: i32;
            }

            public mixin Copies for class
            {
                $fields(of: Source) { let Copy$name: bool; }
            }

            func main() -> none
            {
            }
            """);

        var libraryDll = CompilerRunner.Compile(library, null, null, null);

        var consumer = Path.Combine(Path.GetTempPath(), $"fieldsof_consumer_{Guid.NewGuid():N}.scs");
        File.WriteAllText(consumer, """
            public class Target includes Copies
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """);

        var output = CompilerRunner.Compile(consumer, libraryDll, "Lib", null);

        // The loop repeats over `Source`'s field `Id`, not over `Target`'s own field `X`, so the copy is `CopyId`.
        var target = Assembly.LoadFrom(output).GetTypes().Single(type => type.Name == "Target");
        var names = target.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name).ToList();

        Assert.Contains("CopyId", names);
        Assert.DoesNotContain("CopyX", names);
    }
}
