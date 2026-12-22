// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Threading;

namespace PowerSharp.Animation;

// The root and the creation of the timing of a slide, a layout or a master (T20.04.07, FR-ANI-001, FR-ANI-002, FR-ANI-009).
public sealed partial class SlideTiming
{
    private readonly object _rootGate = new();

    // The root slot of the tree (p:tnLst): the one p:par that holds every other node.
    private ParallelTimeNode? _root;

    /// <summary>Initializes an empty timing without a root. The part that owns it adds it with the root through <see cref="Create"/>.</summary>
    internal SlideTiming()
    {
    }

    /// <summary>
    /// Gets the root of the tree (<c>p:tnLst</c>): the parallel container that holds every other time node (FR-ANI-002). A timing
    /// that was created by <c>GetOrCreateTiming()</c> has it from the start, with <see cref="TimeNodeType.TimingRoot"/> as its node
    /// type, indefinite duration and <see cref="TimeNodeRestart.Never"/>, as PowerPoint writes it (spec 20 section 6.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A timing that was read without a root container gets one the first time this property is read: it is the root that edits of
    /// the timing need, and it is created without being counted as a mutation, so that reading the property of an unchanged
    /// presentation does not change its version. Use <see cref="HasRoot"/> to ask without creating it. A root that a file
    /// declares without <c>nodeType</c> is kept as read and is the root all the same.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The timing is read-only (<see cref="IsReadOnly"/>).</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public ParallelTimeNode Root => Volatile.Read(ref _root) ?? CreateRoot();

    /// <summary>Gets a value indicating whether the timing has a root container; <see langword="false"/> only for a timing read from a file without one that no edit has asked for yet.</summary>
    public bool HasRoot => Volatile.Read(ref _root) is not null;

    /// <summary>Gets the root of the tree, or <see langword="null"/> when the timing has none, without creating it.</summary>
    internal ParallelTimeNode? RootOrNull => Volatile.Read(ref _root);

    /// <inheritdoc/>
    internal override string DiagnosticName => "the timing of " + (Parent?.DiagnosticName ?? "a page");

    /// <summary>Creates a timing with its <c>tmRoot</c> root container, ready to be attached to a slide, a layout or a master.</summary>
    /// <returns>The timing.</returns>
    internal static SlideTiming Create()
    {
        var timing = new SlideTiming();
        _ = timing.CreateRoot();
        return timing;
    }

    /// <summary>Replaces the root of the tree. The IDs of the new tree are reserved or allocated before it is attached.</summary>
    /// <param name="root">The new root, or <see langword="null"/> to empty the slot.</param>
    /// <exception cref="InvalidOperationException"><paramref name="root"/> is owned elsewhere.</exception>
    internal void SetRoot(ParallelTimeNode? root)
    {
        if (ReferenceEquals(_root, root))
        {
            return;
        }

        root?.ThrowIfCannotAttachTo(this);
        if (root is not null)
        {
            AssignIds(root, ModelJournal.FindAllocators(this, root));
        }

        bool wasPresent = _root is not null;
        InvalidateIndex();
        _ = SetChild(ref _root, root);
        InvalidateIndex();
        if (wasPresent != (root is not null))
        {
            OnRootPresenceChanged(root is not null);
        }
    }

    // Creates the tmRoot container of canonical structure (spec 20 section 6.2). Attaching the root is not a mutation: the timing is
    // not observably different, and it only ever creates what the schema requires.
    private ParallelTimeNode CreateRoot()
    {
        ThrowIfReadOnly();
        lock (_rootGate)
        {
            if (_root is { } existing)
            {
                return existing;
            }

            var root = new ParallelTimeNode();
            root.Timing.Duration = TimeValue.Indefinite;
            root.Timing.Restart = TimeNodeRestart.Never;
            root.Timing.NodeType = TimeNodeType.TimingRoot;

            // A rollback does not undo a read, so the root stays and keeps its ID: the journal of a transaction does not hear of it.
            AssignIds(root, journal: null);
            root.AttachTo(this);
            InvalidateIndex();
            Volatile.Write(ref _root, root);
            OnRootPresenceChanged(present: true);
            return root;
        }
    }

    // The root is the first known child of p:timing: when it appears or goes, the anchors of the preserved content follow it.
    private void OnRootPresenceChanged(bool present)
    {
        PreservedContent? preserved = PreservedOrNull;
        if (preserved is null)
        {
            return;
        }

        if (present)
        {
            preserved.OnChildInserted(0);
        }
        else
        {
            preserved.OnChildrenRemoved(0, 1);
        }
    }
}
