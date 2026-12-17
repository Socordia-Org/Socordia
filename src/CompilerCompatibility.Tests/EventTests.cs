using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// An event is a delegate field behind two accessors: `add_X` combines a handler into the field and `remove_X` takes it
// out again. The event is declared on the type, so C# sees it as a real event.
public class EventTests
{
    private static (Type Counter, Type Globals) Compile()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "events.scs"));
        var assembly = Assembly.LoadFrom(dll);

        return (assembly.GetTypes().Single(type => type.Name == "Counter"),
            assembly.GetTypes().Single(type => type.Name == "Globals"));
    }

    // The event is declared on the type with an add and a remove accessor that the event points at.
    [Fact]
    public void Event_EmitsAddAndRemoveAccessors()
    {
        var (counter, _) = Compile();

        var eventInfo = counter.GetEvent("Changed");
        Assert.NotNull(eventInfo);
        Assert.Equal("add_Changed", eventInfo!.GetAddMethod(true)!.Name);
        Assert.Equal("remove_Changed", eventInfo.GetRemoveMethod(true)!.Name);
    }

    // `+=` combines the handler into the delegate field, so the field's invocation list holds the handlers in
    // subscription order.
    [Fact]
    public void Subscribe_AppendsHandlersInOrder()
    {
        var (counter, globals) = Compile();
        var instance = Activator.CreateInstance(counter)!;

        Subscribe(counter, globals, instance, "onChange");
        Subscribe(counter, globals, instance, "onOther");

        Assert.Equal(new[] { "onChange", "onOther" }, HandlerNames(counter, instance));
    }

    // `-=` removes the one handler it names and keeps the rest in their order.
    [Fact]
    public void Unsubscribe_RemovesOnlyThatHandler()
    {
        var (counter, globals) = Compile();
        var instance = Activator.CreateInstance(counter)!;

        Subscribe(counter, globals, instance, "onChange");
        Subscribe(counter, globals, instance, "onOther");
        Unsubscribe(counter, globals, instance, "onChange");

        Assert.Equal(new[] { "onOther" }, HandlerNames(counter, instance));
    }

    // With no handler subscribed the field is empty, so raising the event has nothing to call.
    [Fact]
    public void NoSubscribers_LeavesTheFieldEmpty()
    {
        var (counter, _) = Compile();
        var instance = Activator.CreateInstance(counter)!;

        Assert.Empty(HandlerNames(counter, instance));
    }

    private static void Subscribe(Type counter, Type globals, object instance, string handler) =>
        globals.GetMethod("subscribe", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [instance, HandlerOf(globals, handler)]);

    private static void Unsubscribe(Type counter, Type globals, object instance, string handler) =>
        globals.GetMethod("unsubscribe", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [instance, HandlerOf(globals, handler)]);

    // A delegate of the event's handler type, bound to the named function of the globals.
    private static Delegate HandlerOf(Type globals, string name)
    {
        var method = globals.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        var handlerType = globals.Assembly.GetTypes().Single(type => type.Name == "ChangeHandler");

        return Delegate.CreateDelegate(handlerType, method);
    }

    // The names of the handlers the event field holds, in invocation order.
    private static List<string> HandlerNames(Type counter, object instance)
    {
        var field = counter.GetField("<Changed>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!;

        return ((Delegate?)field.GetValue(instance))?.GetInvocationList()
            .Select(handler => handler.Method.Name).ToList() ?? [];
    }
}
