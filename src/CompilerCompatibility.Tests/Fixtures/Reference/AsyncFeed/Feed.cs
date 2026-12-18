using System.Collections.Generic;

namespace AsyncFeed;

// A real IAsyncEnumerable from the framework only: three values, each produced after an await.
public static class Feed
{
    public static async IAsyncEnumerable<int> Numbers()
    {
        yield return 1;
        await System.Threading.Tasks.Task.Yield();
        yield return 2;
        await System.Threading.Tasks.Task.Yield();
        yield return 3;
    }
}
