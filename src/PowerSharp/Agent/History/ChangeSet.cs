// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface.History;

namespace PowerSharp.AgentInterface;

/// <summary>Where a <see cref="ChangeSet"/> came from (spec 38 section 6.5, FR-AIX-150).</summary>
public enum ChangeSetSource
{
    /// <summary>A committed transaction: an applied batch of operations, or any other work that ran inside one transaction.</summary>
    Batch,

    /// <summary>One mutation of the presentation made outside a transaction and outside a scope: one public mutating call.</summary>
    Call,

    /// <summary>Everything that happened between <see cref="PresentationHistory.BeginChangeSet"/> and the end of the scope it returned.</summary>
    Scope,
}

/// <summary>
/// The changes that history keeps as one step (spec 38 section 6.5, FR-AIX-150): an applied batch, one public mutating call, or the work of an
/// explicit <see cref="ChangeSetScope"/>. A change set holds a reversible description of each change, in the order the changes happened, and
/// reports what holding it costs (<see cref="SizeBytes"/>), which is what <see cref="HistoryOptions.MaxBytes"/> limits.
/// </summary>
/// <remarks>
/// <para>
/// Change sets are read-only and belong to the <see cref="PresentationHistory"/> that recorded them; they are listed in
/// <see cref="PresentationHistory.ChangeSets"/>, oldest first. <see cref="PresentationHistory.Undo"/> takes the changes of the newest set back
/// and moves it to <see cref="PresentationHistory.UndoneChangeSets"/>; <see cref="PresentationHistory.Redo"/> makes them again and moves it
/// back. The properties of a set, its versions included, stay those it was recorded with.
/// </para>
/// </remarks>
public sealed class ChangeSet
{
    // The size counted for the change set object and the array of its records: 96 bytes. Each record adds a reference to that array.
    internal const long OverheadBytes = 96;

    internal ChangeSet(
        Presentation presentation,
        ChangeSetSource source,
        string? label,
        long versionBefore,
        long versionAfter,
        ChangeRecord[] records,
        bool isReversible)
    {
        Presentation = presentation;
        Source = source;
        Label = label;
        VersionBefore = versionBefore;
        VersionAfter = versionAfter;
        Records = records;
        IsReversible = isReversible;

        long bytes = OverheadBytes + (label is null ? 0 : 22 + (2L * label.Length));
        int changes = 0;
        foreach (ChangeRecord record in records)
        {
            bytes += ChangeRecord.ReferenceBytes + record.EstimatedBytes;
            if (record.Kind != ChangeRecordKind.Tracking)
            {
                changes++;
            }
        }

        SizeBytes = bytes;
        ChangeCount = changes;
    }

    /// <summary>
    /// Gets the number of the change set in the history that recorded it: 1 for the first, then 2, 3 and so on, never reused, also after the
    /// oldest sets were discarded. It is 0 until the history has recorded the set.
    /// </summary>
    public long Id { get; internal set; }

    /// <summary>Gets where the change set came from.</summary>
    public ChangeSetSource Source { get; }

    /// <summary>Gets the label that the <see cref="ChangeSetScope"/> was begun with, or <see langword="null"/> when it has none or the set is not from a scope.</summary>
    public string? Label { get; }

    /// <summary>Gets the presentation version before the first change of the set.</summary>
    public long VersionBefore { get; }

    /// <summary>Gets the presentation version after the last change of the set.</summary>
    public long VersionAfter { get; }

    /// <summary>
    /// Gets the number of changes the set holds: property values, nodes inserted, removed, moved or replaced, preserved payloads and the like.
    /// It is at least 1; a set without a change is never recorded.
    /// </summary>
    public int ChangeCount { get; }

    /// <summary>
    /// Gets the memory that holding the set takes, in bytes, as estimated for the history budget: 96 bytes for the set, 8 bytes and the size of the
    /// record for each change, and the size of the label. A record counts what it copies to undo its change (an old string, the items of a list
    /// that changed) and 256 bytes for each detached node it keeps alive; the descendants of such a node and blobs are not counted. The value is
    /// the same on every run.
    /// </summary>
    public long SizeBytes { get; }

    /// <summary>Gets a value indicating whether every change of the set can be undone; a change that did not describe itself to the journal cannot.</summary>
    public bool IsReversible { get; }

    /// <summary>Gets the presentation the changes were made to.</summary>
    internal Presentation Presentation { get; }

    /// <summary>
    /// Gets the changes in the order they happened. Undo replaces them with the records of the undo, which redo reverts in turn, and redo
    /// replaces those with the records of the redo (<see cref="PresentationHistory.Undo"/>).
    /// </summary>
    internal IReadOnlyList<ChangeRecord> Records { get; set; }
}
