// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PowerSharp;

/// <summary>
/// What saving does to the document properties (spec 07 FR-DOM-182, FR-DOM-188, FR-DOM-189, IR-ARC-009): it puts the modified
/// time, the revision, the removal of personal information and the statistics into a copy of the properties, which the writer
/// serializes. The properties of the presentation are never changed by a save, so saving an unchanged presentation twice writes
/// the same properties and the same bytes.
/// </summary>
/// <remarks>
/// <para>
/// The clock is <see cref="SaveOptions.TimeProvider"/>; nothing here reads another one. Without
/// <see cref="SaveOptions.UpdateModifiedTime"/> the timestamps and the last-modified-by of the properties stay as they are, and
/// without <see cref="SaveOptions.IncrementRevision"/> so does the revision.
/// </para>
/// <para>
/// Removing personal information (<see cref="PresentationSettings.RemovePersonalInfoOnSave"/>) clears the creator and the
/// last-modified-by, after the modified time was applied so that the removal wins. The comment authors of the presentation are
/// personal data of the same kind (FR-DOM-189); the writers of the comments clear their user and provider IDs when
/// <see cref="RemovesPersonalInfo"/> is true.
/// </para>
/// </remarks>
internal static class PropertyUpdatePolicy
{
    /// <summary>
    /// Creates the properties a save writes: a copy of the properties of <paramref name="presentation"/> with the options of the
    /// save applied. A presentation that has no properties yet gets a detached empty set, without creating them in the model.
    /// </summary>
    /// <param name="presentation">The presentation being saved. It is not changed.</param>
    /// <param name="options">The validated options of the save.</param>
    /// <returns>The copy, which belongs to no presentation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    internal static DocumentProperties Prepare(Presentation presentation, SaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        DocumentProperties copy = presentation.ExistingProperties?.Clone() ?? new DocumentProperties();
        Apply(copy, options, RemovesPersonalInfo(presentation));
        if (options.Slides is { } selected && selected.Count != presentation.Slides.Count)
        {
            // The titles of the omitted slides must not stay in the file (FR-PPTX-009), whatever the policy says.
            var kept = new HashSet<Slide>(selected, ReferenceEqualityComparer.Instance);
            DocumentStatistics.Compute(presentation, [.. presentation.Slides.Where(kept.Contains)]).ApplyTo(copy.Extended);
        }
        else
        {
            _ = DocumentStatistics.ApplyIfDue(presentation, options.Statistics, copy.Extended);
        }

        return copy;
    }

    /// <summary>
    /// Applies the modified time, the revision and the removal of personal information to <paramref name="properties"/>, in that
    /// order. Only <see cref="Prepare"/> and tests call it, and only with a copy.
    /// </summary>
    /// <param name="properties">The properties to change.</param>
    /// <param name="options">The options of the save.</param>
    /// <param name="removePersonalInfo">Whether the presentation asks to remove personal information on save.</param>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    internal static void Apply(DocumentProperties properties, SaveOptions options, bool removePersonalInfo)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(options);
        CoreProperties core = properties.Core;
        if (options.UpdateModifiedTime)
        {
            core.Modified = options.TimeProvider.GetUtcNow();
            if (options.LastModifiedBy is { } name)
            {
                core.LastModifiedBy = name;
            }
        }

        if (options.IncrementRevision)
        {
            core.Revision = NextRevision(core.Revision);
        }

        if (removePersonalInfo)
        {
            // An empty value holds nothing personal. It stays, so that the part of an unedited presentation is saved as it is (FR-PKG-205).
            core.Creator = string.IsNullOrEmpty(core.Creator) ? core.Creator : null;
            core.LastModifiedBy = string.IsNullOrEmpty(core.LastModifiedBy) ? core.LastModifiedBy : null;
        }
    }

    /// <summary>Returns whether saving <paramref name="presentation"/> removes personal information (FR-DOM-189).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns><see langword="true"/> when <c>removePersonalInfoOnSave</c> is true.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal static bool RemovesPersonalInfo(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return presentation.Settings.EffectiveRemovePersonalInfoOnSave;
    }

    // One more than the revision when it is a number; the schema types it as a string, so a missing or non-numeric one counts as 0.
    // The largest number stays where it is.
    private static string NextRevision(string? revision)
    {
        long current = 0;
        if (revision is not null && !long.TryParse(revision, NumberStyles.None, CultureInfo.InvariantCulture, out current))
        {
            current = 0;
        }

        long next = current < long.MaxValue ? current + 1 : current;
        return next.ToString(CultureInfo.InvariantCulture);
    }
}
