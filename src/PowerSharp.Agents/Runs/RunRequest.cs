// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Agents;

/// <summary>Asks for a run of the deck agent (<see cref="AgentHost.StartRunAsync"/>).</summary>
/// <param name="Principal">Who asks. The application makes it from the authenticated request.</param>
/// <param name="WorkspaceId">The workspace.</param>
/// <param name="ThreadId">The thread, which belongs to the workspace.</param>
/// <param name="Input">What the person says: at least one text or file.</param>
/// <param name="Client">What the person looks at, or <see langword="null"/>. Nobody has checked it; the host drops what the deck does not have.</param>
/// <param name="Channel">The door through which the request came. The application sets it, never the client.</param>
public sealed record RunRequest(
    Principal Principal,
    string WorkspaceId,
    string ThreadId,
    IReadOnlyList<UserInput> Input,
    ClientState? Client = null,
    ChangeChannel Channel = ChangeChannel.Api);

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
