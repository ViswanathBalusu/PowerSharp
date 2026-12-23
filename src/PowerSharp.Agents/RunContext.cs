// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents;

/// <summary>For whom and for what a chat client is asked: what <see cref="AgentHostOptions.ChatClientFactory"/> gets for each run.</summary>
/// <param name="Principal">Who the run acts for.</param>
/// <param name="WorkspaceId">The workspace.</param>
/// <param name="ThreadId">The thread. A client may have chosen the ID.</param>
/// <param name="RunId">The run.</param>
/// <param name="Channel">The door through which the run was started.</param>
public sealed record RunContext(Principal Principal, string WorkspaceId, string ThreadId, string RunId, ChangeChannel Channel);
