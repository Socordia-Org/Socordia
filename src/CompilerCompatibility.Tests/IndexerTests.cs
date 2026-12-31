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

    // `s.Items[0]` and `s.items[i]` on a property and a field: both read and write the element of the array.
    [Fact]
    public void IndexedPropertyAndField_CanBeReadAndWritten()
    {
        var globals = CompileGlobals("indexer_member.scs");
        var shelf = globals.GetMethod("makeShelf")!.Invoke(null, null)!;

        Assert.Equal(1, Call(globals, "readProperty", shelf));
        Call(globals, "writeProperty", shelf, 9);
        Assert.Equal(9, Call(globals, "readProperty", shelf));
        Assert.Equal(9, Call(globals, "readField", shelf, 0));

        Call(globals, "addProperty", shelf, 1);
        Assert.Equal(10, Call(globals, "readProperty", shelf));

        Call(globals, "writeField", shelf, 1, 8);
        Assert.Equal(8, Call(globals, "readField", shelf, 1));

        Call(globals, "addField", shelf, 1, 2);
        Assert.Equal(10, Call(globals, "readField", shelf, 1));
    }

    // `self.Items[0] = v` and `self.Items[0] += v` inside a method write through the property.
    [Fact]
    public void IndexedProperty_InsideTheType_UsesTheSelfReceiver()
    {
        var globals = CompileGlobals("indexer_member.scs");
        var shelf = globals.GetMethod("makeShelf")!.Invoke(null, null)!;
        var shelfType = shelf.GetType();

        shelfType.GetMethod("SetPropertyFirst")!.Invoke(shelf, [4]);
        Assert.Equal(4, Call(globals, "readProperty", shelf));

        shelfType.GetMethod("AddPropertyFirst")!.Invoke(shelf, [3]);
        Assert.Equal(7, Call(globals, "readProperty", shelf));
    }

    // `bag[^1]` on a user type reads its `Length` (3) and passes `3 - 1 = 2` to the indexer, which returns 2 * 10.
    [Fact]
    public void Indexer_FromEnd_UsesTheLengthProperty()
    {
        var globals = CompileGlobals("Features/custom-indexer-from-end.scs");
        var bag = Call(globals, "makeBag");

        Assert.Equal(20, Call(globals, "lastOfBag", bag));
    }

    // `bag[^1]` on a type whose indexer takes a `System.Index` passes the Index itself: GetOffset(3) is 2, so 20.
    [Fact]
    public void Indexer_TakingIndex_ReceivesTheFromEndIndex()
    {
        var globals = CompileGlobals("Features/indexer-takes-index.scs");
        var bag = Call(globals, "makeBag");

        Assert.Equal(20, Call(globals, "readFromEnd", bag));
    }

    // `s[1..^1]` on a type whose indexer takes a `System.Range` passes both bounds as Index values: start 1, end
    // from the end of 5 elements, so 1 * 10 + 4 = 14.
    [Fact]
    public void Indexer_TakingRange_ReceivesBothBoundsAsIndices()
    {
        var globals = CompileGlobals("Features/indexer-takes-range.scs");
        var span = Call(globals, "makeSegment");

        Assert.Equal(14, Call(globals, "readRange", span));
    }

    // A range on a type without an indexer that takes a `System.Range` is a compile error, not a guess.
    [Fact]
    public void Indexer_RangeWithoutRangeIndexer_IsReported()
    {
        var path = Path.Combine(Path.GetTempPath(), $"range_without_indexer_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, """
            import System;

            class Plain includes Constructor {
                let items: mut i32[];
            }

            func slice(p: Plain) -> i32 {
                return p[1..2];
            }

            func main() {
            }
            """);

        try
        {
            var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileLibrary(path));
            Assert.Contains("requires an indexer that takes a `System.Range`", error.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // `^0` names the position after the last element, so it is rejected as an index.
    [Fact]
    public void FromEnd_ZeroIsReported()
    {
        var path = Path.Combine(Path.GetTempPath(), $"from_end_zero_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, """
            func last(values: i32[]) -> i32 {
                return values[^0];
            }

            func main() {
            }
            """);

        try
        {
            var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileLibrary(path));
            Assert.Contains("is not a valid index", error.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static object? Call(Type globals, string name, params object[] arguments) =>
        globals.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, arguments);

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
