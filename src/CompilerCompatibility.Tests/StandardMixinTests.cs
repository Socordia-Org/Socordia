using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// The standard mixins of the base library generate real members: `Equals`, the equality operators, `CompareTo` and
// `GetHashCode`, all built from the fields of the type they are included in.
public class StandardMixinTests
{
    private static readonly BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static (Type Globals, Type Point) Compile()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs");
        var dll = CompilerRunner.CompileWith([source, .. CompilerRunner.BaseMixinSources]);
        var assembly = Assembly.LoadFrom(dll);

        return (CompilerRunner.ProgramGlobals(assembly),
            assembly.GetTypes().Single(type => type.Name == "Point"));
    }

    // The constructor that takes the given arguments. A type that includes `Copy` has two: the field constructor and
    // the copy constructor, so the arguments decide which one is meant.
    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => Accepts(ctor, arguments))
            .Invoke(arguments);

    private static bool Accepts(ConstructorInfo ctor, object[] arguments)
    {
        var parameters = ctor.GetParameters();

        return parameters.Length == arguments.Length
               && parameters.Select((parameter, index) => parameter.ParameterType.IsInstanceOfType(arguments[index])
                                                          || parameter.ParameterType == typeof(object))
                   .All(match => match);
    }

    private static MethodInfo Method(Type type, string name) =>
        type.GetMethods(Declared).First(method => method.Name == name && method.GetParameters().Length == 1);

    [Fact]
    public void Equality_ComparesTheFields()
    {
        var (_, point) = Compile();
        var equals = Method(point, "Equals");
        var operatorEquality = point.GetMethod("op_Equality", BindingFlags.Public | BindingFlags.Static)!;
        var operatorInequality = point.GetMethod("op_Inequality", BindingFlags.Public | BindingFlags.Static)!;

        var point12 = New(point, 1, 2);
        var samePoint = New(point, 1, 2);
        var otherPoint = New(point, 3, 4);

        Assert.Equal(true, equals.Invoke(point12, [samePoint]));
        Assert.Equal(false, equals.Invoke(point12, [otherPoint]));

        Assert.Equal(true, operatorEquality.Invoke(null, [point12, samePoint]));
        Assert.Equal(false, operatorEquality.Invoke(null, [point12, otherPoint]));

        Assert.Equal(true, operatorInequality.Invoke(null, [point12, otherPoint]));
        Assert.Equal(false, operatorInequality.Invoke(null, [point12, samePoint]));
    }

    [Fact]
    public void Equality_HandlesNullOnEitherSide()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        var (globals, point) = Compile();
        var value = New(point, 1, 2);
        var equal = point.GetMethod("op_Equality", BindingFlags.Public | BindingFlags.Static)!;
        var different = point.GetMethod("op_Inequality", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal(false, Method(point, "Equals").Invoke(value, [null]));
        Assert.Equal(false, globals.GetMethod("equalsNull", flags)!.Invoke(null, [value]));
        Assert.Equal(true, globals.GetMethod("nullDiffersFrom", flags)!.Invoke(null, [value]));
        Assert.Equal(false, equal.Invoke(null, [null, value]));
        Assert.Equal(true, different.Invoke(null, [value, null]));
        Assert.Equal(true, equal.Invoke(null, [null, null]));
        Assert.Equal(false, different.Invoke(null, [null, null]));
    }

    // `Equality` and `Comparable` declare the generic BCL interfaces, and the generated members implement them.
    [Fact]
    public void EqualityAndComparable_ImplementTheGenericBclInterfaces()
    {
        var (_, point) = Compile();
        var equatable = typeof(IEquatable<>).MakeGenericType(point);
        var comparable = typeof(IComparable<>).MakeGenericType(point);

        Assert.Contains(equatable, point.GetInterfaces());
        Assert.Contains(comparable, point.GetInterfaces());
        Assert.Equal("Equals", Assert.Single(point.GetInterfaceMap(equatable).TargetMethods).Name);
        Assert.Equal("CompareTo", Assert.Single(point.GetInterfaceMap(comparable).TargetMethods).Name);
    }

    [Fact]
    public void CompareTo_OrdersByTheFirstFieldThatDiffers()
    {
        var (_, point) = Compile();
        var compareTo = Method(point, "CompareTo");

        var point12 = New(point, 1, 2);
        var samePoint = New(point, 1, 2);
        var otherPoint = New(point, 3, 4);

        Assert.Equal(0, compareTo.Invoke(point12, [samePoint]));
        Assert.Equal(-1, compareTo.Invoke(point12, [otherPoint]));
        Assert.Equal(1, compareTo.Invoke(otherPoint, [point12]));
    }

    // The hash mixes the fields, so a different field value gives a different hash for the sample values used here.
    [Fact]
    public void GetHashCode_UsesTheFields()
    {
        var (_, point) = Compile();
        var getHashCode = point.GetMethod("GetHashCode", Declared, Type.EmptyTypes)!;

        var point12 = New(point, 1, 2);
        var samePoint = New(point, 1, 2);
        var otherPoint = New(point, 3, 4);

        Assert.Equal(getHashCode.Invoke(point12, null), getHashCode.Invoke(samePoint, null));
        Assert.NotEqual(getHashCode.Invoke(point12, null), getHashCode.Invoke(otherPoint, null));
    }

    // `Hashing` declares the member as an override, so the runtime hashes a point that is only known as an object
    // with the fields of the type and not with the identity of the runtime's own member.
    [Fact]
    public void GetHashCode_OverridesTheRuntimeMember()
    {
        var (_, point) = Compile();
        var getHashCode = point.GetMethod("GetHashCode", Declared, Type.EmptyTypes)!;

        Assert.True(getHashCode.IsVirtual);
        Assert.Equal(typeof(object), getHashCode.GetBaseDefinition().DeclaringType);

        var point12 = New(point, 1, 2);

        Assert.Equal((int)getHashCode.Invoke(point12, null)!, ((object)point12).GetHashCode());
    }

    // `Copy` builds a new instance from every field, including a field that a later mixin of the clause declares.
    [Fact]
    public void Copy_CreatesANewInstanceWithTheFieldsOfTheMixins()
    {
        var dll = CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs"),
            .. CompilerRunner.BaseMixinSources
        ]);
        var entry = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Entry");

        var original = New(entry, 5, 7);

        var copy = entry.GetMethod("Copy", Declared, Type.EmptyTypes)!.Invoke(original, null);

        Assert.NotSame(original, copy);

        foreach (var field in entry.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            Assert.Equal(field.GetValue(original), field.GetValue(copy));
        }
    }

    // A rule selected by `*:mixin:Json` applies only to a type that includes `Json`; the other type takes the fallback.
    [Fact]
    public void MixinSelector_AppliesTheRuleOnlyToATypeIncludingTheMixin()
    {
        var dll = CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs"),
            .. CompilerRunner.BaseMixinSources
        ]);
        var assembly = Assembly.LoadFrom(dll);
        var tagged = assembly.GetTypes().Single(type => type.Name == "Tagged2");
        var untagged = assembly.GetTypes().Single(type => type.Name == "Untagged");

        var taggedText = tagged.GetMethod("Describe", Declared, Type.EmptyTypes)!
            .Invoke(New(tagged, 1), null);
        var untaggedText = untagged.GetMethod("Describe", Declared, Type.EmptyTypes)!
            .Invoke(New(untagged, 1), null);

        Assert.Equal("json", taggedText);
        Assert.Equal("plain", untaggedText);
    }

    // A mixin that requires an event fails to compile for a type that does not declare the event.
    [Fact]
    public void EventRequirement_IsReportedWhenTheTypeDoesNotDeclareTheEvent()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "mixin-event-requirement.scs");

        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs"),
            fixture,
            .. CompilerRunner.BaseMixinSources
        ]));

        Assert.Contains("requires 'event Changed: EventHandler', which 'Silent' does not provide", ex.Message);
    }

    // `Json` writes the fields as a JSON object, with the string in quotes and the number bare.
    [Fact]
    public void Json_WritesTheFieldsAsAJsonObject()
    {
        var dll = CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs"),
            .. CompilerRunner.BaseMixinSources
        ]);
        var note = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Note");

        var value = New(note, 4, "hi");
        var json = note.GetMethod("ToJson", Declared, Type.EmptyTypes)!.Invoke(value, null);

        Assert.Equal("{\"Id\":4,\"Text\":\"hi\"}", json);
    }

    // `Default` returns a new instance whose fields hold their declared defaults.
    [Fact]
    public void Default_ReturnsAnInstanceWithTheDeclaredDefaults()
    {
        var dll = CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs"),
            .. CompilerRunner.BaseMixinSources
        ]);
        var defaulted = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Defaulted");


        var value = defaulted.GetMethod("op_Default", Declared | BindingFlags.Static, Type.EmptyTypes)!.Invoke(null, null);

        var fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        Assert.Equal(5, defaulted.GetField("Count", fields)!.GetValue(value));
        Assert.Null(defaulted.GetField("Name", fields)!.GetValue(value));
    }

    // The mixins are available for a struct as well, and they are generated into its members the same way.
    [Fact]
    public void Struct_CanIncludeTheStandardMixins()
    {
        var dll = CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs"),
            .. CompilerRunner.BaseMixinSources
        ]);
        var vec = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Vec");

        Assert.Contains("Equals", vec.GetMethods(Declared).Select(method => method.Name));
        Assert.Contains("CompareTo", vec.GetMethods(Declared).Select(method => method.Name));
        Assert.Contains("GetHashCode", vec.GetMethods(Declared).Select(method => method.Name));

        var zero = Activator.CreateInstance(vec)!;
        var one = Activator.CreateInstance(vec)!;
        vec.GetField("A", Declared)!.SetValue(one, 1);
        Assert.Equal(true, vec.GetMethod("op_Equality")!.Invoke(null, [zero, zero]));
        Assert.Equal(true, vec.GetMethod("op_Inequality")!.Invoke(null, [zero, one]));
    }

    // The type and the free function that takes it have to come from the same compilation, so the assembly is loaded
    // once and reused by every helper and test of this class.
    private static readonly Lazy<Assembly> Loaded = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith([
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs"),
        .. CompilerRunner.BaseMixinSources
    ])));

    private static Assembly Load() => Loaded.Value;

    private static Type LoadedType(string name) => Load().GetTypes().Single(type => type.Name == name);

    private static MethodInfo Named(Type type, string name, int parameters) =>
        type.GetMethods(Declared).First(method => method.Name == name && method.GetParameters().Length == parameters);

    private static int Field(Type type, object instance, string name) =>
        (int)type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(instance)!;

    // The operations change the fields of the receiver, so the same instance holds the new values.
    [Fact]
    public void Arithmetic_ChangesTheFieldsOfTheReceiver()
    {
        var counter = LoadedType("Counter");
        var value = New(counter, 3, 5);

        Named(counter, "Add", 1).Invoke(value, [New(counter, 10, 20)]);
        Assert.Equal(13, Field(counter, value, "A"));
        Assert.Equal(25, Field(counter, value, "B"));

        Named(counter, "Scale", 1).Invoke(value, [2]);
        Assert.Equal(26, Field(counter, value, "A"));
        Assert.Equal(50, Field(counter, value, "B"));

        Named(counter, "Negate", 0).Invoke(value, null);
        Assert.Equal(-26, Field(counter, value, "A"));
        Assert.Equal(-50, Field(counter, value, "B"));

        Named(counter, "Subtract", 1).Invoke(value, [New(counter, 6, 10)]);
        Assert.Equal(-32, Field(counter, value, "A"));
        Assert.Equal(-60, Field(counter, value, "B"));
    }

    [Fact]
    public void Aggregates_SumTheFieldsAndClearThem()
    {
        var counter = LoadedType("Counter");
        var value = New(counter, 3, 5);

        Assert.Equal(8, (int)Named(counter, "Sum", 0).Invoke(value, null)!);

        // `IsZero` is a property: it is read through its getter, and a free function reads it as `counter.IsZero`.
        Assert.Equal(false, Named(counter, "get_IsZero", 0).Invoke(value, null));
        Assert.Equal(false, IsEmpty(value));

        Named(counter, "Clear", 0).Invoke(value, null);

        Assert.Equal(0, Field(counter, value, "A"));
        Assert.Equal(0, Field(counter, value, "B"));
        Assert.Equal(0, (int)Named(counter, "Sum", 0).Invoke(value, null)!);
        Assert.Equal(true, Named(counter, "get_IsZero", 0).Invoke(value, null));
        Assert.Equal(true, IsEmpty(value));
    }

    // The property of the mixin is readable from a declaration like a property written by hand.
    private static bool IsEmpty(object counter)
    {
        var globals = CompilerRunner.ProgramGlobals(Load());
        var isEmpty = globals.GetMethod("isEmpty", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        return (bool)isEmpty.Invoke(null, [counter])!;
    }

    // A field below the low bound moves up, a field above the high bound moves down.
    [Fact]
    public void Ranging_ClampsTheFieldsAndChecksTheRange()
    {
        var counter = LoadedType("Counter");
        var value = New(counter, 1, 9);

        Named(counter, "Clamp", 2).Invoke(value, [4, 6]);

        Assert.Equal(4, Field(counter, value, "A"));
        Assert.Equal(6, Field(counter, value, "B"));
        Assert.Equal(true, Named(counter, "IsWithin", 2).Invoke(value, [0, 10]));
        Assert.Equal(false, Named(counter, "IsWithin", 2).Invoke(value, [5, 10]));
    }

    [Fact]
    public void Increment_MovesEveryFieldOneStep()
    {
        var counter = LoadedType("Counter");
        var value = New(counter, 3, 5);

        Named(counter, "Increment", 0).Invoke(value, null);
        Assert.Equal(4, Field(counter, value, "A"));
        Assert.Equal(6, Field(counter, value, "B"));

        Named(counter, "Decrement", 0).Invoke(value, null);
        Assert.Equal(3, Field(counter, value, "A"));
        Assert.Equal(5, Field(counter, value, "B"));
    }

    // `Ordering(Id)` orders by the identity alone: the other fields, which differ, do not matter.
    [Fact]
    public void Ordering_ComparesTheChosenFieldOnly()
    {
        var tagged = LoadedType("Tagged");
        var compareTo = Named(tagged, "CompareTo", 1);

        var low = New(tagged, 50, 1, 9);
        var high = New(tagged, 10, 2, 9);
        var sameId = New(tagged, 99, 1, 3);

        Assert.Equal(-1, (int)compareTo.Invoke(low, [high])!);
        Assert.Equal(1, (int)compareTo.Invoke(high, [low])!);
        Assert.Equal(0, (int)compareTo.Invoke(low, [sameId])!);
    }

    // `EqualityBy(Id)` makes two values the same when the identity is the same, whatever else they hold.
    [Fact]
    public void EqualityBy_ComparesTheChosenFieldOnly()
    {
        var tagged = LoadedType("Tagged");
        var equals = Named(tagged, "Equals", 1);
        var operatorEquality = tagged.GetMethod("op_Equality", BindingFlags.Public | BindingFlags.Static)!;
        var operatorInequality = tagged.GetMethod("op_Inequality", BindingFlags.Public | BindingFlags.Static)!;

        var low = New(tagged, 50, 1, 9);
        var high = New(tagged, 10, 2, 9);
        var sameId = New(tagged, 99, 1, 3);

        Assert.Equal(true, equals.Invoke(low, [sameId]));
        Assert.Equal(false, equals.Invoke(low, [high]));
        Assert.Equal(true, operatorEquality.Invoke(null, [low, sameId]));
        Assert.Equal(false, operatorEquality.Invoke(null, [low, high]));
        Assert.Equal(true, operatorInequality.Invoke(null, [low, high]));
    }

    // The tolerance holds in both directions: a field that is below the other one is within it as well.
    [Fact]
    public void Tolerance_ComparesEveryFieldWithinTheTolerance()
    {
        var tagged = LoadedType("Tagged");
        var near = Named(tagged, "Near", 1);

        var value = New(tagged, 10, 1, 5);
        var above = New(tagged, 13, 4, 8);
        var below = New(tagged, 7, 1, 5);
        var outside = New(tagged, 14, 1, 5);

        Assert.Equal(true, near.Invoke(value, [above]));
        Assert.Equal(true, near.Invoke(value, [below]));
        Assert.Equal(false, near.Invoke(value, [outside]));
    }

    // A mixin can bring properties, including an expression body and an auto property, and the backing field of the
    // auto property stays out of the generated constructor.
    [Fact]
    public void PropertiesOfAMixin_BecomeMembersOfTheType()
    {
        var assembly = Load();
        var plain = assembly.GetTypes().Single(type => type.Name == "Plain");

        Assert.Equal(42, (int)Named(plain, "get_Answer", 0).Invoke(New(plain, 5, 0), null)!);

        var instance = New(plain, 5, 0);
        Assert.Equal(0, (int)Named(plain, "get_Stored", 0).Invoke(instance, null)!);

        Named(plain, "set_Stored", 1).Invoke(instance, [77]);
        Assert.Equal(77, (int)Named(plain, "get_Stored", 0).Invoke(instance, null)!);

        // The constructor takes the field of the type and the property with a setter, but not the field behind the auto
        // property, which is not a parameter of its own.
        var constructor = plain.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(candidate => candidate.GetParameters().Length > 0);
        Assert.Equal(["Raw", "Stored"], constructor.GetParameters().Select(parameter => parameter.Name));
    }

    // The fields a mixin declares belong to the type, so the type has them like its own fields.
    [Fact]
    public void FieldsOfAMixin_BelongToTheType()
    {
        var tagged = LoadedType("Tagged");
        var names = tagged.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name)
            .ToList();

        Assert.Contains("Value", names);
        Assert.Contains("Version", names);
    }

    // A string field is compared by content, which is what `Equality` needs for its `!=`.
    [Fact]
    public void Equality_ComparesAStringField()
    {
        var label = LoadedType("Label");
        var equals = Named(label, "Equals", 1);
        var operatorEquality = label.GetMethod("op_Equality", BindingFlags.Public | BindingFlags.Static)!;
        var operatorInequality = label.GetMethod("op_Inequality", BindingFlags.Public | BindingFlags.Static)!;

        var text = New(label, "text");
        var sameText = New(label, "text");
        var otherText = New(label, "other");

        Assert.Equal(true, equals.Invoke(text, [sameText]));
        Assert.Equal(false, equals.Invoke(text, [otherText]));
        Assert.Equal(true, operatorEquality.Invoke(null, [text, sameText]));
        Assert.Equal(true, operatorInequality.Invoke(null, [text, otherText]));
        Assert.Equal(false, operatorInequality.Invoke(null, [text, sameText]));
    }

    // `Serialize` writes the name of the type and every field with its name, so the text carries more than `ToString`.
    [Fact]
    public void Serialize_WritesTheFieldNames()
    {
        var assembly = Load();
        var record = assembly.GetTypes().Single(type => type.Name == "Record" && !type.Namespace!.StartsWith("Socordia.Base"));
        var vec = assembly.GetTypes().Single(type => type.Name == "Vec2");

        Assert.Equal("Record(Id=7, Title=abc)", Serialize(Create(record, 7, "abc")));
        Assert.Equal("Vec2(X=1, Y=2)", Serialize(Create(vec, 1, 2)));
    }

    [Fact]
    public void Serialize_IgnoreFields_WritesProperties()
    {
        var assembly = Load();
        var settings = assembly.GetTypes().Single(type => type.Name == "Settings");

        Assert.Equal("Settings(Name=abc)", Serialize(Create(settings, 5, "abc")));
    }

    // A struct has its zeroed constructor as well, so the one with the given arguments is picked.
    private static object Create(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == arguments.Length)
            .Invoke(arguments);

    private static string Serialize(object instance) =>
        (string)Named(instance.GetType(), "Serialize", 0).Invoke(instance, null)!;

    // `DebugPrint` writes the type and every field with its name, in braces, and it recurses into a field of an own
    // type. A float is printed as well; its text depends on the culture of the machine, so it is not asserted here.
    [Fact]
    public void DebugPrint_ShowsTheTypeAndItsFields()
    {
        var assembly = Load();
        var dump = assembly.GetTypes().Single(type => type.Name == "Dump");
        var vec = assembly.GetTypes().Single(type => type.Name == "Vec2");

        var dumped = (string)Named(dump, "DebugPrint", 0)
            .Invoke(Create(dump, 7, true, 1.5, Create(vec, 1, 2)), null)!;

        Assert.StartsWith("Dump { Id = 7, Flag = True, Ratio = ", dumped);
        Assert.Contains("Inner = Vec2 { X = 1, Y = 2 }", dumped);
        Assert.EndsWith(" }", dumped);
    }

    // `Deserialize` reads the text back, so the fields of the copy hold what the original held.
    [Fact]
    public void Deserialize_ReadsTheTextBack()
    {
        var assembly = Load();
        var record = assembly.GetTypes().Single(type => type.Name == "Record" && !type.Namespace!.StartsWith("Socordia.Base"));
        var vec = assembly.GetTypes().Single(type => type.Name == "Vec2");

        var recordCopy = Create(record, 0, "");
        Named(record, "Deserialize", 1).Invoke(recordCopy, [Serialize(Create(record, 7, "abc"))]);
        Assert.Equal("Record(Id=7, Title=abc)", Serialize(recordCopy));

        var vecCopy = Create(vec, 0, 0);
        Named(vec, "Deserialize", 1).Invoke(vecCopy, [Serialize(Create(vec, 1, 2))]);
        Assert.Equal("Vec2(X=1, Y=2)", Serialize(vecCopy));
    }

    // `Equality` compares properties as well as fields, including an auto property and a property written as an expression.
    [Fact]
    public void Equality_ComparesPropertiesToo()
    {
        var source = Path.Combine(Path.GetTempPath(), $"equality_props_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            public class Ledger includes Constructor, Equality
            {
                let mut Id: i32;

                prop Title: string
                {
                    get;
                    set;
                }

                prop Code: i32 => 7;
            }

            func same() -> bool
            {
                let a = Ledger::new(1, "");
                a.Title = "Dune";
                let b = Ledger::new(1, "");
                b.Title = "Dune";
                return a == b;
            }

            func different() -> bool
            {
                let a = Ledger::new(1, "");
                a.Title = "Dune";
                let b = Ledger::new(1, "");
                b.Title = "Emma";
                return a != b;
            }

            func main() { }
            """);

        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([source, .. CompilerRunner.BaseMixinSources]));
        var globals = CompilerRunner.ProgramGlobals(assembly);

        Assert.Equal(true, globals.GetMethod("same")!.Invoke(null, null));
        Assert.Equal(true, globals.GetMethod("different")!.Invoke(null, null));
    }}
