// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Ai.TestKit;

/// <summary>A recorded conversation that was loaded from a recording file: the script that replays it and what the file says about itself.</summary>
/// <param name="Script">The script that replays the recording turn by turn.</param>
/// <param name="Name">The name of the recording, or <see langword="null"/>.</param>
/// <param name="Description">A description of what the recording shows, or <see langword="null"/>.</param>
/// <param name="Provider">The provider that produced the responses (for example <c>"hosted"</c> or <c>"local"</c>), or <see langword="null"/>.</param>
/// <param name="ModelId">The model that produced the responses, or <see langword="null"/>.</param>
public sealed record ChatRecording(ChatScript Script, string? Name, string? Description, string? Provider, string? ModelId)
{
    /// <summary>Creates a client that replays the recording; it reports the recorded model ID when the file has one.</summary>
    /// <returns>The client.</returns>
    public ScriptedChatClient CreateClient()
    {
        return ModelId is { Length: > 0 } modelId ? Script.CreateClient(modelId) : Script.CreateClient();
    }
}
