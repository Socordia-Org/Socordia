using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class FeatureTests
{
    private static Type FindType(Assembly asm, string name) =>
        asm.GetTypes().Single(t => t.FullName!.EndsWith("." + name) || t.FullName == name);

    // A dotted module name with more than two parts must be accepted as the namespace of the unit declarations.
    [Fact]
    public void DottedModuleName_WithThreeParts_Compiles()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "module-dotted.scs");

        var dll = CompilerRunner.Compile(source, null, null, null);

        Assert.True(File.Exists(dll));
    }

    // A plain number added to or subtracted from a unit keeps the unit and is read in that unit.
    [Fact]
    public void UnitOffset_WithNumber_KeepsUnit()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit_offset.scs")));
        var globals = FindType(asm, "Globals");
        var unit = FindType(asm, "K");

        double RawOf(string method)
        {
            var result = globals.GetMethod(method)!.Invoke(null, null)!;
            return (double)unit.GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(result)!;
        }

        Assert.Equal(27.0, RawOf("offsetInt"));
        Assert.Equal(26.85, RawOf("offsetFloat"), 10);
        Assert.Equal(310.0, RawOf("offsetPlus"));
    }

    // A unit group declares its base unit, so a value in another unit of the group is converted to that base unit.
    [Fact]
    public void UnitGroup_ConvertsToBaseUnit()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit_group.scs")));
        var globals = FindType(asm, "Globals");
        var unit = FindType(asm, "G");

        var result = globals.GetMethod("fromKilograms")!.Invoke(null, null)!;
        var raw = (double)unit.GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(result)!;

        Assert.Equal(2000.0, raw, 10);
    }

    // The variable of a for loop is only visible in that loop, so two loops may name it the same.
    [Fact]
    public void ForLoopVariable_IsScopedToItsLoop()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "for-variable-scope.scs")));
        var globals = FindType(asm, "Globals");

        Assert.Equal(15, globals.GetMethod("twoLoops")!.Invoke(null, null));
        Assert.Equal(6, globals.GetMethod("twoCollectionLoops")!.Invoke(null, null));
    }

    // `print` of a unit value prints its number. The overload is chosen for that number, not for the first one with a
    // single parameter, which would be `Write(bool)` and not match the unit.
    [Fact]
    public void Print_OfAUnitValue_PrintsItsNumber()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit_print.scs")));
        var globals = FindType(asm, "Globals");

        var output = new StringWriter();
        var original = Console.Out;
        Console.SetOut(output);
        try
        {
            globals.GetMethod("show")!.Invoke(null, null);
        }
        finally
        {
            Console.SetOut(original);
        }

        Assert.Equal("5", output.ToString().Trim());
    }

    // Celsius and Fahrenheit are offset scales: converting to kelvin adds or subtracts 273.15 or 32 first.
    [Fact]
    public void Temperature_ConvertsOffsetScalesToKelvin()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "temperature.scs")));
        var globals = FindType(asm, "Globals");
        var unit = FindType(asm, "K");

        double RawOf(string method)
        {
            var result = globals.GetMethod(method)!.Invoke(null, null)!;
            return (double)unit.GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(result)!;
        }

        Assert.Equal(273.15, RawOf("zeroCelsiusInKelvin"), 10);
        Assert.Equal(373.15, RawOf("boilingFahrenheitInKelvin"), 10);
    }

    // out parameters must write the caller's variable.
    [Fact]
    public void OutParameter_WritesCallerVariable()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "out_param.scs")));
        var setFive = FindType(asm, "Globals").GetMethod("setFive")!;

        var args = new object?[] { 0 };
        setFive.Invoke(null, args);

        Assert.Equal(5, args[0]);
    }

    // A parameter with a default may be left out at the call site, and the default is used then.
    [Fact]
    public void DefaultArgument_IsAppliedAtTheCallSite()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "func-default-value.scs")));
        var globals = FindType(asm, "Globals");

        Assert.Equal(105, globals.GetMethod("probe")!.Invoke(null, null));
        Assert.Equal("Hi Ada", globals.GetMethod("probeName")!.Invoke(null, null));
        Assert.Equal(6, globals.GetMethod("probeAll")!.Invoke(null, null));
    }

    // A default fills only the parameters a call leaves out; a required parameter that is missing is still an error.
    [Fact]
    public void RequiredParameter_ThatIsMissing_IsRejected()
    {
        var source = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, "func withDefault(a: i32, b: i32 = 100) -> i32 { return a + b; }\n"
                                 + "func probe() -> i32 { return withDefault(); }\n");

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("withDefault", error.Message);
    }

    // A non-void function must return the value its body produces.
    [Fact]
    public void Function_ReturnsBodyValue()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "enum_value.scs")));
        var pick = FindType(asm, "Globals").GetMethod("pick")!;

        Assert.Equal(2, pick.Invoke(null, null));
    }

    // Regression: initialized globals get their value from the type initializer.
    [Fact]
    public void GlobalVariable_AppliesInitializer()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "globals.scs")));
        var flag = FindType(asm, "Globals").GetField("myFlag", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal(true, flag.GetValue(null));
    }

    // Regression: unspecified enum values are numbered from 0.
    [Fact]
    public void Enum_MembersStartAtZero()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "enum_value.scs")));
        var color = FindType(asm, "Color");

        Assert.Equal(0, Convert.ToInt32(color.GetField("Red", BindingFlags.Public | BindingFlags.Static)!.GetRawConstantValue()));
    }

    // `none` has no value type, so an untyped variable cannot be inferred from it.
    [Fact]
    public void UntypedVariable_FromNone_IsCompilerError()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "untyped-none-let.scs");

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("Cannot infer the type of variable from none", ex.Message);
    }

    // A none value cannot be returned from a function that returns a value.
    [Fact]
    public void Return_None_FromValueFunction_IsCompilerError()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "return-none-value.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));
        Assert.Contains("Cannot return none from a function that returns a value", ex.Message);
    }

    // Adding two values of the same unit adds their raw values and keeps the unit.
    [Fact]
    public void SameUnitAddition_AddsRawValues()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit-add-same.scs")));
        var unit = FindType(asm, "Cm");
        var add = FindType(asm, "Globals").GetMethod("add")!;

        var a = Activator.CreateInstance(unit, [2.0])!;
        var b = Activator.CreateInstance(unit, [3.5])!;
        var result = add.Invoke(null, [a, b])!;

        var raw = unit.GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(result);
        Assert.Equal(5.5, raw);
    }

    // Units without a conversion rule between them cannot be combined.
    [Fact]
    public void MixedUnitAddition_WithoutRule_IsCompilerError()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "unit-mismatch-add.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));
        Assert.Contains("without a conversion rule", ex.Message);
    }

    // A unit name that is not declared is reported at the unit, so a typo does not compile silently.
    [Fact]
    public void UndefinedUnit_Typo_IsCompilerError()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "unit-undefined-typo.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));
        Assert.Contains("Unit 'kmm' is not defined", ex.Message);
    }

    // A unit declared in a referenced library must be usable from a consumer that references it.
    [Fact]
    public void ReferencedLibraryUnit_IsUsableFromConsumer()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "base-units.scs");
        var library = CompilerRunner.CompileLibrary(source, "SocordiaTestBase");
        var consumer = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "uses-base-units.scs");

        var dll = CompilerRunner.Compile(consumer, library, "SocordiaTestBase", null);

        Assert.True(File.Exists(dll));
    }

    // A conversion rule defined in a referenced library must be found and called from the consumer.
    [Fact]
    public void ConversionRuleFromReferencedLibrary_IsUsedByConsumer()
    {
        var reference = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "length-library.scs");
        var library = CompilerRunner.CompileLibrary(reference, "Socordia.Base");
        var consumer = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "converts-across-library.scs");

        var dll = CompilerRunner.Compile(consumer, library, "Socordia.Base", null);

        Assert.True(File.Exists(dll));
    }

    // Mass and time rules from the base library must also be found across the assembly boundary.
    [Fact]
    public void MassAndTimeRules_FromReferencedLibrary_AreUsedByConsumer()
    {
        var reference = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "mass-time-library.scs");
        var library = CompilerRunner.CompileLibrary(reference, "Socordia.Base");
        var consumer = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "converts-mass-time.scs");

        var dll = CompilerRunner.Compile(consumer, library, "Socordia.Base", null);

        Assert.True(File.Exists(dll));
    }

    // A wrong argument type must be reported as a clear overload error, not a NullReferenceException.
    [Fact]
    public void ArgumentMismatch_ReportsNoMatchingOverload()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "argument-mismatch.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));
        Assert.Contains("No matching overload of 'speed'", ex.Message);
    }

    // An immutable array copies into a mutable one: the copy is written and the source keeps its items.
    [Fact]
    public void ImmutableArray_CopiesToMutable()
    {
        var library = CompilerRunner.CompileWith(CompilerRunner.BaseLibrarySources, "--root-namespace", "Socordia.Base",
            "--output-type", "Library");
        var consumer = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "immutable-array-copy.scs");
        var dll = CompilerRunner.Compile(consumer, library, "Socordia.Base", null);

        // A separate load context that resolves Socordia.Base to the library, as the other base-library tests do.
        var context = new System.Runtime.Loader.AssemblyLoadContext($"copy-{Guid.NewGuid():N}", isCollectible: true);
        var baseAssembly = context.LoadFromAssemblyPath(library);
        context.Resolving += (_, name) => name.Name == "Socordia.Base" ? baseAssembly : null;
        var globals = CompilerRunner.ProgramGlobals(context.LoadFromAssemblyPath(dll));

        Assert.Equal(93, globals.GetMethod("copiedSecond")!.Invoke(null, null));
    }

    // An array literal passed to a params parameter is the params array itself.
    [Fact]
    public void ParamsWithArrayLiteral_PassesTheArray()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "params-array-literal.scs")));
        var globals = FindType(asm, "Globals");

        Assert.Equal(7, globals.GetMethod("fromLiteral")!.Invoke(null, null));
    }

    // An integer converts implicitly to `decimal` and keeps its value and sign.
    [Fact]
    public void IntegerToDecimal_ConvertsImplicitly()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "decimal-implicit.scs")));
        var globals = FindType(asm, "Globals");

        Assert.Equal(-42m, globals.GetMethod("fromInt")!.Invoke(null, null));
    }

    // `value.Name = x` on an extension property writes through its extension setter.
    [Fact]
    public void ExtensionPropertyAssignment_WritesThroughTheSetter()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "extension-property-assign.scs")));
        var globals = FindType(asm, "Globals");

        Assert.Equal("hello", globals.GetMethod("assignLabel")!.Invoke(null, null));
    }

    // An unknown name passed to print is reported once; the call is not built, so no IR verification failure follows.
    [Fact]
    public void UnknownNameArgumentToPrint_ReportsOnlyTheName()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "unknown-name-argument.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));
        Assert.Contains("nope not found", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("IRVerificationException", ex.Message, StringComparison.Ordinal);
    }

    // A match arm without an expression after `=>` is a syntax error, not a NullReferenceException in the arm.
    [Fact]
    public void MatchArmWithoutBody_ReportsASyntaxError()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "match-arm-without-body.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));
        Assert.Contains("Expected an expression after '=>' in a match arm", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("NullReferenceException", ex.Message, StringComparison.Ordinal);
    }

    // Assigning a composite unit to a different declared unit must be a clear type error, not an IR failure.
    [Fact]
    public void UnitAssignment_Mismatch_ReportsTypeMismatch()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "unit-assign-mismatch.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));
        Assert.Contains("Type mismatch", ex.Message);
        Assert.DoesNotContain("IR verification", ex.Message);
    }

    // The type of a field may be declared further down in the file, because the fields are created once every type
    // exists.
    [Fact]
    public void FieldType_DeclaredLater_IsFound()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "forward-type.scs")));
        var globals = CompilerRunner.ProgramGlobals(assembly);

        Assert.Equal(7, globals.GetMethod("innerSum", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null));
    }

    // Two declarations of one name in the same block would silently drop the second one, so the compiler reports it.
    [Fact]
    public void DeclaringANameTwice_ReportsIt()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "duplicate-declaration.scs");

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("The name 'count' is already declared", ex.Message);
    }

    // Every parameter of a function reaches its body, in order.
    [Fact]
    public void TwoParameters_BothReachBody()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "two-params.scs")));
        var add = FindType(asm, "Globals").GetMethod("add")!;

        Assert.Equal(2, add.GetParameters().Length);
        Assert.Equal(5, add.Invoke(null, [2, 3]));
    }

    // Methods the compiler generates itself carry CompilerGenerated, so tools can tell them from user code.
    [Fact]
    public void GeneratedStaticConstructor_IsCompilerGenerated()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "global-let.scs")));
        var cctor = FindType(asm, "Globals").TypeInitializer;

        Assert.NotNull(cctor);
        Assert.Contains(cctor!.GetCustomAttributesData(), a => a.AttributeType.Name == "CompilerGeneratedAttribute");
    }

    // Each conversion rule becomes a CompilerGenerated method named after the unit it produces.
    [Fact]
    public void ConversionRule_CreatesGeneratedConvertMethod()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "rule-method.scs")));
        var method = FindType(asm, "Globals").GetMethod("ConvertToCm");

        Assert.NotNull(method);
        Assert.Single(method!.GetParameters());
        Assert.Contains(method.GetCustomAttributesData(), a => a.AttributeType.Name == "CompilerGeneratedAttribute");
    }

    // Multiplying a unit by a number scales its raw value and keeps the unit.
    [Fact]
    public void UnitScalarMultiplication_ScalesRawValue()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit-scale.scs")));
        var unit = FindType(asm, "Cm");
        var scale = FindType(asm, "Globals").GetMethod("scale")!;

        var input = Activator.CreateInstance(unit, [2.5])!;
        var result = scale.Invoke(null, [input])!;

        var raw = unit.GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(result);
        Assert.Equal(250.0, raw);
    }

    // A conversion rule returns its target unit, so converting 2 m gives 200 cm.
    [Fact]
    public void ConversionRule_ConvertsToTargetUnit()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "rules-for.scs")));
        var cm = FindType(asm, "Cm");
        var m = FindType(asm, "M");
        var toCm = FindType(asm, "Globals").GetMethod("ConvertToCm")!;

        var input = Activator.CreateInstance(m, [2.0])!;
        var result = toCm.Invoke(null, [input])!;

        Assert.IsType(cm, result);
        var raw = cm.GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(result);
        Assert.Equal(200.0, raw);
    }

    // Adding different units converts the right operand with its rule, so 1 cm + 2 m is 201 cm.
    [Fact]
    public void MixedUnitAddition_ConvertsWithRule()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "mixed-unit-add.scs")));
        var cm = FindType(asm, "Cm");
        var m = FindType(asm, "M");
        var add = FindType(asm, "Globals").GetMethod("add")!;

        var a = Activator.CreateInstance(cm, [1.0])!;
        var b = Activator.CreateInstance(m, [2.0])!;
        var result = add.Invoke(null, [a, b])!;

        Assert.IsType(cm, result);
        var raw = cm.GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(result);
        Assert.Equal(201.0, raw);
    }

    // Units connected only through a middle unit convert along the chain: 1 km is 100000 cm.
    [Fact]
    public void TransitiveConversion_ChainsRulesThroughMiddleUnit()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "transitive-units.scs")));
        var cm = FindType(asm, "Cm");
        var km = FindType(asm, "Km");
        var add = FindType(asm, "Globals").GetMethod("add")!;

        var a = Activator.CreateInstance(cm, [1.0])!;
        var b = Activator.CreateInstance(km, [1.0])!;
        var result = add.Invoke(null, [a, b])!;

        var raw = cm.GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(result);
        Assert.Equal(100001.0, raw);
    }

    // `as` converts a unit to the named target unit through its rule, so 1 m as cm is 100 cm.
    [Fact]
    public void CastExpression_ConvertsToNamedUnit()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "cast-unit.scs")));
        var cm = FindType(asm, "Cm");
        var m = FindType(asm, "M");
        var toCm = FindType(asm, "Globals").GetMethod("toCm")!;

        var input = Activator.CreateInstance(m, [1.0])!;
        var result = toCm.Invoke(null, [input])!;

        Assert.IsType(cm, result);
        var raw = cm.GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(result);
        Assert.Equal(100.0, raw);
    }

    // Two units of one name multiply into their power, which is the unit the superscript names: `m * m` is `m²` (the
    // type `M2`). Different units compose with `_Times_`, the same type a literal `m*s` names.
    [Fact]
    public void MultiplyingTwoUnits_ComposesTheResultType()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit-multiply.scs")));
        var globals = FindType(asm, "Globals");

        double RawOf(Type unit, string method) => (double)unit
            .GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .GetValue(globals.GetMethod(method)!.Invoke(null, null))!;

        // `m * m` and the written `unit m²` are the one type, so both signatures name `M2`.
        var square = FindType(asm, "M2");
        Assert.Equal(6.0, RawOf(square, "areaOfTwoByThree"), 10);
        Assert.Equal(4.0, RawOf(square, "areaInSquareMetres"), 10);
        Assert.Equal(square, globals.GetMethod("areaOfTwoByThree")!.ReturnType);
        Assert.Equal(square, globals.GetMethod("areaInSquareMetres")!.ReturnType);

        var speed = FindType(asm, "M_Times_S");
        Assert.Equal(10.0, RawOf(speed, "distanceTimesTime"), 10);
    }

    // A unit name may carry a superscript, and the type that carries it keeps an ASCII name, so another language can
    // still name it: `m²` becomes `M2`.
    [Fact]
    public void SuperscriptUnit_IsEmittedWithAnAsciiTypeName()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit-superscript.scs")));

        Assert.NotNull(FindType(asm, "M"));
        Assert.Single(asm.GetTypes().Where(type => type.Name == "M2"));
    }

    // The superscript is only a convenience for reading: `m²` and `m2` are the same unit, so one declaration serves a
    // signature that names it either way.
    [Fact]
    public void SuperscriptUnit_IsTheSameUnitAsTheDigit()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit-superscript.scs")));

        var area = FindType(asm, "M2");
        var doubled = FindType(asm, "Globals").GetMethod("doubled")!;

        Assert.Equal(area, doubled.GetParameters().Single().ParameterType);
        Assert.Equal(area, doubled.ReturnType);
    }

    // A superscript belongs to a unit name. An ordinary declaration name may not carry one.
    [Fact]
    public void Superscript_InAnOrdinaryName_IsCompilerError()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "superscript-identifier.scs")));

        Assert.Contains("a superscript belongs to a unit name", ex.Message);
    }

    // A prefixed unit needs no declaration: `kW` is the prefix `k` and the unit `W`, and the type is named with the
    // written-out prefix. `mW` and `MW` stay two units although a Pascal-cased raw name would make both `MW`.
    [Fact]
    public void PrefixedUnit_NeedsNoDeclaration()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit-prefix.scs")));

        Assert.NotNull(FindType(asm, "KiloWatt"));
        Assert.NotEqual(FindType(asm, "MilliWatt"), FindType(asm, "MegaWatt"));
    }

    // The prefix is the factor of its conversion: 2 kW are 2000 W, and 2000 W are 2 kW.
    [Fact]
    public void PrefixedUnit_ConvertsThroughItsFactor()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit-prefix.scs")));
        var globals = FindType(asm, "Globals");
        var watt = FindType(asm, "W");

        double RawOf(object unit) => (double)unit.GetType()
            .GetField("value__", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(unit)!;

        var kilowatts = globals.GetMethod("kiloWattsInWatts")!.Invoke(null, null)!;
        Assert.IsType(watt, kilowatts);
        Assert.Equal(2000.0, RawOf(kilowatts), 10);

        var watts = Activator.CreateInstance(watt, [2000.0])!;
        var converted = globals.GetMethod("wattsInKiloWatts")!.Invoke(null, [watts])!;
        Assert.Equal(2.0, RawOf(converted), 10);
    }

    // A declared unit wins over the one the prefix would build: `km` stays the type `Km`, not `KiloMetre`.
    [Fact]
    public void PrefixedUnit_DeclaredUnitWins()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unit-prefix-declared.scs")));

        Assert.NotNull(FindType(asm, "Km"));
        Assert.DoesNotContain(asm.GetTypes(), type => type.Name == "KiloMetre");

        // `mm` is not declared, so the same family builds it.
        Assert.NotNull(FindType(asm, "MilliMetre"));
    }

    // Two families that would build the same prefixed type are a conflict, so the second use is reported with its
    // position instead of quietly becoming the first unit.
    [Fact]
    public void PrefixedUnit_ConflictingFamilies_IsCompilerError()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "unit-prefix-conflict.scs")));

        Assert.Contains("KiloWatt", ex.Message);
        Assert.Contains("kwatt", ex.Message);
    }
}