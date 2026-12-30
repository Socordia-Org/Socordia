using System.Linq.Expressions;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class TreeStoreQuery;

// The shape of a document collection such as LiteDB's: the overload that takes a tree is not the first one.
public interface ITreeStore<T>
{
    bool Find(TreeStoreQuery query);
    bool Find(TreeStoreQuery query, int skip);
    bool Find(Expression<Func<T, bool>> predicate);
}

public class TreeStore<T> : ITreeStore<T>
{
    public bool Find(TreeStoreQuery query) => false;
    public bool Find(TreeStoreQuery query, int skip) => false;
    public bool Find(Expression<Func<T, bool>> predicate) => predicate.Body is BinaryExpression;
}

public static class TreeStores
{
    public static ITreeStore<T> Create<T>() => new TreeStore<T>();
}

// What a library that works by reflection relies on.
public class LibraryBindingTests
{
    [Fact]
    public void LambdaWithAParameter_BindsToTheTreeOverload()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            import CompilerCompatibility.Tests;
            import System;
            import System.Linq.Expressions;

            public class Book { public let mut Id: i32; }

            func probe() -> bool {
                let books = TreeStores::Create<Book>();
                return books.Find((b: Book) => b.Id == 1);
            }

            func main() { }
            """)], "--lang-version", "experimental", "--reference", typeof(TreeStores).Assembly.Location));

        Assert.Equal(true, CompilerRunner.ProgramGlobals(assembly).GetMethod("probe")!.Invoke(null, null));
    }

    [Fact]
    public void Properties_AreVisibleToReflection()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileLibrary(Source("""
            public class Book {
                public prop Title: string { get; set; }
                public prop Id: i32 -> 7;
                private prop Secret: i32 { get; set; }
                public static prop Count: i32 -> 1;
            }

            public class Author(name: string) { }
            """)));

        var book = assembly.GetTypes().Single(type => type.Name == "Book");
        var title = book.GetProperty("Title")!;
        var instance = Activator.CreateInstance(book);
        title.SetValue(instance, "Dune");

        Assert.Equal("Dune", title.GetValue(instance));
        Assert.Equal(typeof(string), title.PropertyType);
        Assert.False(book.GetProperty("Id")!.CanWrite);
        Assert.Null(book.GetProperty("Secret"));
        Assert.True(book.GetProperty("Count")!.GetMethod!.IsStatic);
        Assert.Equal(["Id", "Title"], book.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name).Order());
        Assert.NotNull(assembly.GetTypes().Single(type => type.Name == "Author").GetProperty("name"));
    }

    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"binding_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }
}
