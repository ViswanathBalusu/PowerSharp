// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.AgentInterface.History;

/// <summary>
/// One applied batch of operations in the operation log of a presentation (spec 40 EN-14, FR-ENH-260): when it was applied, by whom, the
/// presentation versions around it and the operations as JSON.
/// </summary>
/// <param name="Sequence">The number of the entry in its log: 1 for the first, then 2, 3 and so on, in the order the batches were applied.</param>
/// <param name="Timestamp">
/// The time the batch was applied, read from the <c>TimeProvider</c> of the create or load options, in UTC (offset zero).
/// </param>
/// <param name="Actor">
/// The actor the caller gave (<c>ApplyOptions.Actor</c>, else <c>OperationLogOptions.DefaultActor</c>), or <see langword="null"/> when there is none.
/// </param>
/// <param name="VersionBefore">The presentation version before the batch; replaying the entry needs a deck at this version.</param>
/// <param name="VersionAfter">The presentation version after the batch.</param>
/// <param name="OperationsJson">
/// The operations of the batch that were applied, in batch order, as a compact JSON array with the <c>op</c> discriminator of spec 38 section 6.1,
/// written with the contracts of the operation registry of the engine that applied them: the same text for the same operations, whatever the
/// culture. Operations that failed in a partial batch are not in it, so the array holds what a replay must apply.
/// </param>
public sealed record OperationLogEntry(
    long Sequence,
    DateTimeOffset Timestamp,
    string? Actor,
    long VersionBefore,
    long VersionAfter,
    string OperationsJson);
