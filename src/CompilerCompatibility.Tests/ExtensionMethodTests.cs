using System.Collections.Immutable;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// An `implement` block on a type of another assembly becomes extension methods, and the tuples of the runtime get their
// `Deconstruct` that way from Socordia.Base.
public class ExtensionMethodTests
{
    private static readonly string Tuples = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..",
        "..", "Socordia.Base", "Extensions", "Tuples.scs"));


    private static readonly Lazy<Assembly> Extensions = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "extension-methods.scs")],
        "--root-namespace", "ExtensionMethodsOut")));

    private static readonly Lazy<Assembly> TupleDeconstruction = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "tuple-deconstruction.scs"), Tuples,
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins",
                "Deconstruct.scs"))],
        "--root-namespace", "TupleDeconstructionOut")));

    private static readonly Lazy<Assembly> Linq = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "extension-methods-linq.scs")],
        "--root-namespace", "ExtensionMethodsLinqOut")));

    private static readonly Lazy<Assembly> OperatorsAndEnumerator = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "extension-operators-enumerator.scs")],
            "--root-namespace", "ExtensionOperatorsOut")));

    private static readonly string BigIntegerOperators = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..",
        "..", "..", "..", "Socordia.Base", "Extensions", "BigInteger.scs"));

    private static readonly Lazy<Assembly> BigIntegers = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "big-integer-operators.scs"),
            BigIntegerOperators],
        "--root-namespace", "BigIntegerOperatorsOut")));

    // Compiled on its own: Socordia.Base already declares the `>=` operators of i8 and i16 by hand, so compiling it
    // alongside would make every call ambiguous.
    private static readonly Lazy<Assembly> ImplementWithRange = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "implement-with-range.scs")],
            "--root-namespace", "ImplementWithRangeOut")));

    private static readonly Lazy<Assembly> EnumExtensions = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "extension-enum.scs")],
            "--root-namespace", "ExtensionEnumOut")));

    // The enum members of the base library: `implement System.Enum includes EnumMembers` reaches every enum.
    private static readonly Lazy<string> EnumMembersBase = new(() => CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "enum-members-base.scs"),
            .. CompilerRunner.BaseMixinSources,
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base",
                "Extensions", "Enums.scs"))],
        "--root-namespace", "EnumMembersBaseOut"));

    private static readonly Lazy<Assembly> EnumMixins = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "extension-enum-mixin.scs")],
            "--root-namespace", "ExtensionEnumMixinOut")));

    // Static members of a foreign `implement` block are static members of its holder, without a receiver.
    [Fact]
    public void ForeignStaticMembers_AreStaticWithoutReceiver()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "Features", "static-extension.scs")));
        var holder = assembly.GetTypes().Single(type => type.Name == "StringBuilderExtensions");

        var getter = holder.GetMethod("get_Label", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(getter);
        Assert.Empty(getter!.GetParameters());
        Assert.False(getter.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute)));

        var joined = holder.GetMethod("Joined", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(joined);
        Assert.Equal([typeof(string), typeof(string)], joined!.GetParameters().Select(p => p.ParameterType));
        Assert.False(joined.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute)));

        var suffix = holder.GetMethod("get_InstanceSuffix", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static);
        Assert.NotNull(suffix);
        Assert.Equal(typeof(System.Text.StringBuilder), suffix!.GetParameters().Single().ParameterType);
        Assert.True(suffix.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute)));

        Assert.Equal("label", Call(assembly, "label"));
        Assert.Equal("ab", Call(assembly, "join"));
    }

    // An enum cannot have methods in the runtime, so what an `implement` block adds to it, its own or a foreign one,
    // is a static holder class with extension methods that the call syntax reaches like members.
    [Fact]
    public void Enum_GetsItsMembersAsExtensionMethods()
    {
        Assert.True((bool)Call(EnumExtensions.Value, "redAfterTwoSteps")!);
        Assert.False((bool)Call(EnumExtensions.Value, "greenIsRed")!);
        Assert.True((bool)Call(EnumExtensions.Value, "sundayIsWeekend")!);
        Assert.False((bool)Call(EnumExtensions.Value, "mondayIsWeekend")!);
    }

    [Fact]
    public void Enum_DoesNotGetMethodsOnItsOwnType()
    {
        var color = EnumExtensions.Value.GetTypes().Single(type => type.Name == "Color");

        Assert.True(color.IsEnum);
        Assert.Empty(color.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.Static
                                      | BindingFlags.Instance));
        Assert.Contains(EnumExtensions.Value.GetTypes(), type => type.Name == "ColorExtensions" && type.IsAbstract
                                                                  && type.IsSealed);
    }

    // A mixin included by an enum and an `implement ... includes` block both become extension members of the enum.
    [Fact]
    public void Enum_ReceivesMembersFromMixins()
    {
        Assert.True((bool)Call(EnumMixins.Value, "redAfterTwoSteps")!);
        Assert.False((bool)Call(EnumMixins.Value, "greenIsRed")!);
        Assert.True((bool)Call(EnumMixins.Value, "blueIsBlue")!);
        Assert.True((bool)Call(EnumMixins.Value, "sundayIsWeekend")!);
        Assert.False((bool)Call(EnumMixins.Value, "mondayIsWeekend")!);
    }

    // `implement System.Enum includes X;` gives every enum of the compilation the mixin's members, not only one enum.
    [Fact]
    public void Enum_ImplementingSystemEnumReachesEveryEnum()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "extension-enum-all.scs")],
            "--root-namespace", "ExtensionEnumAllOut"));

        Assert.Equal(1, Call(assembly, "shadeValue"));
        Assert.Equal(1, Call(assembly, "seasonValue"));
    }

    // An enum with `string` as its base type is compiled as a class whose members carry their text in `Value`.
    [Fact]
    public void StringEnum_MembersCarryTheirText()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "string-enum.scs")],
            "--root-namespace", "StringEnumOut"));

        Assert.Equal("red", Call(assembly, "redValue"));
        Assert.Equal("green", Call(assembly, "greenValue"));
    }

    // `==` and `!=` on a string enum compare the text of the members.
    [Fact]
    public void StringEnum_EqualityComparesTheText()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "string-enum.scs")],
            "--root-namespace", "StringEnumEqualityOut"));

        Assert.True((bool)Call(assembly, "sameRed")!);
        Assert.True((bool)Call(assembly, "differentColors")!);
    }

    [Fact]
    public void StringEnum_MemberWithoutTextIsReported()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "string-enum-missing-text.scs")],
            "--root-namespace", "StringEnumMissingTextOut"));

        Assert.Contains("String enum member 'Red' needs a text value.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StringEnum_DuplicateTextIsReported()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "string-enum-duplicate-text.scs")],
            "--root-namespace", "StringEnumDuplicateTextOut"));

        Assert.Contains("String enum value 'same' is used by more than one member.", ex.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void StringEnum_MixinIsReported()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "string-enum-mixin.scs")],
            "--root-namespace", "StringEnumMixinOut"));

        Assert.Contains("String enum 'Color' cannot include mixins.", ex.Message, StringComparison.Ordinal);
    }

    // `$type SELFMirror` in a mixin generates `PersonMirror` nested in each type that includes the mixin.
    [Fact]
    public void TypePlaceholder_GeneratesANestedClassNamedForTheTarget()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "type-placeholder.scs")],
            "--no-default-imports", "--root-namespace", "TypePlaceholderOut"));

        Assert.Equal(9, Call(assembly, "mirrorZ"));
        Assert.Contains(assembly.GetTypes(), type => type.IsNested && type.Name == "PersonMirror");
    }

    // A struct and an enum declared inside a class are nested CLR types of it, like a nested class.
    [Fact]
    public void NestedStructAndEnum_AreNestedInTheirOuterType()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "nested-struct-enum.scs")],
            "--no-default-imports", "--root-namespace", "NestedStructEnumOut"));

        Assert.Equal(5, Call(assembly, "pairA"));
        Assert.Contains(assembly.GetTypes(), type => type.IsNested && type.Name == "Pair" && type.IsValueType);
        Assert.Contains(assembly.GetTypes(), type => type.IsNested && type.Name == "Mode" && type.IsEnum);
    }

    // A class declared inside another class is a nested CLR type of it, reached as `Outer.Inner`.
    [Fact]
    public void NestedClass_IsNestedInItsOuterTypeAndReachable()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "nested-class.scs")],
            "--root-namespace", "NestedClassOut"));

        Assert.Equal(7, Call(assembly, "make"));
        Assert.Contains(assembly.GetTypes(), type => type.IsNested && type.Name == "Inner");
    }

    // `EnumMembers` from Socordia.Base gives every enum `Name`, `Value` and `Parse`. Parse throws on a name that is no member.
    [Fact]
    public void Enum_BaseMembersNameValueAndParse()
    {
        var assembly = Assembly.LoadFrom(EnumMembersBase.Value);

        Assert.Equal("Light", Call(assembly, "shadeName"));
        Assert.Equal(1, Call(assembly, "shadeValue"));
        var shade = Call(assembly, "parseLight")!;
        Assert.Equal("Light", shade.ToString());
    }

    [Fact]
    public void Enum_ParseThrowsForUnknownName()
    {
        var assembly = Assembly.LoadFrom(EnumMembersBase.Value);

        var method = CompilerRunner.ProgramGlobals(assembly).GetMethod("parseUnknown",
            BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(method);
        Assert.Throws<TargetInvocationException>(() => method!.Invoke(null, null));
    }

    private static object? Call(Assembly assembly, string name, params object[] arguments) =>
        CompilerRunner.ProgramGlobals(assembly)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, arguments.Length == 0 ? null : arguments);

    // The numbers are 1, 2, 3 and 4. The LINQ methods are extension methods of System.Linq.Enumerable.
    [Theory]
    [InlineData("count", 4)]
    [InlineData("sum", 10)]
    [InlineData("first", 1)]
    [InlineData("last", 4)]
    [InlineData("any", true)]
    [InlineData("anyMatching", true)]
    [InlineData("allMatching", true)]
    [InlineData("countMatching", 2)]
    [InlineData("selectSum", 30)]
    [InlineData("whereSum", 7)]
    [InlineData("chain", 26)]
    [InlineData("toListCount", 4)]
    public void LinqMethods_AreCalledOnAList(string function, object expected)
    {
        Assert.Equal(expected, Call(Linq.Value, function));
    }

    // The operator is declared on a type of another assembly, so it is found by its operand types.
    [Fact]
    public void Operator_OfAnImplementBlockOnAForeignType_IsUsed()
    {
        Assert.Equal("abcd", Call(OperatorsAndEnumerator.Value, "appended"));
    }

    private static readonly Lazy<Assembly> GenericOperators = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "extension-operators-generic.scs")],
            "--root-namespace", "ExtensionGenericOperatorsOut")));

    // The operator is generic over T, so T is bound from the left operand and the right one must be a T.
    [Fact]
    public void GenericOperator_OfAGenericForeignType_BindsItsTypeParameters()
    {
        Assert.Equal(1, Call(GenericOperators.Value, "appended"));
    }

    // The operator is in module Hidden. The document that does not import Hidden cannot use it.
    [Fact]
    public void Operator_OfAModuleThatIsNotImported_IsNotInScope()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules", "extension-operator-module.scs"),
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "extension-operator-not-imported.scs")],
            "--root-namespace", "ExtensionOperatorNotImportedOut"));

        Assert.Contains("No operator '+' for 'List`1' and 'Int32'", ex.Message, StringComparison.Ordinal);
    }

    // A static field is read through its type: `Config::Names` is the array of the class, with no instance.
    [Fact]
    public void StaticField_IsReadThroughItsType()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "static-field.scs")));

        Assert.Equal(3, Call(assembly, "count"));
    }

    // Only functions and properties can be added to a type of another assembly, so a field in an implement block is an
    // error.
    [Fact]
    public void Implement_OfAForeignTypeWithAField_IsAnError()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "extension-non-function-member.scs")));

        Assert.Contains("Only functions and properties can be added to a type of another assembly", ex.Message,
            StringComparison.Ordinal);
    }

    // A mixin with `for class, struct` applies to ValueTuple (a struct) and Tuple (a class) alike.
    [Fact]
    public void Mixin_AppliedToForeignTuples_DeconstructsBoth()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "extension-mixin-tuples.scs")));

        Assert.Equal(18, Call(assembly, "run"));
    }

    // A mixin whose `for` clause does not contain the kind of the foreign type is an error.
    [Fact]
    public void Mixin_WithAKindThatDoesNotFitTheForeignType_IsAnError()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "extension-mixin-wrong-kind.scs")));

        Assert.Contains("cannot be used on struct 'ValueTuple", ex.Message, StringComparison.Ordinal);
    }

    // A foreign enum is its own kind, so a mixin declared `for class` does not apply to it.
    [Fact]
    public void Mixin_WithAKindThatDoesNotFitAForeignEnum_IsAnError()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "extension-mixin-wrong-enum-kind.scs")));

        Assert.Contains("cannot be used on enum 'DayOfWeek'", ex.Message, StringComparison.Ordinal);
    }

    // Two imported operators fit the same operands, so the operation is ambiguous, as two extension methods are.
    [Fact]
    public void Operator_FittingTwoImportedModules_IsAmbiguous()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules", "extension-operator-ambiguous-a.scs"),
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules", "extension-operator-ambiguous-b.scs"),
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "extension-operator-ambiguous.scs")],
            "--root-namespace", "ExtensionOperatorAmbiguousOut"));

        Assert.Contains("Ambiguous operator '+'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Operator_OfAModuleThatIsImported_IsUsed()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules", "extension-operator-module.scs"),
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules", "extension-operator-imported.scs")],
            "--root-namespace", "ExtensionOperatorImportedOut"));

        Assert.Equal(1, Call(assembly, "run"));
    }

    [Fact]
    public void ForLoop_UsesAnExtensionGetEnumerator()
    {
        Assert.Equal(5, Call(OperatorsAndEnumerator.Value, "letters"));
    }

    // The operators of Socordia.Base add the mixed forms of BigInteger with i8..u64, on either side.
    [Theory]
    [InlineData("addInt", "8")]
    [InlineData("addIntLeft", "8")]
    [InlineData("subIntLeft", "15")]
    [InlineData("mulInt", "10")]
    [InlineData("divInt", "2")]
    [InlineData("modInt", "1")]
    [InlineData("addLong", "4000000000005")]
    [InlineData("addU8Max", "256")]
    [InlineData("addU16Max", "65536")]
    [InlineData("addU32Max", "4294967296")]
    [InlineData("addU64Max", "18446744073709551616")]
    [InlineData("subU32Left", "4294967294")]
    [InlineData("modU32", "5")]
    [InlineData("bigWithBig", "12")]
    public void BigIntegerOperators_AcceptPlainIntegers(string function, string expected)
    {
        Assert.Equal(expected, Call(BigIntegers.Value, function)!.ToString());
    }

    [Fact]
    public void BigIntegerOperators_AcceptNegativeSmallIntegers()
    {
        Assert.Equal("-4", Call(BigIntegers.Value, "addI8", (sbyte)-5)!.ToString());
        Assert.Equal("-4", Call(BigIntegers.Value, "addI16", (short)-5)!.ToString());
    }

    [Theory]
    [InlineData("equalInt", true)]
    [InlineData("equalIntLeft", true)]
    [InlineData("lessInt", true)]
    [InlineData("greaterIntLeft", true)]
    [InlineData("equalU32", true)]
    [InlineData("lessU32", true)]
    [InlineData("greaterU32Left", true)]
    public void BigIntegerComparisons_AcceptPlainIntegers(string function, bool expected)
    {
        Assert.Equal(expected, Call(BigIntegers.Value, function));
    }

    // `implement BigInteger with i8..i16` copies the operator once per type, so the `i16` copy takes an `i16` operand.
    [Theory]
    [InlineData(3, true)]
    [InlineData(5, true)]
    [InlineData(7, false)]
    public void ImplementWithRange_CopiesTheOperatorForEachType(short value, bool expected)
    {
        Assert.Equal(expected, Call(ImplementWithRange.Value, "fromSmall", value));
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(5, true)]
    [InlineData(7, false)]
    public void ImplementWithRange_CopiesTheOperatorForI8(sbyte value, bool expected)
    {
        Assert.Equal(expected, Call(ImplementWithRange.Value, "fromTiny", value));
    }

    // A range runs over the integer types in their order, and each of its ends must be one of them.
    [Theory]
    [InlineData("implement BigInteger with i16..i8 { }", "Range end 'i8' comes before 'i16' in the integer order.")]
    [InlineData("implement BigInteger with string..i64 { }", "'string' is not an integer type in the range.")]
    [InlineData("implement BigInteger with Unknown { }", "Type 'Unknown' not found")]
    public void ImplementWithRange_ReportsAnInvalidItem(string source, string expected)
    {
        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([WithSource(source)]));

        Assert.Contains(expected, error.Message);
    }

    private static string WithSource(string implement)
    {
        var path = Path.Combine(Path.GetTempPath(), $"with-{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, "import System.Numerics;\n" + implement + "\nfunc main() { }\n");
        return path;
    }

    [Fact]
    public void Modulo_IsTheRemainderWhenAValueFollows()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "modulo.scs")));

        Assert.Equal(2, Call(assembly, "remainder", 17, 5));
        Assert.Equal(true, Call(assembly, "isEven", 4));
        Assert.Equal(false, Call(assembly, "isEven", 5));
        Assert.Equal(-1, Call(assembly, "negative"));
        Assert.Equal(1.5, Call(assembly, "floating"));
        Assert.Equal(true, Call(assembly, "inLambda"));
    }

    private static readonly Lazy<Assembly> ShiftsAndPower = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "shift-power-operators.scs")],
        "--root-namespace", "ShiftPowerOut")));

    private static readonly Lazy<Assembly> WideSuffixes = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "literal-suffix-wide.scs")],
        "--root-namespace", "WideSuffixOut")));

    [Theory]
    [InlineData("shiftLeft", new object[] { 5, 2 }, 20)]
    [InlineData("shiftRight", new object[] { 5, 1 }, 2)]
    [InlineData("bitAnd", new object[] { 5, 4 }, 4)]
    [InlineData("bitOr", new object[] { 5, 2 }, 7)]
    [InlineData("bitXor", new object[] { 5, 1 }, 4)]
    [InlineData("power", new object[] { 2, 10 }, 1024)]
    public void BitAndPowerOperators_WorkOnIntegers(string function, object[] arguments, int expected)
    {
        Assert.Equal(expected, Call(ShiftsAndPower.Value, function, arguments));
    }

    [Fact]
    public void Shifts_KeepTheTypeAndSignOfTheLeftSide()
    {
        Assert.Equal(-4, Call(ShiftsAndPower.Value, "signedRight"));
        Assert.Equal(250000000u, Call(ShiftsAndPower.Value, "unsignedRight"));
        Assert.Equal(3298534883328L, Call(ShiftsAndPower.Value, "longShift"));
    }

    // A shift binds looser than `+` and tighter than a comparison, and `List<List<i32>>` still closes with two `>`.
    [Fact]
    public void Shifts_HavePrecedenceBetweenAdditionAndComparison()
    {
        Assert.Equal(8, Call(ShiftsAndPower.Value, "precedence"));
        Assert.Equal(true, Call(ShiftsAndPower.Value, "comparison"));
        Assert.Equal(0, Call(ShiftsAndPower.Value, "nestedGeneric"));
    }

    [Fact]
    public void Power_UsesTheTypeOfItsBase()
    {
        Assert.Equal(3486784401L, Call(ShiftsAndPower.Value, "longPower"));
        Assert.Equal(Math.Sqrt(2), (double)Call(ShiftsAndPower.Value, "floatPower")!, 12);
    }

    [Fact]
    public void ShiftsAndPower_CanBeOverloaded()
    {
        Assert.Equal(20, Call(ShiftsAndPower.Value, "overloadedShiftLeft"));
        Assert.Equal(5, Call(ShiftsAndPower.Value, "overloadedShiftRight"));
        Assert.Equal(15, Call(ShiftsAndPower.Value, "overloadedPower"));
        Assert.Equal("48", Call(ShiftsAndPower.Value, "bigShiftLeft")!.ToString());
        Assert.Equal("1", Call(ShiftsAndPower.Value, "bigShiftRight")!.ToString());
    }

    [Fact]
    public void LiteralSuffix_ChecksTheDigitsAgainstItsOwnType()
    {
        Assert.Equal(4000000000L, Call(WideSuffixes.Value, "long"));
        Assert.Equal(1024L, Call(WideSuffixes.Value, "small"));
        Assert.Equal(18446744073709551615UL, Call(WideSuffixes.Value, "unsignedLong"));
        Assert.Equal(4000000000u, Call(WideSuffixes.Value, "unsigned"));
    }

    private static readonly Lazy<Assembly> Exceptions = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "exceptions.scs")],
        "--root-namespace", "ExceptionsOut")));

    // risky(kind) throws a different exception type for each kind; caught() sorts them with several catch clauses.
    [Theory]
    [InlineData(0, "base:plain")]
    [InlineData(1, "arg:arg")]
    [InlineData(2, "invalid")]
    [InlineData(4, "arg:Value cannot be null. (Parameter 'text')")]
    [InlineData(5, "none")]
    public void Catch_PicksTheFirstClauseThatFits(int kind, string expected)
    {
        Assert.Equal(expected, Call(Exceptions.Value, "caught", kind));
    }

    [Fact]
    public void Throw_AcceptsAClassOfTheProgramThatDerivesFromException()
    {
        var result = (string)Call(Exceptions.Value, "caught", 3)!;

        Assert.StartsWith("base:", result);
        Assert.Contains("AppError", result);
    }

    [Fact]
    public void CatchVariable_HasTheTypeOfItsClause()
    {
        Assert.Equal("the message", Call(Exceptions.Value, "messageOf"));
    }

    [Theory]
    [InlineData("finallyAfterCatch", 5, 101)]
    [InlineData("finallyAfterCatch", 0, 110)]
    public void Finally_RunsAfterTheBodyAndTheHandler(string function, int kind, int expected)
    {
        Assert.Equal(expected, Call(Exceptions.Value, function, kind));
    }

    [Fact]
    public void Finally_WorksWithoutACatch_AndNested()
    {
        Assert.Equal(11, Call(Exceptions.Value, "finallyOnly"));
        Assert.Equal(110, Call(Exceptions.Value, "nested"));
    }

    [Fact]
    public void Return_InsideTry_RunsTheFinallyBlock()
    {
        var log = new List<string>();
        Assert.Equal(1, Call(Exceptions.Value, "returnInTry", log));
        Assert.Equal(["finally"], log);

        log.Clear();
        Assert.Equal(5, Call(Exceptions.Value, "returnInCatch", log));
        Assert.Equal(["finally"], log);
    }

    [Fact]
    public void BreakAndContinue_LeaveATryStatementAndRunItsFinallyBlock()
    {
        var log = new List<string>();
        Assert.Equal(1, Call(Exceptions.Value, "breakInTry", log));
        Assert.Equal(["f", "f", "f"], log);

        log.Clear();
        Assert.Equal(9, Call(Exceptions.Value, "continueInCatch", log));
        Assert.Equal(["f", "f", "f", "f", "f"], log);
    }

    // A `when` filter runs only after the exception type matched, sees the catch variable and decides the handler.
    [Fact]
    public void WhenFilter_MatchesAndSkipsClausesByTypeAndResult()
    {
        var log = new List<string>();
        Assert.Equal("filtered:arg", Call(Exceptions.Value, "whenMatches", 1, log));
        Assert.Equal(["filter:arg"], log);

        log.Clear();
        Assert.Equal("fallback:plain", Call(Exceptions.Value, "whenMatches", 0, log));
        Assert.Equal(["filter:base"], log);
    }

    [Fact]
    public void WhenFilter_ExceptionInsideTheFilterContinuesSearchingWithTheOriginalException()
    {
        var log = new List<string>();

        Assert.Equal("next:original", Call(Exceptions.Value, "filterThrows", log));
        Assert.Equal(["filter:boom"], log);
    }

    [Fact]
    public void WhenFilter_RunsBeforeAnInnerFinallyAndBeforeTheHandler()
    {
        var log = new List<string>();

        Assert.Equal("inner", Call(Exceptions.Value, "whenOrder", log));
        Assert.Equal(["filter:when", "finally", "handler"], log);
    }

    [Fact]
    public void WhenFilter_WithoutAMatchPropagatesTheOriginalExceptionAndRunsFinally()
    {
        var log = new List<string>();
        var error = Assert.Throws<TargetInvocationException>(() => Call(Exceptions.Value, "whenNoMatch", log));

        Assert.IsType<ArgumentException>(error.InnerException);
        Assert.Equal(["filter:no", "finally"], log);
    }

    [Fact]
    public void WhenFilter_EarlierFilteredClauseDoesNotHideALaterOne()
    {
        var log = new List<string>();

        Assert.Equal("second", Call(Exceptions.Value, "firstFilteredWins", log));
        Assert.Equal(["filter:first", "filter:second"], log);
    }

    [Fact]
    public void WhenFilter_ReturnsFromTheHandlerAndTheTryBodyStillRunFinally()
    {
        var log = new List<string>();
        Assert.Equal(7, Call(Exceptions.Value, "returnInFilteredCatch", log));
        Assert.Equal(["filter:ret", "finally"], log);

        log.Clear();
        Assert.Equal(3, Call(Exceptions.Value, "returnInTryWithFilteredCatch", log));
        Assert.Equal(["finally"], log);
    }

    [Fact]
    public void UncaughtException_StillRunsTheFinallyBlock()
    {
        var log = new List<string>();
        var error = Assert.Throws<TargetInvocationException>(() => Call(Exceptions.Value, "uncaught", log));

        Assert.IsType<ArgumentException>(error.InnerException);
        Assert.Equal(["finally"], log);
    }

    // A filter must be a bool, and an unfiltered earlier clause makes a later one unreachable. A filtered earlier
    // clause does not, because its filter may return false.
    [Fact]
    public void WhenFilter_MustBeABool()
    {
        var source = WriteTempSource("""
            import System;

            func main()
            {
                try { throw Exception::new("x"); }
                catch (e: Exception) when (e.Message) { }
            }
            """);

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(source));
        Assert.Contains("Expected value of type System.Boolean", error.Message);
    }

    [Fact]
    public void Catch_AfterUnfilteredBaseType_IsUnreachable()
    {
        var source = WriteTempSource("""
            import System;

            func main()
            {
                try { throw Exception::new("x"); }
                catch (e: Exception) { }
                catch (e: ArgumentException) { }
            }
            """);

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(source));
        Assert.Contains("This catch clause is unreachable; an earlier catch clause already catches it", error.Message);
    }

    [Fact]
    public void Catch_AfterFilteredSameType_IsReachable()
    {
        var source = WriteTempSource("""
            import System;

            func main()
            {
                try { throw Exception::new("x"); }
                catch (e: Exception) when (e.Message == "a") { }
                catch (e: Exception) { }
            }
            """);

        Assert.NotNull(CompilerRunner.Compile(source));
    }

    [Theory]
    [InlineData("when", "Expected '(' after 'when'")]
    [InlineData("when ()", "Expected a filter expression after 'when'")]
    [InlineData("when (e.Message == \"x\"", "Expected ')' after the filter expression")]
    public void WhenFilter_SyntaxErrorIsReportedByTheCompiler(string filter, string expected)
    {
        var source = WriteTempSource($$"""
            import System;

            func main()
            {
                try { throw Exception::new("x"); }
                catch (e: Exception) {{filter}} { }
            }
            """);

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(source));
        Assert.Contains(expected, error.Message);
    }

    // CLR filter regions have no catch type, so the filter IL checks the type itself and ends with `endfilter`.
    [Fact]
    public void WhenFilter_EmitsAClrFilterRegionWithEndfilter()
    {
        var method = CompilerRunner.ProgramGlobals(Exceptions.Value)
            .GetMethod("whenMatches", BindingFlags.Public | BindingFlags.Static)!;
        var body = method.GetMethodBody()!;
        var il = body.GetILAsByteArray()!;
        var filters = body.ExceptionHandlingClauses
            .Where(clause => clause.Flags == ExceptionHandlingClauseOptions.Filter)
            .ToList();

        Assert.Equal(2, filters.Count);
        foreach (var filter in filters)
        {
            Assert.True(filter.FilterOffset < filter.HandlerOffset);
            var region = il[filter.FilterOffset..filter.HandlerOffset];
            Assert.Contains(Enumerable.Range(0, region.Length - 1),
                index => region[index] == 0xFE && region[index + 1] == 0x11);
        }
    }

    private static string WriteTempSource(string source)
    {
        var path = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, source);
        return path;
    }

    // A string is not an exception any more: `throw "text"` and `throw 42` are errors, and the message of an exception is
    // written with its constructor.
    [Theory]
    [InlineData("throw 42;")]
    [InlineData("throw \"text\";")]
    public void Throw_OfAValueThatIsNotAnExceptionIsAnError(string statement)
    {
        var source = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, $"func main()\n{{\n    {statement}\n}}\n");

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(source));
        Assert.Contains("derives from System.Exception", error.Message);
    }

    [Fact]
    public void LinqMethods_AreCalledOnAnArray()
    {
        Assert.Equal(6, Call(Linq.Value, "arraySum", ImmutableArray.Create(1, 2, 3)));
    }

    [Fact]
    public void Implement_OnAForeignType_IsCalledLikeAMember()
    {
        Assert.Equal("AB", Call(Extensions.Value, "shout"));
        Assert.Equal("-x-", Call(Extensions.Value, "around"));
    }

    [Fact]
    public void Implement_OnAGenericForeignType_InfersTheTypeParameters()
    {
        Assert.Equal(2001, Call(Extensions.Value, "swapped"));
    }

    [Fact]
    public void Implement_OnATypeAlias_AddsTheMembers()
    {
        Assert.Equal(42, Call(Extensions.Value, "doubled"));
    }

    // C# sees the holder as a static class of extension methods, with the receiver as the first parameter.
    [Fact]
    public void ExtensionMethods_AreMarkedLikeCSharpOnes()
    {
        var holder = Extensions.Value.GetTypes().Single(type => type.Name == "StringExtensions");
        var method = holder.GetMethod("Shout")!;

        Assert.True(holder.IsAbstract && holder.IsSealed);
        Assert.True(method.IsStatic);
        Assert.Equal(typeof(string), method.GetParameters()[0].ParameterType);
        Assert.Equal("AB", method.Invoke(null, ["ab"]));
        Assert.Contains(method.CustomAttributes,
            attribute => attribute.AttributeType == typeof(System.Runtime.CompilerServices.ExtensionAttribute));
    }

    // An attribute class of the same compilation is complete when an attribute reads it, even if it is declared after
    // the type carrying the attribute, and an enum constant such as `AttributeTargets::Class` is written as its raw value.
    private static readonly Lazy<Assembly> AttributeClasses = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "attribute-classes.scs")],
        "--root-namespace", "AttributeClassesOut")));

    [Fact]
    public void Attribute_OfAClassDeclaredLater_IsWritten()
    {
        var early = AttributeClasses.Value.GetTypes().Single(type => type.Name == "Early");
        var attribute = early.GetCustomAttributesData().Single(data => data.AttributeType.Name == "MarkedAttribute");

        Assert.Equal("first", attribute.ConstructorArguments[0].Value);
    }

    [Fact]
    public void Attribute_WithTypeAlias_IsWritten()
    {
        var aliased = AttributeClasses.Value.GetTypes().Single(type => type.Name == "Aliased");
        var attribute = aliased.GetCustomAttributesData().Single(data => data.AttributeType.Name == "MarkedAttribute");

        Assert.Equal("aliased", attribute.ConstructorArguments[0].Value);
    }

    [Fact]
    public void Attribute_WithAnEnumConstant_WritesTheRawValue()
    {
        var late = AttributeClasses.Value.GetTypes().Single(type => type.Name == "Late");
        var usage = late.GetCustomAttribute<AttributeUsageAttribute>()!;

        Assert.Equal(AttributeTargets.Class, usage.ValidOn);
    }

    [Fact]
    public void Attribute_WithAnAliasedEnumConstant_WritesTheRawValue()
    {
        var aliased = AttributeClasses.Value.GetTypes().Single(type => type.Name == "AliasedEnum");
        var usage = aliased.GetCustomAttribute<AttributeUsageAttribute>()!;

        Assert.Equal(AttributeTargets.Class, usage.ValidOn);
    }

    // `~` flips every bit of an integer and keeps its type, and an operator `bitwise_not` of a type is used first.
    private static readonly Lazy<Assembly> BitwiseNot = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "bitwise-not.scs")],
        "--root-namespace", "BitwiseNotOut")));

    [Theory]
    [InlineData("notI32", 5, -6)]
    [InlineData("notI64", 5L, -6L)]
    [InlineData("notU32", 5u, 4294967290u)]
    [InlineData("notU8", (byte)5, (byte)250)]
    public void BitwiseNot_OfAnInteger_FlipsEveryBit(string function, object argument, object expected)
    {
        Assert.Equal(expected, Call(BitwiseNot.Value, function, argument));
    }

    [Fact]
    public void BitwiseNot_OfAType_CallsItsOperator()
    {
        var flags = Activator.CreateInstance(BitwiseNot.Value.GetTypes().Single(type => type.Name == "Flags"), 7)!;

        Assert.Equal(-100, Call(BitwiseNot.Value, "notFlags", flags));
    }

    [Fact]
    public void LogicalNot_OfABool_StaysABool()
    {
        Assert.Equal(false, Call(BitwiseNot.Value, "notBool", true));
    }

    // Every reference fits `obj`, a `string` as well as a class, and the value keeps its runtime type. A number is boxed.
    private static readonly Lazy<Assembly> ObjectAssignment = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "object-assignment.scs")],
        "--root-namespace", "ObjectAssignOut")));

    [Fact]
    public void Object_AcceptsAString_AndKeepsItsText()
    {
        Assert.Equal("hi", Call(ObjectAssignment.Value, "asObject", "hi"));
    }

    [Fact]
    public void Object_AcceptsANumber_AsABox()
    {
        Assert.Equal(42, Call(ObjectAssignment.Value, "boxedNumber"));
    }

    [Fact]
    public void Object_AcceptsAClass_KeepingItsType()
    {
        var box = Activator.CreateInstance(ObjectAssignment.Value.GetTypes().Single(type => type.Name == "Box"))!;

        Assert.Same(box, Call(ObjectAssignment.Value, "boxedBox", box));
    }

    // `implement i32` puts its functions into a holder named after the primitive, so `x.Doubled()` works on an integer.
    private static readonly Lazy<Assembly> PrimitiveExtensions = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "primitive-extensions.scs")],
        "--root-namespace", "PrimitiveExtensionsOut")));

    [Fact]
    public void Implement_OnAPrimitive_IsCalledLikeAMember()
    {
        Assert.Equal(42, Call(PrimitiveExtensions.Value, "doubled", 21));
    }

    // `Type::Name(value)` calls an extension method through the type, with the value as its first argument.
    private static readonly Lazy<Assembly> StaticExtensionCall = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "static-extension-call.scs")],
        "--root-namespace", "StaticExtensionCallOut")));

    [Fact]
    public void StaticCall_OfAnExtensionThroughTheType_PassesTheValueAsReceiver()
    {
        Assert.Equal("AB", Call(StaticExtensionCall.Value, "shoutStatic", "ab"));
    }

    // An extension is in scope only when its namespace is imported. Without the import the member is not found.
    [Fact]
    public void Extension_WithoutAnImport_IsNotFound()
    {
        var holder = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(holder, "module Hidden.Holder;\n\nimplement System.String {\n    func Shout() -> string {\n"
                                  + "        return self.ToUpper();\n    }\n}\n");
        var user = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(user, "import System;\n\nfunc main() {\n    let s = \"ab\".Shout();\n}\n");

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([holder, user],
            "--root-namespace", "HiddenOut"));
        Assert.Contains("No matching member 'Shout'", error.Message);
    }

    // Two extensions in scope that both fit the receiver are an error, not a silent choice of the first one.
    [Fact]
    public void Extension_WhenTwoFit_IsAnAmbiguityError()
    {
        var first = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(first, "module Amb.A;\n\nimplement System.String {\n    func Twice() -> string {\n"
                                 + "        return self + self;\n    }\n}\n");
        var second = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(second, "module Amb.B;\n\nimplement System.String {\n    func Twice() -> string {\n"
                                  + "        return self + \"!\";\n    }\n}\n");
        var user = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(user, "import System;\nimport Amb.A;\nimport Amb.B;\n\nfunc main() {\n    let s = \"ab\".Twice();\n}\n");

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([first, second, user],
            "--root-namespace", "AmbiguousOut"));
        Assert.Contains("Ambiguous extension method 'Twice'", error.Message);
    }

    private static readonly Lazy<Assembly> StringEnumMatch = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "string-enum-match.scs")],
        "--root-namespace", "StringEnumMatchOut")));

    [Fact]
    public void StringEnum_ParseReturnsTheMemberWithThatText()
    {
        var color = CompilerRunner.ProgramGlobals(StringEnumMatch.Value)
            .GetMethod("parsed", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;

        Assert.Equal("green", color.GetType().GetField("Value")!.GetValue(color));
    }

    [Fact]
    public void StringEnum_MatchPicksTheRedArm()
    {
        Assert.Equal(1, Call(StringEnumMatch.Value, "matchRed"));
    }

    [Fact]
    public void StringEnum_MatchPicksTheGreenArm()
    {
        Assert.Equal(2, Call(StringEnumMatch.Value, "matchGreen"));
    }

    [Fact]
    public void StringEnum_MatchWithAnArmPerCase_NeedsNoCatchAll()
    {
        Assert.Equal(2, Call(StringEnumMatch.Value, "matchExhaustive"));
    }

    [Fact]
    public void StringEnum_MatchMissingACase_IsReported()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "string-enum-not-exhaustive.scs");
        var error = Assert.ThrowsAny<Exception>(() =>
            CompilerRunner.CompileWith([path], "--root-namespace", "StringEnumNotExhaustiveOut"));
        Assert.Contains("missing values: Green", error.Message);
    }

    [Fact]
    public void StringEnum_CaseIndexIsItsPositionInTheDeclaration()
    {
        Assert.Equal(1, Call(StringEnumMatch.Value, "greenIndex"));
    }

    [Fact]
    public void StringEnum_IntConvertsToTheCaseAtThatIndex()
    {
        var color = CompilerRunner.ProgramGlobals(StringEnumMatch.Value)
            .GetMethod("fromInt", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;

        Assert.Equal("green", color.GetType().GetField("Value")!.GetValue(color));
    }

    [Fact]
    public void StringEnum_ParseOfUnknownText_Throws()
    {
        var method = CompilerRunner.ProgramGlobals(StringEnumMatch.Value)
            .GetMethod("parseUnknown", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Throws<TargetInvocationException>(() => method.Invoke(null, null));
    }

    // The base library declares units such as `A` and `B`. An `implement` block still takes these names as the type
    // parameters of the extension.
    [Fact]
    public void TypeParameterNamedLikeABaseUnit_StaysATypeParameter()
    {
        var source = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            implement System.ValueTuple<A, B> {
                func Swap() -> (B, A) { return (self.Item2, self.Item1); }
            }

            func swapped() -> i32 { let flipped = (1, 20).Swap(); return flipped.Item1; }
            func main() { }
            """);

        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([source, .. CompilerRunner.BaseLibrarySources]));

        Assert.Equal(20, Call(assembly, "swapped"));
    }

    [Fact]
    public void Tuples_GetDeconstructFromTheBaseLibrary()
    {
        Assert.Equal(34, Call(TupleDeconstruction.Value, "deconstructValueTuple"));
        Assert.Equal("x5", Call(TupleDeconstruction.Value, "deconstructTuple"));
        Assert.Equal(34, Call(TupleDeconstruction.Value, "deconstructByHand"));
        Assert.Equal(21, Call(TupleDeconstruction.Value, "deconstructTriple"));
        Assert.Equal(36, Call(TupleDeconstruction.Value, "deconstructEight"));
    }
}
