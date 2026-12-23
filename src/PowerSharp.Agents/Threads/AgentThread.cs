// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Agents;

/// <summary>A thread without its messages.</summary>
/// <param name="Id">The ID. A client may have chosen it. It is unique among the threads of the principal.</param>
/// <param name="WorkspaceId">The workspace that the thread belongs to.</param>
/// <param name="CreatedAt">When the thread was created.</param>
/// <param name="UpdatedAt">When a message was last added.</param>
/// <param name="MessageCount">The number of messages, with those that are detached.</param>
public sealed record ThreadInfo(string Id, string WorkspaceId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int MessageCount);

/// <summary>One conversation about a workspace, as the server keeps it. It is the only history that the deck agent reads (FR-AGT-024).</summary>
/// <param name="Info">What a list shows of the thread.</param>
/// <param name="Messages">The messages, in the order in which they were added.</param>
public sealed record AgentThread(ThreadInfo Info, IReadOnlyList<ThreadMessage> Messages);
