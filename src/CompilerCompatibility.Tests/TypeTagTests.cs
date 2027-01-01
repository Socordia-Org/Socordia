using System.Collections.Immutable;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Type tags on values (`positive even i32`, custom `tag` declarations and the standard tags of Socordia.Base).
public class TypeTagTests
{
    private static readonly Lazy<string> BaseLibrary = new(() =>
        CompilerRunner.CompileWith(CompilerRunner.BaseLibrarySources, "--root-namespace", "Socordia.Base",
            "--output-type", "Library"));

    // Loaded once into a context of its own, so it never clashes with a base library another test loads into the default
    // context.
    private static readonly Lazy<Assembly> LoadedBaseLibrary = new(() =>
        new System.Runtime.Loader.AssemblyLoadContext($"base-{Guid.NewGuid():N}", isCollectible: true)
            .LoadFromAssemblyPath(BaseLibrary.Value));

    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }

    private static Assembly CompileProgram(string text)
    {
        var dll = CompilerRunner.CompileWith([Source(text)], "--reference", BaseLibrary.Value);
        return Assembly.LoadFrom(dll);
    }

    // Loads the program into a context that also holds the base library, so a tag of `Socordia.Base` resolves when the
    // program's types are read. The default context cannot resolve it.
    private static Assembly CompileProgramWithBaseLibrary(string text)
    {
        var dll = CompilerRunner.CompileWith([Source(text)], "--reference", BaseLibrary.Value);
        var context = new System.Runtime.Loader.AssemblyLoadContext($"tags-{Guid.NewGuid():N}", isCollectible: false);
        context.LoadFromAssemblyPath(BaseLibrary.Value);
        return context.LoadFromAssemblyPath(dll);
    }

    private static Type GlobalsOf(Assembly assembly) =>
        CompilerRunner.ProgramGlobals(assembly);

    private static MethodInfo Method(Type globals, string name) =>
        globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!;

    private static Exception CompileError(string text)
    {
        var error = Assert.ThrowsAny<Exception>(() =>
            CompilerRunner.CompileWith([Source(text)], "--reference", BaseLibrary.Value));
        return error;
    }

    [Fact]
    public void StandardTags_AcceptValidConstants()
    {
        var asm = CompileProgram("""
            func main() {
                let retries: non_negative i32 = 3;
                let batch: positive even i32 = 8;
                let order: even positive i32 = batch;
                let fewer: even i32 = order;
                let plain: i32 = fewer;
                let finiteValue: finite positive f64 = 1.5;
                let text: non_empty string = "x";
                let blank: empty string = "";
                let absent: empty string = none;
                let value: notnull i32 = 5;
            }
            """);

        Assert.NotNull(GlobalsOf(asm));
    }

    [Fact]
    public void CallWithViolatingConstant_IsCheckedAtRuntime()
    {
        var asm = CompileProgram("""
            func divide(value: i32, divisor: non_zero i32) -> i32 { return value / divisor; }
            func main() { }
            """);
        var divide = Method(GlobalsOf(asm), "divide");

        var thrown = Assert.Throws<TargetInvocationException>(() => divide.Invoke(null, [12, 0]));
        Assert.IsType<ArgumentOutOfRangeException>(thrown.InnerException);
    }

    [Fact]
    public void VariableWithViolatingConstant_IsCheckedAtRuntime()
    {
        var asm = CompileProgram("""
            func main() { }
            func store() { let x: non_negative i32 = 0 - 1; }
            """);

        var thrown = Assert.Throws<TargetInvocationException>(() => Method(GlobalsOf(asm), "store").Invoke(null, []));
        Assert.IsType<InvalidOperationException>(thrown.InnerException);
    }

    [Fact]
    public void ReturnWithViolatingConstant_IsCheckedAtUseNotAtReturn()
    {
        var asm = CompileProgram("""
            func f() -> positive i32 { return 0 - 1; }
            func main() { }
            """);
        Assert.NotNull(GlobalsOf(asm));

        var use = CompileProgram("""
            func f() -> positive i32 { return 0 - 1; }
            func useIt() { let p: positive i32 = f(); }
            func main() { }
            """);

        var thrown = Assert.Throws<TargetInvocationException>(() => Method(GlobalsOf(use), "useIt").Invoke(null, []));
        Assert.IsType<InvalidOperationException>(thrown.InnerException);
    }

    [Fact]
    public void ArrayTag_AppliesToTheArrayNotItsElements()
    {
        var error = CompileError("""
            func main() { let values: non_zero i32[] = [1, 2]; }
            """);

        Assert.Contains("does not apply", error.Message);
    }

    [Fact]
    public void ReturnWithValidConstant_Compiles()
    {
        var asm = CompileProgram("""
            func default_scale() -> finite positive f32 { return 1.5; }
            func main() { }
            """);

        Assert.NotNull(GlobalsOf(asm));
    }

    [Fact]
    public void NonEmptyTag_RejectsEmptyStringAtRuntime()
    {
        var asm = CompileProgram("""
            func requireText(text: non_empty string) { }
            func main() { }
            """);
        var requireText = Method(GlobalsOf(asm), "requireText");

        var thrown = Assert.Throws<TargetInvocationException>(() => requireText.Invoke(null, [""]));
        Assert.IsType<ArgumentException>(thrown.InnerException);
    }

    [Fact]
    public void EmptyTag_RejectsNonEmptyStringAtRuntime()
    {
        var asm = CompileProgram("""
            func requireBlank(text: empty string) { }
            func main() { }
            """);
        var requireBlank = Method(GlobalsOf(asm), "requireBlank");

        var thrown = Assert.Throws<TargetInvocationException>(() => requireBlank.Invoke(null, ["x"]));
        Assert.IsType<ArgumentException>(thrown.InnerException);
    }

    [Fact]
    public void EmptyTag_AcceptsEmptyAndAbsentString()
    {
        var asm = CompileProgram("""
            func main() {
                let blank: empty string = "";
                let absent: empty string = none;
            }
            """);

        Assert.NotNull(GlobalsOf(asm));
    }

    [Fact]
    public void EvenTag_RejectsOddValueAtRuntime()
    {
        var asm = CompileProgram("""
            func requireEven(n: even i32) { }
            func main() { }
            """);
        var requireEven = Method(GlobalsOf(asm), "requireEven");

        requireEven.Invoke(null, [4]);
        var thrown = Assert.Throws<TargetInvocationException>(() => requireEven.Invoke(null, [3]));
        Assert.IsType<ArgumentException>(thrown.InnerException);
    }

    [Fact]
    public void DuplicateTag_IsCompileError()
    {
        var error = CompileError("""
            func main() { let n: even even i32 = 8; }
            """);

        Assert.Contains("Duplicate tag 'even'", error.Message);
    }

    [Fact]
    public void UnknownTag_IsCompileError()
    {
        var error = CompileError("""
            func main() { let n: missing i32 = 3; }
            """);

        Assert.Contains("Unknown tag 'missing'", error.Message);
    }

    [Fact]
    public void TagOnWrongBaseType_IsCompileError()
    {
        var error = CompileError("""
            func main() { let n: even f64 = 1.0; }
            """);

        Assert.Contains("Tag 'even' does not apply", error.Message);
    }

    [Fact]
    public void CustomTag_AcceptsValueInRangeAndRejectsOutsideAtRuntime()
    {
        var asm = CompileProgram("""
            tag port(value: i32) where value >= 1 && value <= 65535;
            func requirePort(p: port i32) -> i32 { return p; }
            func main() { }
            """);
        var requirePort = Method(GlobalsOf(asm), "requirePort");

        Assert.Equal(8080, requirePort.Invoke(null, [8080]));
        var thrown = Assert.Throws<TargetInvocationException>(() => requirePort.Invoke(null, [70000]));
        Assert.IsType<ArgumentException>(thrown.InnerException);
    }

    [Fact]
    public void TagDeclaration_EmitsTypeWithAttribute()
    {
        var asm = CompileProgram("""
            tag port(value: i32) where value >= 1 && value <= 65535;
            func main() { }
            """);

        var tagType = asm.GetTypes().Single(type => type.Name == "TagPort");
        var attribute = tagType.GetCustomAttributesData()
            .Single(data => data.AttributeType.Name == "TagAttribute");

        var arguments = attribute.ConstructorArguments.Select(argument => argument.Value as string).ToArray();
        Assert.Equal(["port", "i32", "value", ""], arguments);

        var evaluate = tagType.GetMethod("Evaluate", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(evaluate);
        Assert.Equal(true, evaluate.Invoke(null, [8080]));
        Assert.Equal(false, evaluate.Invoke(null, [70000]));
    }

    // `@Map` is written once per mapping, so a class carries several of them, each with its source and target.
    [Fact]
    public void MapAttribute_CanBeRepeatedOnOneClass()
    {
        var dll = CompilerRunner.CompileWith([Source("""
            import Socordia.Base.Attributes;

            @Map("Address.City", "City")
            @Map("Name", "FullName")
            public class PersonDto { }

            func main() { }
            """)], "--reference", BaseLibrary.Value);

        // The program and the base library share one context, so the attribute type of the library resolves.
        var context = new System.Runtime.Loader.AssemblyLoadContext($"map-{Guid.NewGuid():N}", isCollectible: false);
        context.LoadFromAssemblyPath(BaseLibrary.Value);
        var asm = context.LoadFromAssemblyPath(dll);

        var dto = asm.GetTypes().Single(type => type.Name == "PersonDto");
        var mappings = dto.GetCustomAttributesData()
            .Where(data => data.AttributeType.Name == "MapAttribute")
            .Select(data => (Source: (string?)data.ConstructorArguments[0].Value,
                Target: (string?)data.ConstructorArguments[1].Value))
            .ToList();

        Assert.Equal([("Address.City", "City"), ("Name", "FullName")], mappings);
    }

    // A mixin reads the source and target of each `@Map` of a class from the base library on its own.
    [Fact]
    public void MapAttribute_MixinReadsEachMapping()
    {
        var asm = CompileProgramWithBaseLibrary("""
            import Socordia.Base.Attributes;

            public mixin Mappings for class
            {
                $attributes(where: $attributeText.Contains("Map")) { let Source$index: bool; }
                $attributes(where: $arg0 == "Address.City") { let City$index: bool; }
                $attributes(where: $arg1 == "FullName") { let Full$index: bool; }
            }

            @Map("Address.City", "City")
            @Map("Name", "FullName")
            public class PersonDto includes Mappings { }

            func main() { }
            """);

        var dto = asm.GetTypes().Single(type => type.Name == "PersonDto");
        var names = dto.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                                  | System.Reflection.BindingFlags.Instance).Select(field => field.Name).ToList();

        // `$index` counts the attributes that pass the filter, so each mapping's `where` clause yields its own index.
        Assert.Equal(["City0", "Full0", "Source0", "Source1"], names.Order().ToList());
    }

    [Fact]
    public void GenericTagDeclaration_EmitsTypeParametersAndEvaluate()
    {
        var asm = CompileProgram("""
            tag filled<T>(value: System.Collections.Generic.IList<T>) where value.Count > 0;
            func main() { }
            """);

        var tagType = asm.GetTypes().Single(type => type.Name == "TagFilled");
        var attribute = tagType.GetCustomAttributesData()
            .Single(data => data.AttributeType.Name == "TagAttribute");

        var arguments = attribute.ConstructorArguments.Select(argument => argument.Value as string).ToArray();
        Assert.Equal("filled", arguments[0]);
        Assert.EndsWith("IList<T>", arguments[1]);
        Assert.Equal("value", arguments[2]);
        Assert.Equal("T", arguments[3]);

        var evaluate = tagType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method => method.Name == "Evaluate");
        Assert.True(evaluate.IsGenericMethod);
        Assert.Equal(["T"], evaluate.GetGenericArguments().Select(argument => argument.Name).ToArray());
    }

    [Fact]
    public void SystemLinq_IsReferencedByDefault()
    {
        var asm = CompileProgram("""
            import System.Linq;
            import System.Collections.Generic;

            func hasItems(items: List<i32>) -> bool { return Enumerable::Any<i32>(items); }
            func main() { }
            """);

        var hasItems = Method(GlobalsOf(asm), "hasItems");
        Assert.True((bool)hasItems.Invoke(null, [new List<int> { 1 }])!);
        Assert.False((bool)hasItems.Invoke(null, [new List<int>()])!);
    }

    [Fact]
    public void StandardTags_AreEmittedInBaseLibrary()
    {
        var library = LoadedBaseLibrary.Value;
        var names = library.GetTypes()
            .Where(type => type.GetCustomAttributesData()
                .Any(data => data.AttributeType.Name == "TagAttribute"))
            .Select(type => type.Name)
            .ToHashSet();

        Assert.Contains("TagNonZero", names);
        Assert.Contains("TagPositive", names);
        Assert.Contains("TagNonEmpty", names);
        Assert.Contains("TagEmpty", names);
        Assert.Contains("TagNotEmpty", names);
        Assert.Contains("TagNotnull", names);
    }

    [Fact]
    public void VariableRuntimeViolation_ThrowsInvalidOperationException()
    {
        var asm = CompileProgram("""
            func check(target: i32) { let y: non_negative i32 = target; }
            func main() { }
            """);
        var check = Method(GlobalsOf(asm), "check");

        check.Invoke(null, [3]);

        var thrown = Assert.Throws<TargetInvocationException>(() => check.Invoke(null, [-1]));
        var exception = Assert.IsType<InvalidOperationException>(thrown.InnerException);
        Assert.Contains("Variable 'y' violates tag 'non_negative'", exception.Message);
    }

    [Fact]
    public void ParameterRuntimeViolation_UsesThrowHelper()
    {
        var asm = CompileProgram("""
            func divide(value: i32, divisor: non_zero i32) -> i32 { return value / divisor; }
            func main() { }
            """);
        var divide = Method(GlobalsOf(asm), "divide");

        Assert.Equal(4, divide.Invoke(null, [12, 3]));

        var thrown = Assert.Throws<TargetInvocationException>(() => divide.Invoke(null, [12, 0]));
        Assert.IsType<ArgumentOutOfRangeException>(thrown.InnerException);
    }

    [Fact]
    public void ParameterRuntimeViolationWithoutHelper_ThrowsArgumentException()
    {
        var asm = CompileProgram("""
            func check(x: even i32) -> i32 { return x; }
            func main() { }
            """);
        var check = Method(GlobalsOf(asm), "check");

        Assert.Equal(2, check.Invoke(null, [2]));

        var thrown = Assert.Throws<TargetInvocationException>(() => check.Invoke(null, [3]));
        var exception = Assert.IsType<ArgumentException>(thrown.InnerException);
        Assert.Contains("Parameter 'x' of function 'check' violates tag 'even'", exception.Message);
    }

    [Fact]
    public void CustomTagRuntimeViolation_ThrowsPerContext()
    {
        var asm = CompileProgram("""
            tag port(value: i32) where value >= 1 && value <= 65535;
            func checkParameter(p: port i32) -> i32 { return p; }
            func checkVariable(target: i32) { let p: port i32 = target; }
            func main() { }
            """);
        var globals = GlobalsOf(asm);
        var checkParameter = Method(globals, "checkParameter");
        var checkVariable = Method(globals, "checkVariable");

        Assert.Equal(8080, checkParameter.Invoke(null, [8080]));
        checkVariable.Invoke(null, [8080]);

        var parameterThrown = Assert.Throws<TargetInvocationException>(() => checkParameter.Invoke(null, [70000]));
        var parameterException = Assert.IsType<ArgumentException>(parameterThrown.InnerException);
        Assert.Contains("Parameter 'p' of function 'checkParameter' violates tag 'port'",
            parameterException.Message);

        var variableThrown = Assert.Throws<TargetInvocationException>(() => checkVariable.Invoke(null, [70000]));
        var variableException = Assert.IsType<InvalidOperationException>(variableThrown.InnerException);
        Assert.Contains("Variable 'p' violates tag 'port'", variableException.Message);
    }

    [Fact]
    public void FloatTags_RejectNaN()
    {
        var asm = CompileProgram("""
            func checkPositive(x: positive f64) -> f64 { return x; }
            func checkNonZero(x: f64) { let y: non_zero f64 = x; }
            func main() { }
            """);
        var globals = GlobalsOf(asm);
        var checkPositive = Method(globals, "checkPositive");
        var checkNonZero = Method(globals, "checkNonZero");

        var positiveThrown = Assert.Throws<TargetInvocationException>(() => checkPositive.Invoke(null, [double.NaN]));
        Assert.IsType<ArgumentOutOfRangeException>(positiveThrown.InnerException);

        var nonZeroThrown = Assert.Throws<TargetInvocationException>(() => checkNonZero.Invoke(null, [double.NaN]));
        Assert.IsType<InvalidOperationException>(nonZeroThrown.InnerException);

        var negativeZeroThrown = Assert.Throws<TargetInvocationException>(() => checkNonZero.Invoke(null, [-0.0]));
        Assert.IsType<InvalidOperationException>(negativeZeroThrown.InnerException);
    }

    [Fact]
    public void CollectionTags_CheckGenericListAndArray()
    {
        var asm = CompileProgramWithBaseLibrary("""
            import System.Collections.Generic;
            func requireNotEmptyList(items: not_empty List<i32>) -> i32 { return items.Count; }
            func requireEmptyList(items: empty List<i32>) -> i32 { return items.Count; }
            func requireNotEmptyArray(items: not_empty i32[]) -> i32 { return items.Length; }
            func requireEmptyArray(items: empty i32[]) -> i32 { return items.Length; }
            func main() { }
            """);
        var globals = GlobalsOf(asm);
        var requireNotEmptyList = Method(globals, "requireNotEmptyList");
        var requireEmptyList = Method(globals, "requireEmptyList");
        var requireNotEmptyArray = Method(globals, "requireNotEmptyArray");
        var requireEmptyArray = Method(globals, "requireEmptyArray");

        Assert.Equal(1, requireNotEmptyList.Invoke(null, [new List<int> { 1 }]));
        var notEmptyListThrown = Assert.Throws<TargetInvocationException>(() =>
            requireNotEmptyList.Invoke(null, [new List<int>()]));
        Assert.IsType<ArgumentException>(notEmptyListThrown.InnerException);

        Assert.Equal(0, requireEmptyList.Invoke(null, [new List<int>()]));
        var emptyListThrown = Assert.Throws<TargetInvocationException>(() =>
            requireEmptyList.Invoke(null, [new List<int> { 1 }]));
        Assert.IsType<ArgumentException>(emptyListThrown.InnerException);

        Assert.Equal(2, requireNotEmptyArray.Invoke(null, [ImmutableArray.Create(1, 2)]));
        var notEmptyArrayThrown = Assert.Throws<TargetInvocationException>(() =>
            requireNotEmptyArray.Invoke(null, [ImmutableArray<int>.Empty]));
        Assert.IsType<ArgumentException>(notEmptyArrayThrown.InnerException);

        Assert.Equal(0, requireEmptyArray.Invoke(null, [ImmutableArray<int>.Empty]));
        var emptyArrayThrown = Assert.Throws<TargetInvocationException>(() =>
            requireEmptyArray.Invoke(null, [ImmutableArray.Create(1, 2)]));
        Assert.IsType<ArgumentException>(emptyArrayThrown.InnerException);
    }

    [Fact]
    public void CollectionTags_CheckConcreteCollections()
    {
        var asm = CompileProgramWithBaseLibrary("""
            func requireNotEmptyList(items: not_empty System.Collections.ArrayList) -> i32 { return items.Count; }
            func requireEmptyList(items: empty System.Collections.ArrayList) -> i32 { return items.Count; }
            func main() { }
            """);
        var globals = GlobalsOf(asm);
        var requireNotEmptyList = Method(globals, "requireNotEmptyList");
        var requireEmptyList = Method(globals, "requireEmptyList");

        var full = new System.Collections.ArrayList { 1 };
        var empty = new System.Collections.ArrayList();

        Assert.Equal(1, requireNotEmptyList.Invoke(null, [full]));
        var notEmptyThrown = Assert.Throws<TargetInvocationException>(() => requireNotEmptyList.Invoke(null, [empty]));
        Assert.IsType<ArgumentException>(notEmptyThrown.InnerException);

        Assert.Equal(0, requireEmptyList.Invoke(null, [empty]));
        var emptyThrown = Assert.Throws<TargetInvocationException>(() => requireEmptyList.Invoke(null, [full]));
        Assert.IsType<ArgumentException>(emptyThrown.InnerException);
    }

    [Fact]
    public void EmptyTagRuntimeViolation_ThrowsPerContext()
    {
        var asm = CompileProgram("""
            func requireEmpty(text: empty string) { }
            func checkVariable(source: string) { let text: empty string = source; }
            func main() { }
            """);
        var globals = GlobalsOf(asm);
        var requireEmpty = Method(globals, "requireEmpty");
        var checkVariable = Method(globals, "checkVariable");

        requireEmpty.Invoke(null, [""]);
        requireEmpty.Invoke(null, [null]);
        checkVariable.Invoke(null, [""]);
        checkVariable.Invoke(null, [null]);

        var parameterThrown = Assert.Throws<TargetInvocationException>(() => requireEmpty.Invoke(null, ["x"]));
        Assert.IsType<ArgumentException>(parameterThrown.InnerException);

        var variableThrown = Assert.Throws<TargetInvocationException>(() => checkVariable.Invoke(null, ["x"]));
        Assert.IsType<InvalidOperationException>(variableThrown.InnerException);
    }

    [Fact]
    public void GlobalTaggedVariable_CompilesWithoutTagCheck()
    {
        var asm = CompileProgram("""
            let g: positive i32 = 3;
            let h: non_negative i32 = 0 - 1;
            func main() { }
            """);

        Assert.NotNull(GlobalsOf(asm));
    }
}
