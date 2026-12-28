using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.Semantics;
using Socordia.Semantics.Library;
using Socordia.Semantics.Symbols;
using Xunit;

namespace CompilerCompatibility.Tests;

// Each compilation and library query must only see core libraries, its base library, and its own referenced
// assemblies even after another project's assemblies have warmed the shared LibraryIndex cache.
public class LibraryIsolationTests
{
    private static string AsyncFeedPath => Path.Combine(AppContext.BaseDirectory, "AsyncFeed.dll");
    private static string CSharpSourcePath => Path.Combine(AppContext.BaseDirectory, "CSharpSource.dll");

    [Fact]
    public void WarmIndex_DoesNotLeakNamespacesTypesMembersOrConstructorsAcrossProjects()
    {
        Assert.True(File.Exists(AsyncFeedPath), $"Expected fixture at '{AsyncFeedPath}'.");
        Assert.True(File.Exists(CSharpSourcePath), $"Expected fixture at '{CSharpSourcePath}'.");

        // Warm the shared index with AsyncFeed first, then verify repeated queries stay isolated.
        for (var i = 0; i < 2; i++)
        {
            Assert.Contains("AsyncFeed", LibraryIndex.KnownNamespaces([AsyncFeedPath]));
            Assert.True(LibraryIndex.DeclaresType("Feed", [AsyncFeedPath]));
            Assert.Contains("AsyncFeed", LibraryIndex.NamespacesDeclaring("Feed", [AsyncFeedPath]));
            Assert.Contains("Feed", LibraryIndex.TypeNamesInNamespace("AsyncFeed", [AsyncFeedPath]));
            Assert.NotNull(LibraryIndex.LibraryTypeNamed("AsyncFeed.Feed", [AsyncFeedPath]));
            Assert.NotNull(LibraryIndex.MembersOf("AsyncFeed.Feed", [AsyncFeedPath]));
            Assert.NotEmpty(LibraryIndex.MethodsOf("AsyncFeed.Feed", "Numbers", isStatic: true, [AsyncFeedPath]));
            Assert.Equal("i32", LibraryIndex.ValueType("AsyncFeed.Feed", "Disposed", [AsyncFeedPath]));
            Assert.Contains(LibraryIndex.KnownLibraryTypes([AsyncFeedPath]), type => type.FullName == "AsyncFeed.Feed");

            // Project referencing only CSharpSource must not see AsyncFeed.
            Assert.DoesNotContain("AsyncFeed", LibraryIndex.KnownNamespaces([CSharpSourcePath]));
            Assert.False(LibraryIndex.DeclaresType("Feed", [CSharpSourcePath]));
            Assert.Empty(LibraryIndex.NamespacesDeclaring("Feed", [CSharpSourcePath]));
            Assert.Empty(LibraryIndex.TypeNamesInNamespace("AsyncFeed", [CSharpSourcePath]));
            Assert.Null(LibraryIndex.LibraryTypeNamed("Feed", [CSharpSourcePath]));
            Assert.Null(LibraryIndex.LibraryTypeNamed("AsyncFeed.Feed", [CSharpSourcePath]));
            Assert.Empty(LibraryIndex.LibraryTypesNamed("Feed", [CSharpSourcePath]));
            Assert.Null(LibraryIndex.MembersOf("AsyncFeed.Feed", [CSharpSourcePath]));
            Assert.Empty(LibraryIndex.MethodsOf("AsyncFeed.Feed", "Numbers", isStatic: true, [CSharpSourcePath]));
            Assert.Null(LibraryIndex.StaticReturnType("AsyncFeed.Feed", "Numbers", [CSharpSourcePath]));
            Assert.Null(LibraryIndex.ValueType("AsyncFeed.Feed", "Disposed", [CSharpSourcePath]));
            Assert.DoesNotContain(LibraryIndex.KnownLibraryTypes([CSharpSourcePath]), type => type.FullName == "AsyncFeed.Feed");
            Assert.Empty(LibraryIndex.ConstructorsOf("CSharpSource.Source", [AsyncFeedPath]));

            // Empty reference list must see core types, never warmed project types.
            Assert.True(LibraryIndex.DeclaresType("Console", []));
            Assert.False(LibraryIndex.DeclaresType("Feed", []));
            Assert.False(LibraryIndex.DeclaresType("Source", []));
            Assert.Null(LibraryIndex.ValueType("AsyncFeed.Feed", "Disposed"));
            Assert.Null(LibraryIndex.StaticReturnType("CSharpSource.Source", "ZeroOf"));

            // Now warm CSharpSource and verify AsyncFeed does not see CSharpSource.
            Assert.Contains("CSharpSource", LibraryIndex.KnownNamespaces([CSharpSourcePath]));
            Assert.True(LibraryIndex.DeclaresType("Source", [CSharpSourcePath]));
            Assert.NotEmpty(LibraryIndex.ConstructorsOf("CSharpSource.Source", [CSharpSourcePath]));
            Assert.Equal("i32", LibraryIndex.MethodReturnType("CSharpSource.Source", "Add", isStatic: false, [CSharpSourcePath]));

            Assert.DoesNotContain("CSharpSource", LibraryIndex.KnownNamespaces([AsyncFeedPath]));
            Assert.False(LibraryIndex.DeclaresType("Source", [AsyncFeedPath]));
            Assert.Null(LibraryIndex.LibraryTypeNamed("Source", [AsyncFeedPath]));
            Assert.Null(LibraryIndex.MembersOf("CSharpSource.Source", [AsyncFeedPath]));
            Assert.Null(LibraryIndex.MethodReturnType("CSharpSource.Source", "Add", isStatic: false, [AsyncFeedPath]));
        }
    }

    [Fact]
    public void QualifiedLookups_RespectNamespaceAndAssemblyVisibility()
    {
        Assert.Null(LibraryIndex.LibraryTypeNamed("WrongNs.Feed", [AsyncFeedPath]));
        Assert.Null(LibraryIndex.MembersOf("WrongNs.Feed", [AsyncFeedPath]));
        Assert.Empty(LibraryIndex.MethodsOf("WrongNs.Feed", "Numbers", isStatic: true, [AsyncFeedPath]));
        Assert.Empty(LibraryIndex.ConstructorsOf("WrongNs.Source", [CSharpSourcePath]));
        Assert.Null(LibraryIndex.MethodReturnType("WrongNs.Source", "Add", isStatic: false, [CSharpSourcePath]));
    }

    [Fact]
    public void SemanticCompilation_DoesNotLeakFreeFunctionsMixinsUnitsOrReturnTypesAcrossProjects()
    {
        var tempDir = Path.Combine(AppContext.BaseDirectory, $"iso_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var libASource = Path.Combine(tempDir, "LibA.scs");
            var libBSource = Path.Combine(tempDir, "LibB.scs");
            File.WriteAllText(libASource, """
                module IsoAlpha;

                public unit meter of f64;

                public mixin OnlyAlpha for class {
                    public let AlphaTag: i32;
                }

                public func alpha_only() -> i32 {
                    return 42;
                }

                public class SharedName {
                    public static func Value() -> i32 { return 1; }
                    public func Kind() -> i32 { return 1; }
                }
                """);
            File.WriteAllText(libBSource, """
                module IsoBeta;

                public unit second of f64;

                public mixin OnlyBeta for class {
                    public let BetaTag: string;
                }

                public func beta_only() -> string {
                    return "ok";
                }

                public class SharedName {
                    public static func Value() -> string { return "b"; }
                    public func Kind() -> string { return "b"; }
                }
                """);

            var libADll = Path.Combine(tempDir, "LibA.dll");
            var libBDll = Path.Combine(tempDir, "LibB.dll");
            CompilerRunner.CompileTo([libASource], libADll, "--output-type", "Library", "--root-namespace", "IsoAlpha");
            CompilerRunner.CompileTo([libBSource], libBDll, "--output-type", "Library", "--root-namespace", "IsoBeta");

            var unitA = CompilationUnit.FromText("a.scs", """
                module UseA;
                import IsoAlpha;
                func main() {
                    let x = SharedName::Value();
                }
                """);
            var unitB = CompilationUnit.FromText("b.scs", """
                module UseB;
                import IsoBeta;
                func main() {
                    let y = SharedName::Value();
                }
                """);
            var unitNone = CompilationUnit.FromText("none.scs", """
                module UseNone;
                import IsoAlpha;
                import IsoBeta;
                func main() {
                    let z = SharedName::Value();
                }
                """);

            var compA = new SemanticCompilation([unitA], [libADll]);
            var compB = new SemanticCompilation([unitB], [libBDll]);
            var compNone = new SemanticCompilation([unitNone], []);

            for (var i = 0; i < 2; i++)
            {
                var modelA = compA.GetModel(unitA);
                var modelB = compB.GetModel(unitB);
                var modelNone = compNone.GetModel(unitNone);

                Assert.NotEmpty(modelA.GetFunctionOverloads("alpha_only", ["IsoAlpha"]));
                Assert.Empty(modelA.GetFunctionOverloads("beta_only", ["IsoBeta"]));
                Assert.Contains(modelA.GetMixins(), m => m.Name == "OnlyAlpha");
                Assert.DoesNotContain(modelA.GetMixins(), m => m.Name == "OnlyBeta");
                Assert.Contains(modelA.GetUnits(), u => u.Name == "meter");
                Assert.DoesNotContain(modelA.GetUnits(), u => u.Name == "second");
                Assert.Equal("i32", TypeOfInitializer(unitA, modelA));

                Assert.NotEmpty(modelB.GetFunctionOverloads("beta_only", ["IsoBeta"]));
                Assert.Empty(modelB.GetFunctionOverloads("alpha_only", ["IsoAlpha"]));
                Assert.Contains(modelB.GetMixins(), m => m.Name == "OnlyBeta");
                Assert.DoesNotContain(modelB.GetMixins(), m => m.Name == "OnlyAlpha");
                Assert.Contains(modelB.GetUnits(), u => u.Name == "second");
                Assert.DoesNotContain(modelB.GetUnits(), u => u.Name == "meter");
                Assert.Equal("string", TypeOfInitializer(unitB, modelB));

                Assert.Empty(modelNone.GetFunctionOverloads("alpha_only", ["IsoAlpha"]));
                Assert.Empty(modelNone.GetFunctionOverloads("beta_only", ["IsoBeta"]));
                Assert.DoesNotContain(modelNone.GetMixins(), m => m.Name is "OnlyAlpha" or "OnlyBeta");
                Assert.DoesNotContain(modelNone.GetUnits(), u => u.Name is "meter" or "second");
                Assert.Null(TypeOfInitializer(unitNone, modelNone));
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* Best-effort cleanup of loaded test DLL dir. */ }
        }
    }

    private static string? TypeOfInitializer(CompilationUnit unit, SemanticModel model)
    {
        var main = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var variable = main.Body!.Children.OfType<VariableStatement>().Single();
        return model.GetTypeInfo(variable.Initializer).Type?.Display;
    }

    [Fact]
    public void SemanticCompilation_WithExplicitBaseLibraryPath_DoesNotMutateGlobalBaseLibrary()
    {
        var originalBase = LibraryIndex.BaseLibraryPath;
        var tempBase = Path.Combine(AppContext.BaseDirectory, $"base_{Guid.NewGuid():N}.dll");
        var unit = CompilationUnit.FromText("base-check.scs", "func main() {}");
        var compilation = new SemanticCompilation([unit], [CSharpSourcePath], baseLibraryPath: tempBase);

        Assert.Equal(originalBase, LibraryIndex.BaseLibraryPath);
        Assert.Equal(tempBase, compilation.BaseLibraryPath);
        Assert.Contains(tempBase, compilation.Assemblies);
        Assert.Contains(CSharpSourcePath, compilation.Assemblies);
    }
}
