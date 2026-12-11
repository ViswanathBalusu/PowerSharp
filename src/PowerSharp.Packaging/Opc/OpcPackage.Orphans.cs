// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Opc;

public sealed partial class OpcPackage
{
    /// <summary>
    /// Finds the orphan parts of the package (FR-PKG-184): the parts that cannot be reached from the package relationships by following
    /// internal relationships, from a part to the parts that its relationships denote, in any number of steps.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The walk starts at <see cref="Relationships"/> and reads the relationships of every part it reaches, so the relationships part of each
    /// reachable part is read once (and kept, FR-PKG-188); the content of parts is never read. Relationships that cannot lead to a part are
    /// skipped: external targets (FR-PKG-155), internal targets that do not resolve to a part name, and dangling targets, which name a part
    /// that does not exist (FR-PKG-154). Cycles are followed once, and a part that is reachable only from an orphan is an orphan too. The
    /// fragment of a target does not matter; part names compare without regard to the case of ASCII letters (FR-PKG-103).
    /// </para>
    /// <para>
    /// Relationships parts are never reported, not even a relationships part that stayed an ordinary part because its source part does not exist.
    /// Signature parts count as reachable when the package relationships or the relationships of a reachable part lead to them, as the origin
    /// part and its signatures normally are (FR-PKG-207); nothing else is exempt.
    /// </para>
    /// </remarks>
    /// <returns>The orphan parts in package order; empty when every part is reachable.</returns>
    /// <exception cref="ObjectDisposedException">The relationships of a reachable part were not read yet, and the package was disposed or its operation has ended.</exception>
    /// <exception cref="ResourceLimitExceededException">The relationships part of a reachable part exceeds a limit, for example <c>MaxRelationshipsPerPart</c>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public IReadOnlyList<OpcPart> FindOrphanParts()
    {
        CancellationCheckpoint checkpoint = _scope.CreateCheckpoint();
        var reached = new HashSet<PartName>();
        var pending = new Stack<OpcPart>();
        Visit(Relationships, reached, pending);
        while (pending.Count > 0)
        {
            checkpoint.Tick();
            Visit(pending.Pop().Relationships, reached, pending);
        }

        var orphans = new List<OpcPart>();
        foreach (OpcPart part in Parts)
        {
            checkpoint.Tick();
            if (!reached.Contains(part.Name) && !part.Name.IsRelationshipsPart)
            {
                orphans.Add(part);
            }
        }

        return orphans;
    }

    // Queues every existing part that an internal relationship of the collection denotes and that was not reached before.
    private void Visit(RelationshipCollection relationships, HashSet<PartName> reached, Stack<OpcPart> pending)
    {
        foreach (Relationship relationship in relationships)
        {
            if (relationship.TargetMode == TargetMode.Internal
                && relationship.ResolvedTarget is { } target
                && GetPart(target) is { } part
                && reached.Add(part.Name))
            {
                pending.Push(part);
            }
        }
    }
}
