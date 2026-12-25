// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Agents.AgUi;

/// <summary>What the adapter takes from the body of a request. Everything else in it was checked, if AG-UI 1.0 defines it, and left there.</summary>
/// <param name="ThreadId">The thread that the client means.</param>
/// <param name="RunId">The label that the client gives this segment of a run.</param>
/// <param name="Messages">The messages that say where the client is, without those that never go back to a server.</param>
/// <param name="Client">What the person looks at, or <see langword="null"/>.</param>
/// <param name="Context">What the application of the client says about the situation.</param>
/// <param name="Resume">The answers to questions; none when the request does not go on with a run.</param>
/// <param name="WorkspaceId">The workspace that a new thread is for, or <see langword="null"/>.</param>
internal sealed record RunAgentInput(
    string ThreadId,
    string RunId,
    IReadOnlyList<InputMessage> Messages,
    ClientState? Client,
    IReadOnlyList<ClientContextEntry> Context,
    IReadOnlyList<ResumeEntry> Resume,
    string? WorkspaceId)
{
    /// <summary>Gets whether the client wants questions and reports as A2UI surfaces as well (FR-AGT-215).</summary>
    internal bool WantsA2ui { get; init; }

    /// <summary>Gets the tools that the client executes itself (FR-AGT-218).</summary>
    internal IReadOnlyList<ClientToolDeclaration> Tools { get; init; } = [];
}

/// <summary>A message of a request.</summary>
/// <param name="Id">The ID, which says whether the thread has it.</param>
/// <param name="Role">Who said it, as the client claims.</param>
/// <param name="Content">What a person said, as far as the host can use it. It is empty for every other role: the server has what they said.</param>
internal sealed record InputMessage(string Id, InputRole Role, IReadOnlyList<UserInput> Content)
{
    /// <summary>Gets what a message of a tool says, or <see langword="null"/> for every other role. Only a call that waits for the client can have such a result.</summary>
    internal ClientToolResult? Result { get; init; }
}

/// <summary>Whom a message claims to be from.</summary>
internal enum InputRole
{
    /// <summary>The person.</summary>
    User,

    /// <summary>A tool of the client.</summary>
    Tool,

    /// <summary>Anybody else. The host does not listen to it.</summary>
    Other,
}
