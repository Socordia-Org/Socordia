using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace CompilerCompatibility.Tests;

// Structs and their storage are immutable by default; `mut` is the explicit opt-in.
public class MutabilityTests
{
    private const string Definitions = """
        public struct ReadOnlyPoint includes Constructor
        {
            let X: i32;
            let Y: i32;
        }

        implement ReadOnlyPoint
        {
            constructor(x: i32, y: i32) { X = x; Y = y; }
            func Sum() -> i32 { return X + Y; }
        }

        public mut struct Counter includes Constructor
        {
            let mut N: i32;
            let Fixed: i32;
        }

        implement Counter
        {
            constructor(n: i32) { N = n; Fixed = 7; }
            mut func Bump() { N = N + 1; }
            func Current() -> i32 { return N; }
            prop Value: i32
            {
                mut get { N = N + 1; return N; }
                set { N = value; }
            }
        }

        public mut struct Inner includes Constructor
        {
            let mut X: i32;
        }

        implement Inner
        {
            constructor(x: i32) { X = x; }
            mut func Bump() { X = X + 1; }
        }

        public class Holder includes Constructor
        {
            let mut C: Counter;
        }

        implement Holder
        {
            constructor(c: Counter) { C = c; }
            func Bump() { C.Bump(); }
            func SetN(value: i32) { C.N = value; }
            func GetN() -> i32 { return C.N; }
        }

        public mut struct Outer includes Constructor
        {
            let mut In: Inner;
        }

        public mut struct Bag includes Constructor
        {
            let mut Items: mut i32[];
        }

        implement Bag
        {
            constructor() { Items = [0, 0]; }
            func this(i: i32) -> i32
            {
                mut get { Items[i] = Items[i] + 1; return Items[i]; }
                set { Items[i] = value; }
            }
        }

        public class BagHolder includes Constructor
        {
            let mut Bag: Bag;
        }
        """;

    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([Source(Definitions + "\n" + """
            func readPoint() -> i32 { let p = ReadOnlyPoint::new(3, 4); return p.Sum(); }
            func replaceBinding() -> i32 { let mut p = ReadOnlyPoint::new(1, 2); p = ReadOnlyPoint::new(5, 6); return p.Sum(); }
            func bumpCounter() -> i32 { let mut c = Counter::new(41); c.Bump(); return c.Current(); }
            func mutateThroughMutGet() -> i32 { let mut c = Counter::new(10); let v = c.Value; return v * 100 + c.N; }
            func setThroughProperty() -> i32 { let mut c = Counter::new(1); c.Value = 25; return c.Current(); }
            func bumpStructFieldOfClass() -> i32 { let h = Holder::new(Counter::new(5)); h.Bump(); return h.GetN(); }
            func setNestedThroughClass() -> i32 { let h = Holder::new(Counter::new(0)); h.SetN(42); return h.GetN(); }
            func bumpNestedCounter() -> i32 { let h = Holder::new(Counter::new(5)); h.C.Bump(); return h.C.N; }
            func setNestedCounter() -> i32 { let h = Holder::new(Counter::new(0)); h.C.N = 42; return h.C.N; }
            func bumpDeepStruct() -> i32 { let mut o = Outer::new(Inner::new(5)); o.In.Bump(); return o.In.X; }
            func setDeepStruct() -> i32 { let mut o = Outer::new(Inner::new(5)); o.In.X = 20; return o.In.X; }
            func writeBagThroughField() -> i32 { let h = BagHolder::new(Bag::new()); h.Bag[0] = 9; return h.Bag[0]; }
            func mutateBagAfterWrite() -> i32 { let h = BagHolder::new(Bag::new()); h.Bag[0] = 5; return h.Bag[0]; }
            """)], "--output-type", "Library", "--root-namespace", "MutabilityTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static int Call(string name) => (int)CompilerRunner.ProgramGlobals(Compiled.Value)
        .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
        .Invoke(null, null)!;

    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }

    private static Exception CompileError(string text) =>
        Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith(
            [Source(Definitions + "\n" + text)], "--output-type", "Library"));

    [Fact]
    public void PlainStruct_IsReadOnlyMetadata_AndMutStructIsNot()
    {
        Assert.NotNull(Named("ReadOnlyPoint").GetCustomAttribute<IsReadOnlyAttribute>());
        Assert.Null(Named("Counter").GetCustomAttribute<IsReadOnlyAttribute>());
    }

    [Fact]
    public void Fields_AreInitOnlyUnlessMarkedMut()
    {
        var point = Named("ReadOnlyPoint");
        var counter = Named("Counter");
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        Assert.True(point.GetField("X", flags)!.IsInitOnly);
        Assert.True(point.GetField("Y", flags)!.IsInitOnly);
        Assert.False(counter.GetField("N", flags)!.IsInitOnly);
        Assert.True(counter.GetField("Fixed", flags)!.IsInitOnly);
    }

    [Fact]
    public void Members_CarryReadOnlyMetadata_UnlessMarkedMut()
    {
        var counter = Named("Counter");

        Assert.NotNull(counter.GetMethod("Current", BindingFlags.Public | BindingFlags.Instance)!
            .GetCustomAttribute<IsReadOnlyAttribute>());
        Assert.Null(counter.GetMethod("Bump", BindingFlags.Public | BindingFlags.Instance)!
            .GetCustomAttribute<IsReadOnlyAttribute>());
        Assert.Null(counter.GetMethod("get_Value", BindingFlags.Public | BindingFlags.Instance)!
            .GetCustomAttribute<IsReadOnlyAttribute>());
        Assert.Null(counter.GetMethod("set_Value", BindingFlags.Public | BindingFlags.Instance)!
            .GetCustomAttribute<IsReadOnlyAttribute>());
    }

    [Fact]
    public void ReadOnlyStruct_ReadsAndCopiesWithoutMutation()
    {
        Assert.Equal(7, Call("readPoint"));
        Assert.Equal(11, Call("replaceBinding"));
    }

    [Fact]
    public void MutStruct_AllowsMutationThroughMutOptIns()
    {
        Assert.Equal(42, Call("bumpCounter"));
        Assert.Equal(1111, Call("mutateThroughMutGet"));
        Assert.Equal(25, Call("setThroughProperty"));
    }

    [Fact]
    public void MutableStructFieldOfClass_CanBeMutatedFromClassMember()
    {
        Assert.Equal(6, Call("bumpStructFieldOfClass"));
        Assert.Equal(42, Call("setNestedThroughClass"));
    }

    [Fact]
    public void NestedValueTypeFields_CanBeMutatedInPlace()
    {
        Assert.Equal(6, Call("bumpNestedCounter"));
        Assert.Equal(42, Call("setNestedCounter"));
        Assert.Equal(6, Call("bumpDeepStruct"));
        Assert.Equal(20, Call("setDeepStruct"));
    }

    [Fact]
    public void IndexerThroughStructField_UsesTheFieldStorage()
    {
        Assert.Equal(10, Call("writeBagThroughField"));
        Assert.Equal(6, Call("mutateBagAfterWrite"));
    }

    [Fact]
    public void MutatingMember_OnImmutableLocal_IsRejected()
    {
        var error = CompileError("""
            func main() { let c = Counter::new(1); c.Bump(); }
            """);

        Assert.Contains("Cannot mutate 'c'; it is not mutable", error.Message);
    }

    [Fact]
    public void MutatingMember_OnTemporary_IsRejected()
    {
        var error = CompileError("""
            func main() { Counter::new(1).Bump(); }
            """);

        Assert.Contains("immutable value of 'Counter'", error.Message);
    }

    [Fact]
    public void MutatingIndexerGetter_OnImmutableLocal_IsRejected()
    {
        var error = CompileError("""
            func main() { let bag = Bag::new(); let value = bag[0]; }
            """);

        Assert.Contains("Cannot mutate 'bag'; it is not mutable", error.Message);
    }

    [Fact]
    public void OutArgument_FromImmutableLocal_IsRejected()
    {
        var error = CompileError("""
            func fill(out value: i32) { value = 9; }
            func main() { let value = 0; fill(value); }
            """);

        Assert.Contains("immutable value cannot be passed to a reference parameter", error.Message);
    }

    [Fact]
    public void OutArgument_FromFieldOfNonMutMember_IsRejected()
    {
        var error = CompileError("""
            public mut struct Target includes Constructor
            {
                let N: i32;
                static func fill(out value: i32) { value = 9; }
                func Try() { fill(N); }
            }
            """);

        Assert.Contains("immutable value cannot be passed to a reference parameter", error.Message);
    }

    [Fact]
    public void OutArgument_FromMutableFieldOfMutMember_IsAccepted()
    {
        var source = Source(Definitions + """

            public mut struct Target includes Constructor
            {
                let mut N: i32;
                static func fill(out value: i32) { value = 9; }
                mut func Try() { fill(N); }
            }
            func writeField() -> i32
            {
                let mut target = Target::new(0);
                target.Try();
                return target.N;
            }
            """);

        var compiled = Assembly.LoadFrom(CompilerRunner.CompileWith([source], "--output-type", "Library",
            "--root-namespace", "MutabilityOutAccepted"));
        var result = (int)CompilerRunner.ProgramGlobals(compiled)
            .GetMethod("writeField", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        Assert.Equal(9, result);
    }

    [Fact]
    public void NamedOutArgument_FromImmutableLocal_IsRejected()
    {
        var error = CompileError("""
            func fill(out target: i32, value: i32) { target = value; }
            func main() { let value = 0; fill(value: 9, target: value); }
            """);

        Assert.Contains("immutable value cannot be passed to a reference parameter", error.Message);
    }

    [Fact]
    public void WritingImmutableField_IsRejected()
    {
        var error = CompileError("""
            func main() { let mut c = Counter::new(1); c.Fixed = 5; }
            """);

        Assert.Contains("Field 'Fixed' is not mutable", error.Message);
    }

    [Fact]
    public void WritingFieldOfNonMutMember_IsRejected()
    {
        var error = CompileError("""
            public mut struct Cell includes Constructor { let mut N: i32; }
            implement Cell { func Try() { N = 1; } }
            """);

        Assert.Contains("Cannot modify a field of 'self' in a non-mutating member", error.Message);
    }

    [Fact]
    public void MutatingNestedValueField_FromNonMutMember_IsRejected()
    {
        var error = CompileError("""
            public mut struct Nest includes Constructor
            {
                let mut In: Inner;
                func Try() { In.Bump(); }
            }
            """);

        Assert.Contains("Cannot modify a field of 'self' in a non-mutating member", error.Message);
    }

    [Fact]
    public void MutParameter_CanBeReassignedLikeMutableBinding()
    {
        var source = Source("""
            func bump(mut value: i32) -> i32
            {
                value = value + 1;
                return value;
            }

            func bumpWithCompoundOperator(mut value: i32) -> i32
            {
                value += 2;
                return value;
            }
            """);
        var compiled = Assembly.LoadFrom(CompilerRunner.CompileWith([source], "--output-type", "Library",
            "--root-namespace", "MutabilityMutParameter"));
        var globals = CompilerRunner.ProgramGlobals(compiled);

        Assert.Equal(2, (int)globals.GetMethod("bump", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, [1])!);
        Assert.Equal(3, (int)globals.GetMethod("bumpWithCompoundOperator", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, [1])!);
    }

    [Fact]
    public void NonMutParameter_CannotBeReassigned()
    {
        var error = CompileError("""
            func bump(value: i32) -> i32 { value = value + 1; return value; }
            """);

        Assert.Contains("Parameter 'value' is not mutable", error.Message);
    }

    [Fact]
    public void NonMutParameter_CannotBeReassignedWithCompoundOperator()
    {
        var error = CompileError("""
            func bump(value: i32) -> i32 { value += 1; return value; }
            """);

        Assert.Contains("Parameter 'value' is not mutable", error.Message);
    }

    [Fact]
    public void NonMutStructParameter_CannotMutateMember()
    {
        var error = CompileError("""
            func bump(value: Counter) { value.N = 1; }
            """);

        Assert.Contains("not mutable", error.Message);
    }

    [Theory]
    [InlineData("""public struct S includes Constructor { let mut N: i32; }""", "'mut' can only be used on a field of a 'mut struct'")]
    [InlineData("""public struct S { } implement S { mut func Bump() { } }""", "'mut' can only be used on a member of a 'mut struct'")]
    [InlineData("""public struct S includes Constructor { prop X: i32 { get; set; } }""", "A property setter can only be declared in a 'mut struct'")]
    [InlineData("""public struct S includes Constructor { prop X: i32 { mut get { return 1; } } }""", "'mut' can only be used on a member of a 'mut struct'")]
    [InlineData("""public class C { } implement C { mut func Bump() { } }""", "'mut' can only be used on a member of a 'mut struct'")]
    [InlineData("""public class C { static let mut X: i32 = 0; }""", "'mut' cannot be used on a static member")]
    [InlineData("""public class C { } implement C { static mut func Bump() { } }""", "'mut' cannot be used on a static member")]
    [InlineData("""public mut struct S { } implement S { mut constructor() { } }""", "'mut' cannot be used on a constructor")]
    [InlineData("""public mut struct S includes Constructor { prop X: i32 { get; mut set { } } }""", "'mut' cannot be used on a setter")]
    public void ForbiddenMutOptIn_IsRejected(string declaration, string expected)
    {
        var error = CompileError(declaration);

        Assert.Contains(expected, error.Message);
    }
}
