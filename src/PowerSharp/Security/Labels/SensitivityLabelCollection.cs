// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Security;

/// <summary>
/// The sensitivity labels of a presentation, in file order (<see cref="SecuritySettings.SensitivityLabels"/>; spec 32 section 3.3,
/// FR-SEC-184, FR-SEC-185, FR-SEC-189).
/// </summary>
/// <remarks>
/// <para>
/// A label is identified by its label ID together with its tenant (site) ID; <see cref="Set"/> adds the label or updates the one that
/// has the pair, <see cref="Remove"/> marks it removed (the default, which keeps the audit trail Office expects) or deletes it, and
/// <see cref="Clear"/> deletes all. Identifiers are validated as GUIDs: the empty GUID is refused (FR-SEC-189).
/// </para>
/// <para>
/// Labels are metadata only (spec 32 section 3.2, FR-SEC-185). No member of this collection reads or changes a slide, a shape or any
/// other content of the presentation, and no content marking encrypts or draws anything. Each call that changes the collection or a label
/// records one mutation; a call that leaves everything as it was records none.
/// </para>
/// <para>
/// A document holds at most 256 labels (FR-SEC-230); adding a label beyond that throws
/// <see cref="ResourceLimitExceededException"/>.
/// </para>
/// </remarks>
public sealed class SensitivityLabelCollection : ModelCollection<SensitivityLabel>
{
    /// <summary>The identifier of the label limit in a <see cref="ResourceLimitExceededException"/>; <c>SecurityLimits</c> takes it over when it exists.</summary>
    internal const string MaxLabelsName = "MaxLabelsPerDocument";

    /// <summary>The most labels that a document holds (FR-SEC-230).</summary>
    internal const int MaxLabels = SecurityLimits.MaxLabelsPerDocument;

    private readonly SecuritySettings _settings;
    private readonly Dictionary<(Guid Id, Guid SiteId), SensitivityLabel> _byKey = [];

    /// <summary>Initializes the empty collection of <paramref name="settings"/>.</summary>
    /// <param name="settings">The security settings that own the labels.</param>
    internal SensitivityLabelCollection(SecuritySettings settings)
        : base(settings)
    {
        _settings = settings;
        MaxCount = MaxLabels;
    }

    /// <summary>Gets or sets the most labels the collection may hold; the readers set it from the limits of the load.</summary>
    internal long MaxCount { get; set; }

    /// <summary>
    /// Adds the label that has the pair of <paramref name="id"/> and <paramref name="siteId"/>, or updates the one the collection has
    /// (FR-SEC-184). The label that results is enabled and not removed, so setting a label that was marked removed puts it back in force.
    /// An existing label keeps its position, its legacy <see cref="SensitivityLabel.Name"/>, <see cref="SensitivityLabel.SetDate"/> and
    /// <see cref="SensitivityLabel.ActionId"/> and its preserved extensions. Slide content is not touched (FR-SEC-185).
    /// </summary>
    /// <param name="id">The label ID; not the empty GUID.</param>
    /// <param name="siteId">The tenant (site) ID; not the empty GUID.</param>
    /// <param name="method">How the label was assigned.</param>
    /// <param name="markings">The content markings the label asks for; they are metadata only.</param>
    /// <returns>The new or updated label.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> or <paramref name="siteId"/> is the empty GUID. Nothing changes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="method"/> is not a member of <see cref="LabelAssignmentMethod"/>, or <paramref name="markings"/> has an undefined bit. Nothing changes.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The pair is new and the collection already holds the most labels it may.</exception>
    public SensitivityLabel Set(Guid id, Guid siteId, LabelAssignmentMethod method, ContentMarkings markings = ContentMarkings.None)
    {
        SensitivityLabel.ThrowIfEmptyIdentifier(id, nameof(id));
        SensitivityLabel.ThrowIfEmptyIdentifier(siteId, nameof(siteId));
        ModelProperty.ThrowIfUndefined(method, nameof(method));
        SensitivityLabel.ThrowIfUnknownMarkings(markings, nameof(markings));

        if (_byKey.TryGetValue((id, siteId), out SensitivityLabel? existing))
        {
            using var batch = ChangeBatch.Begin(existing);
            existing.Method = method;
            existing.ContentMarkings = markings;
            existing.Enabled = true;
            existing.Removed = false;
            return existing;
        }

        EnsureRoom();
        var label = new SensitivityLabel(id, siteId, method, markings);
        AttachLast(label);
        return label;
    }

    /// <summary>Finds the label that has the pair of <paramref name="id"/> and <paramref name="siteId"/>, also when it is marked removed.</summary>
    /// <param name="id">The label ID.</param>
    /// <param name="siteId">The tenant (site) ID.</param>
    /// <param name="label">The label, or <see langword="null"/> when there is none.</param>
    /// <returns><see langword="true"/> when the collection has the label.</returns>
    public bool TryGet(Guid id, Guid siteId, [NotNullWhen(true)] out SensitivityLabel? label)
    {
        return _byKey.TryGetValue((id, siteId), out label);
    }

    /// <summary>Returns whether the collection has a label with <paramref name="id"/>, of any tenant and also when it is marked removed.</summary>
    /// <param name="id">The label ID.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public bool Contains(Guid id)
    {
        foreach (SensitivityLabel label in this)
        {
            if (label.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Takes away the label or labels that have <paramref name="id"/> (FR-SEC-184). A label ID belongs to one tenant in practice; if the
    /// collection holds the ID for several tenants, all of them are taken away.
    /// </summary>
    /// <param name="id">The label ID.</param>
    /// <param name="mode">
    /// <see cref="LabelRemoval.MarkRemoved"/> (the default) keeps the label with <see cref="SensitivityLabel.Removed"/> set;
    /// <see cref="LabelRemoval.Delete"/> deletes it.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the collection has a label with the ID, also when it was marked removed before (marking it again changes
    /// nothing); <see langword="false"/> when it has none, in which case nothing changes.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a member of <see cref="LabelRemoval"/>. Nothing changes.</exception>
    public bool Remove(Guid id, LabelRemoval mode = LabelRemoval.MarkRemoved)
    {
        ModelProperty.ThrowIfUndefined(mode, nameof(mode));
        SensitivityLabel[] matches = [.. this];
        using var batch = ChangeBatch.Begin(_settings);
        bool found = false;
        foreach (SensitivityLabel label in matches)
        {
            if (label.Id != id)
            {
                continue;
            }

            found = true;
            if (mode == LabelRemoval.Delete)
            {
                _ = DetachItem(label);
            }
            else
            {
                label.Removed = true;
            }
        }

        return found;
    }

    /// <summary>Deletes every label (FR-SEC-184). Clearing an empty collection changes nothing.</summary>
    public void Clear()
    {
        DetachAll();
    }

    /// <summary>
    /// Appends a label read from a file with the flags it carries, as a reader does while it builds the model: the change is not recorded
    /// as a mutation. The format readers call it for labels whose identifiers are valid GUIDs; a malformed identifier is not a label
    /// (FR-SEC-189).
    /// </summary>
    /// <param name="id">The label ID.</param>
    /// <param name="siteId">The tenant (site) ID.</param>
    /// <param name="enabled">The <c>enabled</c> flag.</param>
    /// <param name="removed">The <c>removed</c> flag.</param>
    /// <param name="method">The assignment method.</param>
    /// <param name="markings">The content markings.</param>
    /// <returns>The new label, or <see langword="null"/> when the collection has a label with the pair already, in which case nothing changes.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> or <paramref name="siteId"/> is the empty GUID.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enumeration value is undefined.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection already holds the most labels it may.</exception>
    internal SensitivityLabel? AddLoaded(Guid id, Guid siteId, bool enabled, bool removed, LabelAssignmentMethod method, ContentMarkings markings)
    {
        SensitivityLabel.ThrowIfEmptyIdentifier(id, nameof(id));
        SensitivityLabel.ThrowIfEmptyIdentifier(siteId, nameof(siteId));
        ModelProperty.ThrowIfUndefined(method, nameof(method));
        SensitivityLabel.ThrowIfUnknownMarkings(markings, nameof(markings));
        if (_byKey.ContainsKey((id, siteId)))
        {
            return null;
        }

        EnsureRoom();
        var label = new SensitivityLabel(id, siteId, method, markings, enabled, removed);
        AttachLastForRead(label);
        return label;
    }

    /// <inheritdoc/>
    private protected override void OnAttaching(SensitivityLabel item)
    {
        if (_byKey.ContainsKey((item.Id, item.SiteId)))
        {
            throw new ArgumentException(
                "The collection has the label " + item.Id.ToString("D", System.Globalization.CultureInfo.InvariantCulture)
                + " for this site already (FR-SEC-184).",
                nameof(item));
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttached(SensitivityLabel item)
    {
        _byKey.Add((item.Id, item.SiteId), item);
    }

    /// <inheritdoc/>
    private protected override void OnDetached(SensitivityLabel item)
    {
        _ = _byKey.Remove((item.Id, item.SiteId));
    }

    // The limit is checked before the label exists, so a refused call changes nothing. A model that was never given a reporter reports to
    // nobody; the exception is what the caller gets either way.
    private void EnsureRoom()
    {
        if (Count < MaxCount)
        {
            return;
        }

        DiagnosticsReporter reporter = _settings.Presentation?.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
        reporter.ThrowLimitExceeded(new LimitId(MaxLabelsName), MaxCount, (long)Count + 1);
    }
}
