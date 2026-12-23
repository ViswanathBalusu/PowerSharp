// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Mcp.Client;

/// <summary>
/// Turns the progress of the library into that of the protocol (FR-AIS-116), whose values must grow with each message. A call can run several operations,
/// each from 0 to 1, such as the dry run before an approval; what does not get further than before is not sent.
/// </summary>
internal sealed class ProgressBridge(Action<McpProgress> send) : IProgress<ProgressInfo>
{
    private readonly Lock _lock = new();
    private double _last = -1;

    /// <summary>Tells the client that the call has begun, also for a tool that reports nothing itself.</summary>
    internal void Start()
    {
        Send(0, null);
    }

    public void Report(ProgressInfo value)
    {
        // Only the kind of work: the current item can be the name of a file.
        Send(value.Fraction, value.Phase.ToString());
    }

    private void Send(double fraction, string? message)
    {
        lock (_lock)
        {
            if (fraction > _last)
            {
                _last = fraction;
                send(new McpProgress(fraction, message));
            }
        }
    }
}
