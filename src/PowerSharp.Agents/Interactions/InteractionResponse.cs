// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;

namespace PowerSharp.Agents;

/// <summary>The answer to an <see cref="Interaction"/>. Free text never is one (FR-AGT-142).</summary>
/// <param name="InteractionId">The ID of the interaction.</param>
/// <param name="Status">Whether the person answered. An approval or an outline review that is cancelled counts as declined.</param>
/// <param name="Payload">The answer, which matches <see cref="Interaction.ResponseSchema"/>, or <see langword="null"/> when the person did not answer.</param>
public sealed record InteractionResponse(string InteractionId, InteractionStatus Status, JsonElement? Payload = null);

/// <summary>Answers the questions of a run that waits (<see cref="AgentHost.ResumeRunAsync"/>).</summary>
/// <param name="Principal">Who answers. The application makes it from the authenticated request.</param>
/// <param name="RunId">The run.</param>
/// <param name="Responses">An answer to every question that is open.</param>
/// <param name="Client">
/// What the person looks at, or <see langword="null"/>. It is checked like that of a <see cref="RunRequest"/>. The model is not told of it, because what it was told at the start
/// of the run does not change.
/// </param>
public sealed record ResumeRequest(Principal Principal, string RunId, IReadOnlyList<InteractionResponse> Responses, ClientState? Client = null);
