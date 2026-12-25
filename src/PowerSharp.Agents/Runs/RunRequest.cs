// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Agents;

/// <summary>Asks for a run of the deck agent (<see cref="AgentHost.StartRunAsync"/>).</summary>
/// <param name="Principal">Who asks. The application makes it from the authenticated request.</param>
/// <param name="WorkspaceId">The workspace.</param>
/// <param name="ThreadId">The thread, which belongs to the workspace.</param>
/// <param name="Input">What the person says: at least one text or file, or nothing when <see cref="RunRequest.ClientToolResults"/> let the conversation go on.</param>
/// <param name="Client">What the person looks at, or <see langword="null"/>. Nobody has checked it; the host drops what the deck does not have.</param>
/// <param name="Channel">The door through which the request came. The application sets it, never the client.</param>
/// <param name="ClientTools">The tools that the client executes, or <see langword="null"/>. They count for this run only, and only when <see cref="AgentHostOptions.AllowClientTools"/> says so (FR-AGT-107).</param>
public sealed record RunRequest(
    Principal Principal,
    string WorkspaceId,
    string ThreadId,
    IReadOnlyList<UserInput> Input,
    ClientState? Client = null,
    ChangeChannel Channel = ChangeChannel.Api,
    IReadOnlyList<ClientToolDeclaration>? ClientTools = null)
{
    /// <summary>
    /// Gets the ID that the client gave its message, or <see langword="null"/>. The message keeps it when it is 1 to 128 letters, digits, <c>-</c>, <c>_</c> and <c>.</c> and the
    /// thread has no other message with it; otherwise the host gives the message one of its own.
    /// </summary>
    public string? MessageId { get; init; }

    /// <summary>Gets messages of the person that come before <see cref="Input"/> and that the thread does not have yet, the oldest first.</summary>
    public IReadOnlyList<EarlierMessage> EarlierMessages { get; init; } = [];

    /// <summary>
    /// Gets where the conversation goes on, or <see langword="null"/> for its end. Going back and adding the message are one step: when the run does not start, the thread is as it
    /// was.
    /// </summary>
    public ThreadPosition? Position { get; init; }

    /// <summary>
    /// Gets what the application of the client says about the situation. Nobody has checked it: the model gets it as data, within <see cref="ContextBudget.ClientContextTokens"/>,
    /// and it is not kept (FR-AGT-220).
    /// </summary>
    public IReadOnlyList<ClientContextEntry> Context { get; init; } = [];

    /// <summary>
    /// Gets the results of the calls that the last run of the thread left to the client (<see cref="RunFinished.PendingToolCallIds"/>). Without <see cref="Input"/> every such call needs one; with a new
    /// message those that are missing count as not executed.
    /// </summary>
    public IReadOnlyList<ClientToolResult> ClientToolResults { get; init; } = [];

    /// <summary>
    /// Gets when the sign-in of <see cref="Principal"/> ends, or <see langword="null"/>, the default, when it does not. A run that still works then ends as failed (<c>PSA4108</c>),
    /// and what it changed before stays. While it waits for an answer the time does not count: the answer brings its own. <see cref="AgentHost.ExtendRun"/> lets a run work longer.
    /// </summary>
    public DateTimeOffset? WorkUntil { get; init; }
}

/// <summary>A message of a person that no run has answered.</summary>
/// <param name="Input">What the person said: at least one text or file.</param>
/// <param name="MessageId">The ID that the client gave it, or <see langword="null"/>. The rules are those of <see cref="RunRequest.MessageId"/>.</param>
public sealed record EarlierMessage(IReadOnlyList<UserInput> Input, string? MessageId = null);

/// <summary>Something that an application says about the situation of the person.</summary>
/// <param name="Description">What it is.</param>
/// <param name="Value">The text.</param>
public sealed record ClientContextEntry(string Description, string Value);

/// <summary>A part of what a person says: a <see cref="TextInput"/> or a <see cref="UploadInput"/>.</summary>
[ModelHierarchy]
public abstract record UserInput
{
    private protected UserInput()
    {
    }
}

/// <summary>Text of a person.</summary>
/// <param name="Text">The text.</param>
public sealed record TextInput(string Text) : UserInput;

/// <summary>A file that a person sends along.</summary>
/// <param name="UploadId">The ID of a file that was uploaded to the workspace before.</param>
public sealed record UploadInput(string UploadId) : UserInput;
