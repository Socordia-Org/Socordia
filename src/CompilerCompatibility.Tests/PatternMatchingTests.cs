using System.Reflection;
using System.Runtime.Loader;
using Xunit;

namespace CompilerCompatibility.Tests;

public class PatternMatchingTests
{
    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }

    private static object? Call(string source, string method, params object?[] args) =>
        CallWith(source, [], [], method, args);

    private static object? CallWith(string source, string[] extraSources, string[] extraArguments, string method,
        params object?[] args)
    {
        var references = new List<string>();
        for (var i = 0; i < extraArguments.Length - 1; i++)
        {
            if (extraArguments[i] == "--reference")
                references.Add(Path.GetFullPath(extraArguments[i + 1]));
        }
        AssemblyLoadContext.Default.Resolving += (_, name) =>
            references.Select(Assembly.LoadFrom).FirstOrDefault(a => a.GetName().Name == name.Name);
        var path = CompilerRunner.CompileWith([Source(source), .. extraSources], ["--output-type", "Library", .. extraArguments]);
        var assembly = Assembly.LoadFrom(path);
        return CompilerRunner.ProgramGlobals(assembly)
            .GetMethod(method, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, args);
    }

    private static void AssertCompileFails(string source, string message, params string[] extraSources)
    {
        var program = Source(source);
        var error = Assert.ThrowsAny<Exception>(() =>
            CompilerRunner.CompileWith([program, .. extraSources], "--output-type", "Library"));
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void MatchExpression_ConstantsAndRanges()
    {
        const string source = """
            public func basic(v: i32) -> i32 {
                let r = match v {
                    0 => 10,
                    1..10 => 20,
                    10.. => 30,
                    _ => 40,
                };
                return r;
            }
            """;

        Assert.Equal(10, Call(source, "basic", 0));
        Assert.Equal(20, Call(source, "basic", 5));
        Assert.Equal(20, Call(source, "basic", 10));
        Assert.Equal(30, Call(source, "basic", 15));
        Assert.Equal(40, Call(source, "basic", -1));
    }

    [Fact]
    public void MatchStatement_CasesAndDefault()
    {
        const string source = """
            public func classify(v: i32) -> i32 {
                match (v) {
                    case 0:
                        return 10;
                    case 1..10:
                        return 20;
                    default:
                        return 30;
                }
            }
            """;

        Assert.Equal(20, Call(source, "classify", 5));
        Assert.Equal(10, Call(source, "classify", 0));
        Assert.Equal(30, Call(source, "classify", 11));
    }

    [Fact]
    public void MatchExpression_GuardFallsThrough()
    {
        const string source = """
            public func guard(v: i32) -> i32 {
                let r = match v {
                    _ when v > 10 => 1,
                    _ => 2,
                };
                return r;
            }
            """;

        Assert.Equal(2, Call(source, "guard", 5));
        Assert.Equal(1, Call(source, "guard", 11));
    }

    [Fact]
    public void MatchExpression_BoolIsExhaustiveWithTrueAndFalse()
    {
        const string source = """
            public func choose(v: bool) -> i32 {
                let r = match v {
                    true => 1,
                    false => 2,
                };
                return r;
            }
            """;

        Assert.Equal(1, Call(source, "choose", true));
        Assert.Equal(2, Call(source, "choose", false));
    }

    [Fact]
    public void MatchStatement_BoolMissingValueIsReported()
    {
        AssertCompileFails("""
            public func choose(v: bool) -> i32 {
                match (v) {
                    case true:
                        return 1;
                }
            }
            """, "exhaustive");
    }

    [Fact]
    public void MatchExpression_EnumIsExhaustiveWithAllMembers()
    {
        const string source = """
            public enum Color { Red, Green, Blue }
            public func paint(c: Color) -> i32 {
                let r = match c {
                    Color::Red => 1,
                    Color::Green => 2,
                    Color::Blue => 3,
                };
                return r;
            }
            public func blue() -> i32 { return paint(Color::Blue); }
            """;

        Assert.Equal(3, Call(source, "blue"));
    }

    [Fact]
    public void MatchExpression_EnumMissingMemberIsReported()
    {
        AssertCompileFails("""
            public enum Color { Red, Green, Blue }
            public func paint(c: Color) -> i32 {
                let r = match c {
                    Color::Red => 1,
                    Color::Green => 2,
                };
                return r;
            }
            """, "missing values: Blue");
    }

    [Fact]
    public void MatchStatement_UnionTypePatternsAreExhaustive()
    {
        const string source = """
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func area(s: Shape) -> i32 {
                match (s) {
                    case Circle c:
                        return c.radius;
                    case Square q:
                        return q.side;
                }
            }
            public func test() -> i32 {
                let s = Shape::new(Circle::new(3));
                return area(s);
            }
            """;

        Assert.Equal(3, Call(source, "test"));
    }

    [Fact]
    public void MatchStatement_UnionMissingVariantIsReported()
    {
        AssertCompileFails("""
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func area(s: Shape) -> i32 {
                match (s) {
                    case Circle c:
                        return c.radius;
                }
            }
            """, "missing variants: Square");
    }

    [Fact]
    public void MatchExpression_TuplePatterns()
    {
        const string source = """
            public func sum(p: (i32, i32)) -> i32 {
                let r = match p {
                    (0, 0) => 10,
                    (0, y) => 20,
                    (x, 0) => 30,
                    (x, y) => x + y,
                };
                return r;
            }
            public func a() -> i32 { return sum((0, 0)); }
            public func b() -> i32 { return sum((0, 7)); }
            public func c() -> i32 { return sum((7, 0)); }
            public func d() -> i32 { return sum((2, 3)); }
            """;

        Assert.Equal(10, Call(source, "a"));
        Assert.Equal(20, Call(source, "b"));
        Assert.Equal(30, Call(source, "c"));
        Assert.Equal(5, Call(source, "d"));
    }

    [Fact]
    public void MatchExpression_PropertyPatternWithBinding()
    {
        const string source = """
            public struct Point includes Constructor { let X: i32; let Y: i32; }
            public func score(p: Point) -> i32 {
                let r = match p {
                    { X: 0, Y: value } => value,
                    { X: x, Y: y } => x + y,
                };
                return r;
            }
            public func a() -> i32 { return score(Point::new(0, 7)); }
            public func b() -> i32 { return score(Point::new(2, 3)); }
            """;

        Assert.Equal(7, Call(source, "a"));
        Assert.Equal(5, Call(source, "b"));
    }

    [Fact]
    public void MatchExpression_PropertyPatternWithType()
    {
        const string source = """
            public struct Point includes Constructor { let X: i32; let Y: i32; }
            public func score(p: Point) -> i32 {
                let r = match p {
                    Point { X: 0, Y: value } => value,
                    Point { X: x, Y: y } => x + y,
                };
                return r;
            }
            public func a() -> i32 { return score(Point::new(0, 7)); }
            """;

        Assert.Equal(7, Call(source, "a"));
    }

    [Fact]
    public void MatchExpression_StringConstants()
    {
        const string source = """
            public func name(s: string) -> i32 {
                let r = match s {
                    "a" => 1,
                    "b" => 2,
                    _ => 3,
                };
                return r;
            }
            """;

        Assert.Equal(1, Call(source, "name", "a"));
        Assert.Equal(2, Call(source, "name", "b"));
        Assert.Equal(3, Call(source, "name", "c"));
    }

    [Fact]
    public void MatchStatement_GuardDoesNotCoverAndFallsThrough()
    {
        const string source = """
            public func classify(v: i32) -> i32 {
                match (v) {
                    case 0 when false:
                        return 1;
                    case 0:
                        return 2;
                    default:
                        return 3;
                }
            }
            """;

        Assert.Equal(2, Call(source, "classify", 0));
        Assert.Equal(3, Call(source, "classify", 5));
    }

    [Fact]
    public void MatchExpression_NonePattern()
    {
        const string source = """
            public class C includes Constructor { let X: i32; }
            public func check(c: C) -> i32 {
                let r = match c {
                    none => 1,
                    _ => 2,
                };
                return r;
            }
            public func a() -> i32 {
                let c: C = none;
                return check(c);
            }
            public func b() -> i32 { return check(C::new(5)); }
            """;

        Assert.Equal(1, Call(source, "a"));
        Assert.Equal(2, Call(source, "b"));
    }

    [Fact]
    public void MatchExpression_SubjectIsEvaluatedOnce()
    {
        const string source = """
            let mut calls: i32 = 0;
            public func bump() -> i32 {
                calls = calls + 1;
                return calls;
            }
            public func run() -> i32 {
                let r = match bump() {
                    0 => 99,
                    1 => 10,
                    _ => 20,
                };
                return r * 100 + calls;
            }
            """;

        Assert.Equal(1001, Call(source, "run"));
    }

    [Fact]
    public void MatchExpression_PositionalPatternUsesDeconstruct()
    {
        const string source = """
            public mut struct Point includes Deconstruct {
                prop X: i32 { get; set; }
                prop Y: i32 { get; set; }
                constructor(x: i32, y: i32) { X = x; Y = y; }
            }
            public func score(p: Point) -> i32 {
                match (p) {
                    case Point(0, 0):
                        return 10;
                    case Point(0, y):
                        return 20;
                    case Point(x, 0):
                        return 30;
                    case Point(x, y):
                        return x + y;
                }
            }
            public func a() -> i32 { return score(Point::new(0, 0)); }
            public func b() -> i32 { return score(Point::new(0, 7)); }
            public func c() -> i32 { return score(Point::new(7, 0)); }
            public func d() -> i32 { return score(Point::new(2, 3)); }
            """;
        var mixin = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins",
            "Deconstruct.scs");

        Assert.Equal(10, CallWith(source, [mixin], [], "a"));
        Assert.Equal(20, CallWith(source, [mixin], [], "b"));
        Assert.Equal(30, CallWith(source, [mixin], [], "c"));
        Assert.Equal(5, CallWith(source, [mixin], [], "d"));
    }

    [Fact]
    public void MatchStatement_PositionalPatternWithoutDeconstructIsReported()
    {
        AssertCompileFails("""
            public struct P includes Constructor { let X: i32; let Y: i32; }
            public func f(p: P) -> i32 {
                match (p) {
                    case P(x, y):
                        return x + y;
                    default:
                        return 0;
                }
            }
            """, "no Deconstruct with 2 out parameters");
    }

    [Fact]
    public void MatchStatement_RestrictivePropertyPatternDoesNotCoverUnionVariant()
    {
        AssertCompileFails("""
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func area(s: Shape) -> i32 {
                match (s) {
                    case Circle { radius: 0 }:
                        return 0;
                    case Square q:
                        return q.side;
                }
            }
            """, "missing variants: Circle");
    }

    [Fact]
    public void MatchExpression_UnionFromReferencedAssembly()
    {
        var producer = CompilerRunner.CompileWith([Source("""
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            """)], "--output-type", "Library", "--root-namespace", "PatternMatchRef");

        const string consumer = """
            public func area(s: Shape) -> i32 {
                let r = match s {
                    Circle c => c.radius,
                    Square q => q.side,
                };
                return r;
            }
            public func test() -> i32 {
                let s = Shape::new(Circle::new(3));
                return area(s);
            }
            """;

        Assert.Equal(3, CallWith(consumer, [], ["--reference", producer, "--reference-namespace", "PatternMatchRef"],
            "test"));
    }

    [Fact]
    public void MatchExpression_ReferencedUnionMissingVariantIsReported()
    {
        var producer = CompilerRunner.CompileWith([Source("""
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            """)], "--output-type", "Library", "--root-namespace", "PatternMatchRef2");

        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([Source("""
            public func area(s: Shape) -> i32 {
                let r = match s {
                    Circle c => c.radius,
                };
                return r;
            }
            """), "--output-type", "Library", "--reference", producer, "--reference-namespace", "PatternMatchRef2"]));
        Assert.Contains("missing variants: Square", error.Message);
    }

    [Fact]
    public void MatchExpression_EnumFromReferencedAssembly()
    {
        var producer = CompilerRunner.CompileWith([Source("""
            public enum Color { Red, Green, Blue }
            """)], "--output-type", "Library", "--root-namespace", "PatternMatchEnumRef");

        const string consumer = """
            public func paint(c: Color) -> i32 {
                let r = match c {
                    Color::Red => 1,
                    Color::Green => 2,
                    Color::Blue => 3,
                };
                return r;
            }
            public func blue() -> i32 {
                return paint(Color::Blue);
            }
            """;

        Assert.Equal(3, CallWith(consumer, [], ["--reference", producer, "--reference-namespace", "PatternMatchEnumRef"],
            "blue"));
    }

    [Fact]
    public void MatchExpression_ReferencedEnumMissingMemberIsReported()
    {
        var producer = CompilerRunner.CompileWith([Source("""
            public enum Color { Red, Green, Blue }
            """)], "--output-type", "Library", "--root-namespace", "PatternMatchEnumRef2");

        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([Source("""
            public func paint(c: Color) -> i32 {
                let r = match c {
                    Color::Red => 1,
                    Color::Green => 2,
                };
                return r;
            }
            """), "--output-type", "Library", "--reference", producer, "--reference-namespace", "PatternMatchEnumRef2"]));
        Assert.Contains("missing values: Blue", error.Message);
    }

    [Fact]
    public void MatchExpression_ReferencedUnionRecompiledWithNewVariantIsReported()
    {
        var producerPath = Path.Combine(Path.GetTempPath(), $"scc_{Guid.NewGuid():N}.dll");
        var producerSource = Source("""
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            """);
        CompilerRunner.CompileTo([producerSource], producerPath, "--output-type", "Library",
            "--root-namespace", "PatternMatchRecompile");

        var consumerSource = Source("""
            public func area(s: Shape) -> i32 {
                let r = match s {
                    Circle c => c.radius,
                    Square q => q.side,
                };
                return r;
            }
            """);
        CompilerRunner.CompileWith([consumerSource], "--output-type", "Library", "--reference", producerPath,
            "--reference-namespace", "PatternMatchRecompile");

        var updatedProducerSource = Source("""
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public class Triangle includes Constructor { let baseLength: i32; let height: i32; }
            public union Shape(Circle, Square, Triangle);
            """);
        CompilerRunner.CompileTo([updatedProducerSource], producerPath, "--output-type", "Library",
            "--root-namespace", "PatternMatchRecompile");

        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([consumerSource], "--output-type",
            "Library", "--reference", producerPath, "--reference-namespace", "PatternMatchRecompile"));
        Assert.Contains("missing variants: Triangle", error.Message);
    }

    [Fact]
    public void MatchStatement_SameSubjectTypeAsSealedClassIsExhaustive()
    {
        const string source = """
            public class C includes Constructor { let X: i32; }
            public func read(c: C) -> i32 {
                match (c) {
                    case C value:
                        return value.X;
                }
            }
            public func a() -> i32 { return read(C::new(7)); }
            """;

        Assert.Equal(7, Call(source, "a"));
    }

    [Fact]
    public void MatchExpression_PropertyPatternWithGetters()
    {
        const string source = """
            public mut struct Point {
                prop X: i32 { get; set; }
                prop Y: i32 { get; set; }
                constructor(x: i32, y: i32) { X = x; Y = y; }
            }
            public func score(p: Point) -> i32 {
                let r = match p {
                    { X: 0, Y: value } => value,
                    { X: x, Y: y } => x + y,
                };
                return r;
            }
            public func a() -> i32 { return score(Point::new(0, 7)); }
            public func b() -> i32 { return score(Point::new(2, 3)); }
            """;

        Assert.Equal(7, Call(source, "a"));
        Assert.Equal(5, Call(source, "b"));
    }

    [Fact]
    public void IfStatement_IsRangePattern()
    {
        const string source = """
            public func check(v: i32) -> i32 {
                if (v is 1..5) {
                    return 1;
                }
                return 0;
            }
            """;

        Assert.Equal(0, Call(source, "check", 0));
        Assert.Equal(1, Call(source, "check", 1));
        Assert.Equal(1, Call(source, "check", 3));
        Assert.Equal(1, Call(source, "check", 5));
        Assert.Equal(0, Call(source, "check", 6));
    }

    [Fact]
    public void IfStatement_IsEmptyPatternMatchesNullAndEmptyString()
    {
        const string source = """
            public func check(s: string) -> i32 {
                if (s is empty) {
                    return 1;
                }
                return 0;
            }
            """;

        Assert.Equal(1, Call(source, "check", ""));
        Assert.Equal(0, Call(source, "check", "a"));
        Assert.Equal(1, Call(source, "check", new object?[] { null }));
    }

    [Fact]
    public void MatchExpression_EmptyPattern()
    {
        const string source = """
            public func check(s: string) -> i32 {
                return match s {
                    empty => 1,
                    _ => 0,
                };
            }
            """;

        Assert.Equal(1, Call(source, "check", ""));
        Assert.Equal(1, Call(source, "check", new object?[] { null }));
        Assert.Equal(0, Call(source, "check", "a"));
    }

    [Fact]
    public void IfStatement_IsEmptyPatternOnNonStringIsReported()
    {
        AssertCompileFails("""
            public func check(v: i32) -> i32 {
                if (v is empty) {
                    return 1;
                }
                return 0;
            }
            """, "empty pattern");
    }

    [Fact]
    public void IfStatement_IsTypePatternBinding()
    {
        const string source = """
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func measure(s: Shape) -> i32 {
                if (s is Circle c) {
                    return c.radius;
                }
                return -1;
            }
            public func circle() -> i32 { return measure(Shape::new(Circle::new(7))); }
            public func square() -> i32 { return measure(Shape::new(Square::new(3))); }
            """;

        Assert.Equal(7, Call(source, "circle"));
        Assert.Equal(-1, Call(source, "square"));
    }

    [Fact]
    public void TypePattern_OfSameReferenceType_DoesNotMatchNull()
    {
        const string source = """
            public class Box { }
            public func empty() -> Box { return default(Box); }
            public func make() -> Box { return Box::new(); }
            public func check(value: Box) -> i32 {
                if (value is Box box) {
                    return 1;
                }
                return 0;
            }
            public func matchesNull() -> i32 { return check(empty()); }
            public func matchesInstance() -> i32 { return check(make()); }
            """;

        Assert.Equal(0, Call(source, "matchesNull"));
        Assert.Equal(1, Call(source, "matchesInstance"));
    }

    [Fact]
    public void IfStatement_IsTypePatternWithoutBinding()
    {
        const string source = """
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func isCircle(s: Shape) -> i32 {
                if (s is Circle) {
                    return 1;
                }
                return 0;
            }
            public func circle() -> i32 { return isCircle(Shape::new(Circle::new(7))); }
            public func square() -> i32 { return isCircle(Shape::new(Square::new(3))); }
            """;

        Assert.Equal(1, Call(source, "circle"));
        Assert.Equal(0, Call(source, "square"));
    }

    [Fact]
    public void IfStatement_IsConstantPattern()
    {
        const string source = """
            public func check(v: i32) -> i32 {
                if (v is 5) {
                    return 1;
                }
                return 0;
            }
            """;

        Assert.Equal(1, Call(source, "check", 5));
        Assert.Equal(0, Call(source, "check", 4));
    }

    [Fact]
    public void IfStatement_IsBindingVisibleInAndChain()
    {
        const string source = """
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func big(s: Shape) -> i32 {
                if (s is Circle c && c.radius > 3) {
                    return c.radius;
                }
                return -1;
            }
            public func a() -> i32 { return big(Shape::new(Circle::new(7))); }
            public func b() -> i32 { return big(Shape::new(Circle::new(1))); }
            public func c() -> i32 { return big(Shape::new(Square::new(9))); }
            """;

        Assert.Equal(7, Call(source, "a"));
        Assert.Equal(-1, Call(source, "b"));
        Assert.Equal(-1, Call(source, "c"));
    }

    [Fact]
    public void IfStatement_ElseIfBindingsAreScopedPerBranch()
    {
        const string source = """
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func measure(s: Shape) -> i32 {
                if (s is Circle c) {
                    return c.radius;
                } else if (s is Square q) {
                    return q.side;
                }
                return -1;
            }
            public func circle() -> i32 { return measure(Shape::new(Circle::new(7))); }
            public func square() -> i32 { return measure(Shape::new(Square::new(3))); }
            """;

        Assert.Equal(7, Call(source, "circle"));
        Assert.Equal(3, Call(source, "square"));
    }

    [Fact]
    public void IfStatement_IsBindingIsNotVisibleAfterIf()
    {
        AssertCompileFails("""
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func measure(s: Shape) -> i32 {
                if (s is Circle c) {
                    return c.radius;
                }
                return c.radius;
            }
            """, "c not found");
    }

    [Fact]
    public void IfStatement_IsBindingIsNotVisibleInElse()
    {
        AssertCompileFails("""
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func measure(s: Shape) -> i32 {
                if (s is Circle c) {
                    return c.radius;
                } else {
                    return c.radius;
                }
            }
            """, "c not found");
    }

    [Fact]
    public void IsExpression_BindingOutsideIfConditionIsReported()
    {
        AssertCompileFails("""
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func check(s: Shape) -> bool {
                let matched = s is Circle c;
                return matched;
            }
            """, "A pattern binding can only be used in the condition of an if statement");
    }

    [Fact]
    public void IfStatement_IsExpressionCombinesWithOperators()
    {
        const string source = """
            public class Circle includes Constructor { let radius: i32; }
            public class Square includes Constructor { let side: i32; }
            public union Shape(Circle, Square);
            public func notCircle(s: Shape) -> i32 {
                if (!(s is Circle)) {
                    return 1;
                }
                return 0;
            }
            public func a() -> i32 { return notCircle(Shape::new(Square::new(3))); }
            public func b() -> i32 { return notCircle(Shape::new(Circle::new(3))); }
            """;

        Assert.Equal(1, Call(source, "a"));
        Assert.Equal(0, Call(source, "b"));
    }
}
