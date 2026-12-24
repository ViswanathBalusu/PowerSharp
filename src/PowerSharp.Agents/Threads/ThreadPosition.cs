// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents;

/// <summary>
/// A point of a thread to go back to (spec 41 section 6.2). The messages after it stay in the store for the record, and the model does not see them any more. The deck does
/// not change: what a run did to it is taken back with <see cref="AgentHost.UndoAsync"/>.
/// </summary>
/// <param name="LastMessageId">The ID of the last message that still counts, or <see langword="null"/> for none, so that the conversation begins again.</param>
public sealed record ThreadPosition(string? LastMessageId)
{
    /// <summary>Gets the beginning of the thread.</summary>
    public static ThreadPosition Beginning { get; } = new((string?)null);
}
