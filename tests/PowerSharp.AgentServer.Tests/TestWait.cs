// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentServer.Tests;

/// <summary>Waits for what another thread does, with a bound.</summary>
internal static class TestWait
{
    /// <summary>Waits until something holds, and fails when it does not for ten seconds.</summary>
    internal static async Task UntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 1000 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.IsTrue(condition());
    }

    /// <summary>Gives a task some time to end. Its result is left to the caller.</summary>
    internal static async Task ForAsync(Task task, int milliseconds)
    {
        await task.WaitAsync(TimeSpan.FromMilliseconds(milliseconds)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
