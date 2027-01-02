using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class MediatorMixinTests
{
    private static (Type Hub, Type Registration) Compile()
    {
        var source = Path.Combine(Path.GetTempPath(), $"mediator_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            class Hub includes Mediator<string>
            {
            }
            func main() { }
            """);

        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([source, .. CompilerRunner.BaseMixinSources]));
        var hub = assembly.GetTypes().Single(type => type.Name == "Hub");
        return (hub, hub.GetMethod("Register")!.ReturnType);
    }

    private static Delegate Handler(Type handlerType, Action<string> action) =>
        Delegate.CreateDelegate(handlerType, action.Target, action.Method);

    [Fact]
    public void Send_InvokesHandlersInRegistrationOrder()
    {
        var (hubType, _) = Compile();
        var hub = Activator.CreateInstance(hubType)!;
        var calls = new List<string>();
        var handlerType = hubType.GetMethod("Register")!.GetParameters()[0].ParameterType;
        var register = hubType.GetMethod("Register")!;
        var send = hubType.GetMethod("Send")!;

        register.Invoke(hub, [Handler(handlerType, message => calls.Add("first:" + message))]);
        register.Invoke(hub, [Handler(handlerType, message => calls.Add("second:" + message))]);
        send.Invoke(hub, ["message"]);

        Assert.Equal(["first:message", "second:message"], calls);
    }

    [Fact]
    public void Send_UsesSnapshotAndHonorsRemoval()
    {
        var (hubType, registrationType) = Compile();
        var hub = Activator.CreateInstance(hubType)!;
        var calls = new List<string>();
        var handlerType = hubType.GetMethod("Register")!.GetParameters()[0].ParameterType;
        var register = hubType.GetMethod("Register")!;
        var send = hubType.GetMethod("Send")!;
        object? second = null;

        register.Invoke(hub, [Handler(handlerType, _ =>
        {
            calls.Add("first");
            registrationType.GetMethod("Remove")!.Invoke(second, null);
            register.Invoke(hub, [Handler(handlerType, _2 => calls.Add("third"))]);
        })]);
        second = register.Invoke(hub, [Handler(handlerType, _ => calls.Add("second"))])!;

        send.Invoke(hub, ["message"]);
        send.Invoke(hub, ["message"]);

        Assert.Equal(["first", "first", "third"], calls);
    }

    [Fact]
    public void Send_PropagatesHandlerExceptionsAndStopsDelivery()
    {
        var (hubType, _) = Compile();
        var hub = Activator.CreateInstance(hubType)!;
        var calls = new List<string>();
        var handlerType = hubType.GetMethod("Register")!.GetParameters()[0].ParameterType;
        var register = hubType.GetMethod("Register")!;
        var send = hubType.GetMethod("Send")!;

        register.Invoke(hub, [Handler(handlerType, _ =>
        {
            calls.Add("before");
            throw new InvalidOperationException("stopped");
        })]);
        register.Invoke(hub, [Handler(handlerType, _ => calls.Add("after"))]);

        var exception = Assert.Throws<TargetInvocationException>(() => send.Invoke(hub, ["message"]));

        Assert.IsType<InvalidOperationException>(exception.InnerException);
        Assert.Equal(["before"], calls);
    }
}
