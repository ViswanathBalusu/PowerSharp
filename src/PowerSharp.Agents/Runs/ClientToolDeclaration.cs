// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Agents;

/// <summary>
/// A tool that the client of a run executes itself (FR-AGT-107). The host shows it to the model and never calls it: when the model does, the run ends with the call open, and the result comes
/// with a later request as a <see cref="ClientToolResult"/>. A host takes such tools only when <see cref="AgentHostOptions.AllowClientTools"/> says so.
/// </summary>
/// <param name="Name">
/// The name: 1 to 64 ASCII letters, digits, <c>-</c> and <c>_</c>. It must differ, in more than upper and lower case, from the names of all tools of PowerSharp and of the host, also of those that the
/// host does not offer.
/// </param>
/// <param name="Description">What the tool does, for the model: 1 to 4,000 characters.</param>
/// <param name="Parameters">
/// The JSON Schema of the arguments, whose type is <c>object</c>. The host checks the arguments of the model against it, so a keyword that <c>JsonSchemaValidator</c> cannot check is refused.
/// </param>
public sealed record ClientToolDeclaration(string Name, string Description, JsonElement Parameters);

/// <summary>What a tool of the client answered to a call of the model.</summary>
/// <param name="ToolCallId">The call. It has to be one of <see cref="RunFinished.PendingToolCallIds"/> of the last run of the thread, and still be open.</param>
/// <param name="Result">The result as text. The model gets it as data of somebody whom the host does not know.</param>
/// <param name="IsError">Whether the tool failed.</param>
public sealed record ClientToolResult(string ToolCallId, string Result, bool IsError = false)
{
    /// <summary>Gets the ID that the client gave the message with the result, or <see langword="null"/>. The rules are those of <see cref="RunRequest.MessageId"/>.</summary>
    public string? MessageId { get; init; }
}
