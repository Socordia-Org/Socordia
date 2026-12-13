using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class IndexerTests
{
    // Regression: `obj[i]` on a user type calls the indexer's get accessor, compiled as get_Item.
    [Fact]
    public void Indexer_Read_CallsGetAccessor()
    {
        var globals = CompileGlobals("indexer_box.scs");
        var box = CreateBox(globals);

        var read = globals.GetMethod("read", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal(5, read.Invoke(null, [box]));
    }

    // Regression: `obj[i] = v` on a user type calls the indexer's set accessor, compiled as set_Item.
    [Fact]
    public void Indexer_Write_CallsSetAccessor()
    {
        var globals = CompileGlobals("indexer_box.scs");
        var box = CreateBox(globals);

        var write = globals.GetMethod("write", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        write.Invoke(null, [box, 7]);
    }

    private static Type CompileGlobals(string fixture)
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var asm = Assembly.LoadFrom(dll);
        return asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals");
    }

    // The Box type has no constructor the test needs, so an uninitialized instance is enough for its accessors.
    private static object CreateBox(Type globals)
    {
        var box = globals.Assembly.GetTypes().Single(t => t.Name == "Box");
        return System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(box);
    }
}
