using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Xunit;

namespace CompilerCompatibility.Tests;

// LINQ to Objects and LINQ to XML: a query over an in-memory list, and over the child elements of an XElement.
public class LinqFixtureTests
{
    [Fact]
    public void LinqToObjects_QueriesAList()
    {
        var globals = CompileGlobals("linq-to-objects.scs");

        Assert.Equal(new[] { 2, 4 }, IntValues(Call(globals, "evens_doubled", new List<int> { -1, 1, 2 })));
        Assert.Equal(new[] { 101, 102 }, IntValues(Call(globals, "shifted", new List<int> { 1, 2 })));
    }

    [Fact]
    public void LinqToXml_QueriesTheChildElements()
    {
        var globals = CompileGlobals("linq-to-xml.scs", XmlLinqAssembly);
        var root = XElement.Parse("<root><item>a</item><other>b</other><item>c</item></root>");

        Assert.Equal(new[] { "a", "c" }, TextValues(Call(globals, "item_values", root)));
    }

    // The XML fixture needs System.Xml.Linq, which the compiler does not load by default, so it is passed as a reference.
    private static readonly string XmlLinqAssembly = typeof(XElement).Assembly.Location;

    private static int[] IntValues(object? result) =>
        ((IEnumerable)result!).Cast<int>().ToArray();

    private static string[] TextValues(object? result) =>
        ((IEnumerable)result!).Cast<object>().Select(value => value.ToString()!).ToArray();

    private static object? Call(Type globals, string name, params object[] arguments) =>
        globals.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, arguments);

    private static Type CompileGlobals(string fixture, params string[] references)
    {
        var arguments = references.SelectMany(path => new[] { "--reference", path }).ToArray();
        var dll = CompilerRunner.CompileWith([Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", fixture)],
            arguments);
        var asm = Assembly.LoadFrom(dll);
        return asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals");
    }
}
