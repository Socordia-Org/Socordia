namespace Socordia.Core.CompilerService;

// Updates the delegate a field-backed event holds. A subscription and a removal each read, combine and store the field,
// so two of them at once would lose one update. The lock makes each update whole; `lock` releases it even when the
// combination throws.
public static class EventHandlers
{
    private static readonly object Gate = new();

    public static Delegate? Add(ref Delegate? field, Delegate? handler)
    {
        lock (Gate)
        {
            field = Delegate.Combine(field, handler);
            return field;
        }
    }

    public static Delegate? Remove(ref Delegate? field, Delegate? handler)
    {
        lock (Gate)
        {
            field = Delegate.Remove(field, handler);
            return field;
        }
    }
}
