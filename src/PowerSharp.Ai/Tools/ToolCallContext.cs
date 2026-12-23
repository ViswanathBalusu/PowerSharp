// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Ai;

/// <summary>What is different for one call: a server asks the person behind the request, and reports to it, and not to whoever set up the tools.</summary>
internal sealed record ToolCallContext
{
    /// <summary>Gets who approves this call, or <see langword="null"/> for the handler of <see cref="ToolsetOptions.Approval"/>.</summary>
    internal IApprovalHandler? Approval { get; init; }

    /// <summary>Gets for whom a server makes the call, or <see langword="null"/>.</summary>
    internal string? Principal { get; init; }

    /// <summary>Gets who hears of the progress, or <see langword="null"/>.</summary>
    internal IProgress<ProgressInfo>? Progress { get; init; }
}

/// <summary>Ends a call without an outcome, because somebody must be asked first and the answer comes with another call. Nothing has changed then.</summary>
internal abstract class ToolInterruptedException(string message) : Exception(message);
