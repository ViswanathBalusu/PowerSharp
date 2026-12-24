// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agents;

/// <summary>A batch of operations that a person makes directly, not through an agent (<see cref="AgentHost.ApplyUserEditAsync"/>).</summary>
/// <param name="Principal">Who makes it. The application takes it from the authenticated request.</param>
/// <param name="WorkspaceId">The workspace.</param>
/// <param name="Request">
/// The operations. <see cref="ApplyOptions.IfMatchVersion"/> has to be there: the version of the deck that the person saw. What the request says about its origin does not count.
/// </param>
/// <param name="Channel">The door through which the edit came. The application sets it, never the client.</param>
public sealed record UserEdit(Principal Principal, string WorkspaceId, ApplyRequest Request, ChangeChannel Channel = ChangeChannel.Api);

/// <summary>A step of a person through the history of a deck: an undo, a redo, or a checkpoint.</summary>
/// <param name="Principal">Who makes it.</param>
/// <param name="WorkspaceId">The workspace.</param>
/// <param name="IfMatchVersion">The version of the deck that the person saw. Without it the call is refused.</param>
/// <param name="Channel">The door through which the step came. The application sets it, never the client.</param>
public sealed record UserHistoryEdit(Principal Principal, string WorkspaceId, long? IfMatchVersion, ChangeChannel Channel = ChangeChannel.Api);
