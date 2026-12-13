using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `Disposable` adds `Dispose`, which calls the `Dispose` of every field, and makes the type claim `System.IDisposable`.
public class DisposableMixinTests
{
    // The output gets a namespace of its own, so it can be loaded beside the output of another test that compiles the
    // same way - both would otherwise be one assembly identity.
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "disposable.scs"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "Disposable.scs")
        ], "--root-namespace", "DisposableMixinTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == arguments.Length)
            .Invoke(arguments);

    // The type claims the interface and the generated method is the one the runtime maps to it.
    [Fact]
    public void Dispose_IsMappedToTheInterface()
    {
        var outer = Named("Outer");

        Assert.Contains(typeof(IDisposable), outer.GetInterfaces());

        var map = outer.GetInterfaceMap(typeof(IDisposable));
        var target = Assert.Single(map.TargetMethods);

        Assert.Equal("Dispose", Assert.Single(map.InterfaceMethods).Name);
        Assert.Equal("Dispose", target.Name);
        Assert.True(target.IsVirtual);
        Assert.True(target.IsFinal);
    }

    // The generated method forwards the call to the field, which is what the exception of the field proves.
    [Fact]
    public void Dispose_CallsTheDisposeOfTheField()
    {
        var inner = New(Named("Inner"), 1);
        var outer = New(Named("Outer"), inner);

        var thrown = Assert.Throws<TargetInvocationException>(() => outer.GetType()
            .GetMethod("Dispose", BindingFlags.Public | BindingFlags.Instance)!
            .Invoke(outer, null));

        Assert.Contains("inner disposed", thrown.InnerException!.Message);
    }

    // A field whose own Dispose does nothing makes the generated one do nothing as well.
    [Fact]
    public void Dispose_OfAQuietField_DoesNothing()
    {
        var quiet = New(Named("Quiet"), 1);
        var holder = New(Named("Holder"), quiet);

        holder.GetType().GetMethod("Dispose", BindingFlags.Public | BindingFlags.Instance)!.Invoke(holder, null);
    }

    // The mixin fits a struct, which the generated parameterless constructor shows as well.
    [Fact]
    public void Struct_CanIncludeTheMixin()
    {
        var holder = Named("Holder");

        Assert.Contains(typeof(IDisposable), holder.GetInterfaces());
        Assert.Contains(holder.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
            ctor => ctor.GetParameters().Length == 0);
    }
}
