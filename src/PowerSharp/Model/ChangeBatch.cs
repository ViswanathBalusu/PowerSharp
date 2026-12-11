// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// The span of one edit that changes many nodes but is one change of the presentation: while a batch is open the mutations of the
/// presentation of its scope node are applied but not recorded one by one, and when the outermost batch is disposed the batch
/// records a single <see cref="ChangeKind.Property"/> change of the scope node, so that <see cref="Presentation.Version"/> increases
/// once per call (FR-MTH-010) and observers see one change of the content of the scope node.
/// </summary>
/// <remarks>
/// A batch over a node that is not part of a presentation does nothing, as every mutation of such a node is unversioned anyway.
/// Batches nest; only the outermost one records. A batch holds a <see cref="MutationScope"/> for its whole span, so the detector of
/// concurrent mutation covers it. Open it with <c>using var batch = ChangeBatch.Begin(node);</c> after the arguments are validated, and
/// finish every step that can fail before the first mutation: the batch records whatever it changed, also when the body throws.
/// </remarks>
internal readonly ref struct ChangeBatch
{
    private readonly PresentationVersion? _stamp;
    private readonly ModelNode? _scope;
    private readonly MutationScope _mutation;

    private ChangeBatch(PresentationVersion stamp, ModelNode scope)
    {
        _mutation = MutationScope.Begin(stamp);
        _stamp = stamp;
        _scope = scope;
        stamp.BeginBatch();
    }

    /// <summary>Opens a batch over the presentation of <paramref name="scope"/>.</summary>
    /// <param name="scope">The node whose content the edit changes; it receives the one recorded change.</param>
    /// <returns>The batch; dispose it when the edit is complete.</returns>
    /// <exception cref="InvalidOperationException">Another thread is inside a mutation of the same presentation (PS0101).</exception>
    internal static ChangeBatch Begin(ModelNode scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var stamp = PresentationVersion.Find(scope);
        return stamp is null ? default : new ChangeBatch(stamp, scope);
    }

    /// <summary>Closes the batch and, for the outermost one that saw a mutation, records the change.</summary>
    public void Dispose()
    {
        if (_stamp is null)
        {
            return;
        }

        _stamp.EndBatch(_scope!);
        _mutation.Dispose();
    }
}
