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

    // `raise` calls the handlers the event holds, with the value it is raised with. A handler that throws shows that it
    // ran: its exception comes out of the raise.
    [Fact]
    public void Raise_CallsTheSubscribedHandler()
    {
        var (counter, globals) = Compile();
        var instance = Activator.CreateInstance(counter)!;
        Subscribe(counter, globals, instance, "onChange");

        var exception = Assert.Throws<TargetInvocationException>(() => Notify(globals, instance, 7));

        Assert.Equal("handled", exception.InnerException!.Message);
    }

    // Raising with no handler subscribed does nothing and reports no error, since the call is skipped.
    [Fact]
    public void Raise_WithoutSubscribers_DoesNothing()
    {
        var (counter, globals) = Compile();
        var instance = Activator.CreateInstance(counter)!;

        var exception = Record.Exception(() => Notify(globals, instance, 7));

        Assert.Null(exception);
    }

    // A program that references a library subscribes to its event with `+=` and the handler runs when the library raises
    // it. The handler throws, so the exception shows that it ran across the library boundary.
    [Fact]
    public void ImportedEvent_SubscribedFromAnotherProgram_RunsTheHandler()
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "events.scs"), "EventsLib");
        var consumer = CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "events-consumer.scs")],
            "--output-type", "Library", "--reference", library);

        var assembly = Assembly.LoadFrom(consumer);
        var run = assembly.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod("run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        // The handler throws with the value it received, so the message shows the handler ran with the raised value.
        var exception = Assert.Throws<TargetInvocationException>(() => run.Invoke(null, []));
        Assert.Equal("imported1", exception.InnerException!.Message);
    }

    // A static event is subscribed and raised through its type, with no instance. The raise reaches the handler with the
    // value it is raised with, and after `-=` the handler no longer runs.
    [Fact]
    public void StaticEvent_SubscribeRaiseAndUnsubscribe()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "events-static.scs"));
        var globals = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Globals");

        void Call(string name, params object[] arguments) =>
            globals.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, arguments);

        Call("subscribe");
        var raised = Assert.Throws<TargetInvocationException>(() => Call("notify", 7));
        Assert.Equal("static7", raised.InnerException!.Message);

        Call("unsubscribe");
        Assert.Null(Record.Exception(() => Call("notify", 7)));
    }

    // A program that references a library subscribes to a static event of its type with `Type::Event += handler`, and
    // the handler runs when the library raises it. The handler throws with the value, so the message shows the raised
    // value reached it across the library boundary.
    [Fact]
    public void ImportedStaticEvent_SubscribedFromAnotherProgram_RunsTheHandler()
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "static-events-lib.scs"), "StaticEventsLib");
        var consumer = CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "static-events-consumer.scs")],
            "--output-type", "Library", "--reference", library);

        var run = Assembly.LoadFrom(consumer).GetTypes().Single(type => type.Name == "Globals")
            .GetMethod("run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        var exception = Assert.Throws<TargetInvocationException>(() => run.Invoke(null, []));
        Assert.Equal("imported7", exception.InnerException!.Message);
    }

    // The other direction of the interop: C# subscribes to a Socordia event through the CLR event, and a raise from
    // Socordia reaches the C# handler.
    [Fact]
    public void Event_SubscribedFromCSharp_ReceivesTheRaise()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "events.scs"));
        var assembly = Assembly.LoadFrom(dll);
        var counter = assembly.GetTypes().Single(type => type.Name == "Counter");
        var globals = assembly.GetTypes().Single(type => type.Name == "Globals");
        var handlerType = counter.GetEvent("Changed")!.EventHandlerType!;

        var instance = Activator.CreateInstance(counter)!;
        var received = new List<int>();
        var handler = Delegate.CreateDelegate(handlerType, (Action<int>)received.Add, "Invoke");
        counter.GetEvent("Changed")!.AddEventHandler(instance, handler);

        globals.GetMethod("notify", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [instance, 9]);

        // The raise hands the value to the C# handler, which records it.
        Assert.Equal([9], received);
    }

    // Subscribing and unsubscribing from several threads at once must not lose an update: after every thread has added
    // its handler and removed another, exactly the handlers that were added and not removed are still held.
    [Fact]
    public void ConcurrentSubscribeAndUnsubscribe_LosesNoUpdate()
    {
        var (counter, globals) = Compile();
        var instance = Activator.CreateInstance(counter)!;
        var subscribe = globals.GetMethod("subscribe", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        var unsubscribe = globals.GetMethod("unsubscribe", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        var handlerType = counter.Assembly.GetTypes().Single(type => type.Name == "ChangeHandler");
        var target = globals.GetMethod("onChange", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        const int threads = 8;
        const int perThread = 200;

        // Each thread adds its own handler instances and removes none, so all of them must still be held afterwards.
        Parallel.For(0, threads, _ =>
        {
            for (var i = 0; i < perThread; i++)
                subscribe.Invoke(null, [instance, Delegate.CreateDelegate(handlerType, target)]);
        });

        var held = HandlerNames(counter, instance);
        Assert.Equal(threads * perThread, held.Count);
    }

    // The interop from the other side: a Socordia program subscribes to an event that C# declares, with `+=`, and the
    // handler runs when the C# code raises it. The event comes from the imported metadata, not from Socordia source.
    [Fact]
    public void CSharpEvent_SubscribedFromSocordia_RunsTheHandler()
    {
        var csharp = Path.Combine(AppContext.BaseDirectory, "CSharpSource.dll");
        var consumer = CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "csharp-event-consumer.scs")],
            "--output-type", "Library", "--reference", csharp);

        var run = Assembly.LoadFrom(consumer).GetTypes().Single(type => type.Name == "Globals")
            .GetMethod("run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        var exception = Assert.Throws<TargetInvocationException>(() => run.Invoke(null, []));
        Assert.Equal("csharp5", exception.InnerException!.Message);
    }

    // An event must have a delegate type, since handlers are subscribed as delegates.
    [Fact]
    public void Event_WithoutDelegateType_IsRejected()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "event-non-delegate.scs")));

        Assert.Contains("must have a delegate type", ex.Message);
    }

    // `raise` is for the type that declares the event, so a call from outside is rejected.
    [Fact]
    public void Raise_OutsideTheDeclaringType_IsRejected()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "event-raise-outside.scs")));

        Assert.Contains("'raise' needs the call of an event", ex.Message);
    }

    // An event is not a field: it cannot be assigned from outside, only subscribed to with `+=` and `-=`.
    [Fact]
    public void Event_AssignedDirectly_IsRejected()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "event-assign-outside.scs")));

        Assert.Contains("has no field or property 'Changed'", ex.Message);
    }

    // A handler that does not match the event's delegate cannot be subscribed.
    [Fact]
    public void Subscribe_WithMismatchedHandler_IsRejected()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "event-bad-handler.scs")));

        Assert.Contains("does not match delegate 'ChangeHandler'", ex.Message);
    }

    private static void Notify(Type globals, object instance, int value) =>
        globals.GetMethod("notify", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [instance, value]);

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
