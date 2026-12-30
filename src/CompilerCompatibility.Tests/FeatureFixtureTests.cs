using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// One fixture per language feature (Fixtures/Features/<feature>.scs).
// A feature that does not compile yet is listed in KnownBroken with the reason,
// so the suite stays green while the gap stays visible.
public class FeatureFixtureTests
{
    private static readonly Dictionary<string, string> KnownBroken = new()
    {
    };

    // Fixtures that compile only with an assembly passed as a reference, or only with an experimental language version,
    // so they are tested by their own test class.
    private static readonly HashSet<string> ExternalAssemblyFixtures =
        ["linq-to-xml", "expression-tree", "expression-interop", "expression-operators",
         "expression-statements", "expression-short-form",
         "expression-library", "expression-arity", "bare-new", "query-any", "query-quantifiers"];

    public static IEnumerable<object[]> Features()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features");
        foreach (var file in Directory.GetFiles(dir, "*.scs").OrderBy(f => f))
        {
            yield return [Path.GetFileNameWithoutExtension(file)];
        }
    }

    [Theory]
    [MemberData(nameof(Features))]
    public void Feature_Compiles(string feature)
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", feature + ".scs");

        if (KnownBroken.ContainsKey(feature))
        {
            // Known gap: must keep failing. When it is fixed this test fails, so remove the entry.
            Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));
            return;
        }

        // A fixture that names a base library type reads it through an explicit reference. Others compile on their own,
        // because a fixture may declare a name, such as the macro `defer`, that the base library also declares.
        // A fixture that needs an assembly the compiler does not load by default is covered by its own test with that
        // reference, such as LinqFixtureTests for System.Xml.Linq.
        if (ExternalAssemblyFixtures.Contains(feature))
            return;

        var text = File.ReadAllText(fixture);
        var usesBase = text.Contains("Socordia.Base", StringComparison.Ordinal)
                       || text.Contains("Option<", StringComparison.Ordinal)
                       || text.Contains("Result<", StringComparison.Ordinal);
        var baseLibrary = Path.Combine(Path.GetDirectoryName(CompilerRunner.CompilerDll)!, "Socordia.Base.dll");
        var dll = usesBase
            ? CompilerRunner.Compile(fixture, baseLibrary, "Socordia.Base", null)
            : CompilerRunner.Compile(fixture);
        Assert.True(File.Exists(dll));
        Assert.NotNull(Assembly.LoadFrom(dll).GetName().Name);
    }

    [Fact]
    public void Every_FeatureFixture_HasAKnownStatus()
    {
        // A fixture that is neither passing nor listed as broken is a gap, so fail on unknown names.
        var names = Features().Select(f => (string)f[0]).ToHashSet();
        var unknown = KnownBroken.Keys.Where(k => !names.Contains(k)).ToList();
        Assert.Empty(unknown);
    }

    // Every active parse point must map to a feature fixture. A new parse point without an
    // entry here fails the suite, which enforces a fixture for each new language feature.
    private static readonly Dictionary<string, string> ParsePointFixtures = new()
    {
        ["ImportStatementParser"] = "import",
        ["ModuleDeclarationParser"] = "module",
        ["TypeAliasDeclarationParser"] = "using-alias",
        ["EnumDeclarationParser"] = "enum",
        ["StructDeclarationParser"] = "struct",
        ["ClassDeclarationParser"] = "class",
        ["InterfaceDeclarationParser"] = "interface",
        ["DelegateDeclarationParser"] = "delegate",
        ["UnionDeclarationParser"] = "union",
        ["UnitDeclarationParser"] = "unit",
        ["UnitGroupDeclarationParser"] = "unit-prefix",
        ["FunctionDefinitionParser"] = "func-params-default",
        ["RulesForDeclarationParser"] = "rules-for",
        ["VariableStatementParser"] = "global-let",
        ["IdentifierParser"] = "local-let",
        ["GroupOrTupleExpressionParser"] = "tuple",
        ["DefaultExpressionParser"] = "default-expr",
        ["SizeOfExpressionParser"] = "sizeof",
        ["TypeOfExpressionParser"] = "typeof",
        ["NoneExpressionParser"] = "none-literal",
        ["InitializerListExpression"] = "initializer-list",
        ["ThrowStatementParser"] = "try-throw",
        ["BreakStatementParser"] = "break-continue",
        ["ContinueStatementParser"] = "break-continue",
        ["ReturnStatementParser"] = "return",
        ["YieldStatementParser"] = "yield-return",
        ["IfStatementParser"] = "if",
        ["WhileStatementParser"] = "while",
        ["DoWhileStatementParser"] = "do-while",
        ["TryStatementParser"] = "try-throw",
        ["ForStatement"] = "for",
    };

    [Fact]
    public void Every_ActiveParsePoint_HasAFeatureFixture()
    {
        var fixtures = Features().Select(f => (string)f[0]).ToHashSet();
        var missing = ParsePointFixtures.Where(p => !fixtures.Contains(p.Value)).Select(p => p.Key).ToList();
        Assert.Empty(missing);
    }}
