using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class TypedMacroTests
{
    // Regression: a typed macro call is expanded in the body compilation, so its template is compiled into main.
    [Fact]
    public void TypedMacro_IsExpandedIntoTheBody()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "typed_macro.scs"));
        var asm = Assembly.LoadFrom(dll);
        var globals = asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals");

        var main = globals.GetMethod("main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.True(main.GetMethodBody()!.GetILAsByteArray()!.Length > 1);
    }

    // Regression: a macro can match the argument's AST node and paste a captured node into its template.
    [Fact]
    public void MatchNode_ExpandsWithCapturedArgument()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "match_node_macro.scs"));
        var asm = Assembly.LoadFrom(dll);
        var main = CompilerRunner.ProgramGlobals(asm)
            .GetMethod("main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        var output = new StringWriter();
        var original = Console.Out;
        Console.SetOut(output);
        try
        {
            main.Invoke(null, null);
        }
        finally
        {
            Console.SetOut(original);
        }

        var lines = output.ToString()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Contains("4242", lines);
    }

    // A typed macro body can ask the type system for the members of the argument's type.
    [Fact]
    public void HasMember_ChoosesBranchFromTypeMembers()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "typed_macro_member.scs"));
        var asm = Assembly.LoadFrom(dll);
        var main = CompilerRunner.ProgramGlobals(asm)
            .GetMethod("main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        var output = new StringWriter();
        var original = Console.Out;
        Console.SetOut(output);
        try
        {
            main.Invoke(null, null);
        }
        finally
        {
            Console.SetOut(original);
        }

        var lines = output.ToString()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(["member", "none"], lines);
    }

    // A typed macro body can ask the type system whether the argument implements an interface, for types declared in
    // source and for runtime types.
    [Fact]
    public void Implements_ChoosesBranchFromInterfaces()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "typed_macro_implements.scs"));
        var asm = Assembly.LoadFrom(dll);
        var main = CompilerRunner.ProgramGlobals(asm)
            .GetMethod("main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        var output = new StringWriter();
        var original = Console.Out;
        Console.SetOut(output);
        try
        {
            main.Invoke(null, null);
        }
        finally
        {
            Console.SetOut(original);
        }

        var lines = output.ToString()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(["shape", "not-shape", "comparable", "plain", "area", "no-area"], lines);
    }
}
