using System.Reflection;
using Cilica.AsmIO;
using Socordia.Semantics.Binding;
using Xunit;

namespace CompilerCompatibility.Tests;

public class TypeLookupTests
{
    private sealed class LookupModule : IDisposable
    {
        private readonly ModuleResolver _resolver;

        public LookupModule()
        {
            _resolver = new ModuleResolver();
            _resolver.AddTrustedSearchPaths();
            Module = _resolver.Create("LookupTests", new Version(1, 0));
            Module.AsmName = new AssemblyName("LookupTests");
        }

        public ModuleDef Module { get; }
        public ModuleResolver Resolver => _resolver;

        public TypeDef Declare(string @namespace, string name) =>
            Module.CreateType(@namespace, name, TypeAttributes.Public, Resolver.Import(typeof(object)), []);

        public TypeDef DeclareGeneric(string @namespace, string name) =>
            Module.CreateType(@namespace, name, TypeAttributes.Public, Resolver.Import(typeof(object)),
                [new GenericParamType(0, false, "T", GenericParameterAttributes.None, [])]);

        public void Dispose() => _resolver.Dispose();
    }

    [Fact]
    public void FindsATypeInTheRequestedNamespaceBeforeTheWiderModule()
    {
        using var lookup = new LookupModule();
        var local = lookup.Declare("Domain", "Widget");
        var elsewhere = lookup.Declare("Other", "Widget");

        Assert.Same(local, TypeLookup.Find(lookup.Module, "Domain", "Widget", []));
        Assert.Same(elsewhere, TypeLookup.Find(lookup.Module, "Other", "Widget", []));
    }

    [Fact]
    public void FallsBackToAnyNamespaceOfTheModule()
    {
        using var lookup = new LookupModule();
        var widget = lookup.Declare("Domain", "Widget");

        Assert.Same(widget, TypeLookup.Find(lookup.Module, "Elsewhere", "Widget", []));
        Assert.Same(widget, TypeLookup.Find(lookup.Module, null, "Widget", []));
        Assert.Same(widget, TypeLookup.FindInModule(lookup.Module, "Widget"));
        Assert.Null(TypeLookup.FindInModule(lookup.Module, "Missing"));
    }

    [Fact]
    public void FindsAReferencedTypeOnlyInAVisibleNamespace()
    {
        using var lookup = new LookupModule();
        var builder = lookup.Resolver.Import(typeof(System.Text.StringBuilder));

        Assert.Same(builder, TypeLookup.FindInReferences(lookup.Module, ["System.Text"], "StringBuilder"));
        Assert.Null(TypeLookup.FindInReferences(lookup.Module, ["Domain"], "StringBuilder"));
        Assert.Null(TypeLookup.FindInReferences(lookup.Module, [], "StringBuilder"));
    }

    [Fact]
    public void ChecksTheRootNamespaceThenTheDocumentNamespaceForASimpleName()
    {
        using var lookup = new LookupModule();
        var inRoot = lookup.Declare("Root", "Widget");
        var inDocument = lookup.Declare("Doc", "Widget");

        Assert.Same(inRoot, TypeLookup.FindSimple(lookup.Module, "Root", "Doc", "Widget", []));
        Assert.Same(inDocument, TypeLookup.FindSimple(lookup.Module, "Missing", "Doc", "Widget", []));
        Assert.Same(inRoot, TypeLookup.FindSimple(lookup.Module, "Missing", null, "Widget", []));
    }

    [Fact]
    public void FindsAGenericDefinitionInItsNamespaceOrThroughTheSimpleNameFallback()
    {
        using var lookup = new LookupModule();
        var box = lookup.DeclareGeneric("Domain", "Box`1");

        Assert.Same(box, TypeLookup.FindGeneric(lookup.Module, "Domain", "Box`1", "", null, []));
        Assert.Same(box, TypeLookup.FindGeneric(lookup.Module, "", "Box`1", "", null, []));
        Assert.Same(box, TypeLookup.FindInNamespace(lookup.Module, "Domain", "Box`1"));
        Assert.Null(TypeLookup.FindInNamespace(lookup.Module, "Other", "Box`1"));
    }

    [Fact]
    public void FindsAGenericDefinitionOfAReferenceThroughTheResolver()
    {
        using var lookup = new LookupModule();
        lookup.Resolver.Import(typeof(List<int>));
        var list = lookup.Resolver.FindType("System.Collections.Generic.List`1");

        Assert.Same(list, TypeLookup.FindInNamespace(lookup.Module, "System.Collections.Generic", "List`1"));
        Assert.Same(list, TypeLookup.FindGeneric(lookup.Module, "System.Collections.Generic", "List`1", "", null, []));
        Assert.Null(TypeLookup.FindGeneric(lookup.Module, "System.Collections.Generic", "List`2", "", null, []));
    }

    [Fact]
    public void ResolvesAQualifiedNameInTheModuleFirstThenThroughTheResolver()
    {
        using var lookup = new LookupModule();
        var box = lookup.Declare("Lib", "Box");
        var builder = lookup.Resolver.Import(typeof(System.Text.StringBuilder));

        Assert.Same(box, TypeLookup.FindQualified(lookup.Module, "Lib", "Box", "Lib.Box"));
        Assert.Same(builder, TypeLookup.FindQualified(lookup.Module, "System.Text", "StringBuilder",
            "System.Text.StringBuilder"));
        Assert.Null(TypeLookup.FindQualified(lookup.Module, "Lib", "Missing", "Lib.Missing"));
    }

    [Fact]
    public void ResolvesAFullyQualifiedNameInTheModuleFirstThenThroughTheResolver()
    {
        using var lookup = new LookupModule();
        var box = lookup.Declare("Lib", "Box");
        var builder = lookup.Resolver.Import(typeof(System.Text.StringBuilder));

        Assert.Same(box, TypeLookup.FindQualifiedName(lookup.Module, "Lib.Box"));
        Assert.Same(builder, TypeLookup.FindQualifiedName(lookup.Module, "System.Text.StringBuilder"));
        Assert.Null(TypeLookup.FindQualifiedName(lookup.Module, "Box"));
        Assert.Null(TypeLookup.FindQualifiedName(lookup.Module, "Lib.Missing"));
    }
}
