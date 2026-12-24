// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Agents.AgUi;

/// <summary>The answer to one interrupt.</summary>
/// <param name="InterruptId">The interrupt, which is an interaction of the host.</param>
/// <param name="IsCancelled">Whether the person closed the question without an answer.</param>
/// <param name="Payload">The answer, or <see langword="null"/>. The host checks it against the schema of the question.</param>
internal sealed record ResumeEntry(string InterruptId, bool IsCancelled, JsonElement? Payload)
{
    /// <summary>Makes the answer for the host.</summary>
    internal InteractionResponse ToResponse()
    {
        return IsCancelled
            ? new InteractionResponse(InterruptId, InteractionStatus.Cancelled)
            : new InteractionResponse(InterruptId, InteractionStatus.Resolved, Payload);
    }
}
