// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>The way in which a slide of another presentation gets its layout and theme (spec 07 section 6.7 step 2, FR-DOM-281).</summary>
[ModelHierarchy]
public abstract record ImportLayoutPolicy
{
    private protected ImportLayoutPolicy()
    {
    }

    /// <summary>
    /// Gets the policy that gives the slide the look of the target: it takes the layout with the same type and name, else the same type, else the same name, of
    /// <see cref="CloneOptions.TargetMaster"/>.
    /// </summary>
    public static ImportLayoutPolicy MatchDestination { get; } = new MatchDestinationPolicy();

    /// <summary>Gets the policy that keeps the look of the source: its master, theme and layout come along unless the target has equal ones.</summary>
    public static ImportLayoutPolicy KeepSourceFormatting { get; } = new KeepSourceFormattingPolicy();

    /// <summary>Creates the policy that bases every slide on one layout of the target.</summary>
    /// <param name="layout">The layout.</param>
    /// <returns>The policy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    public static ImportLayoutPolicy UseLayout(SlideLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return new UseLayoutPolicy(layout);
    }

    internal sealed record MatchDestinationPolicy : ImportLayoutPolicy;

    internal sealed record KeepSourceFormattingPolicy : ImportLayoutPolicy;

    internal sealed record UseLayoutPolicy(SlideLayout Layout) : ImportLayoutPolicy;
}

/// <summary>
/// How slides are copied (spec 07 section 3.4, IR-DOM-003): by <see cref="SlideCollection.AddClone"/>, <see cref="SlideCollection.InsertClone"/> and <see cref="Importer.ImportSlides"/>.
/// </summary>
public sealed record CloneOptions
{
    /// <summary>Gets the options with every member at its default.</summary>
    internal static CloneOptions Default { get; } = new();

    /// <summary>
    /// Gets how a slide of another presentation gets its layout; the default is <see cref="ImportLayoutPolicy.MatchDestination"/>. A slide of the same presentation keeps its layout
    /// (FR-DOM-280).
    /// </summary>
    public ImportLayoutPolicy Layout { get; init; } = ImportLayoutPolicy.MatchDestination;

    /// <summary>Gets a value indicating whether the comments are copied; the default is <see langword="true"/>.</summary>
    public bool IncludeComments { get; init; } = true;

    /// <summary>Gets a value indicating whether the notes slides are copied; the default is <see langword="true"/>.</summary>
    public bool IncludeNotes { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the notes master of the source, with its theme, takes the place of the one of the target; the default is <see langword="false"/>. When the source has
    /// none, the target loses its own unless a slide has notes, which need one (INV-DOM-4). Copies within one presentation ignore it.
    /// </summary>
    public bool ReplaceNotesMaster { get; init; }

    /// <summary>
    /// Gets the section that the copies join (FR-DOM-288), or <see langword="null"/> for the section of the slide before them. When the position is outside the section, the copies go to its
    /// nearer end.
    /// </summary>
    public Section? TargetSection { get; init; }

    /// <summary>Gets the master whose layouts <see cref="ImportLayoutPolicy.MatchDestination"/> searches, or <see langword="null"/> for the first one.</summary>
    public SlideMaster? TargetMaster { get; init; }

    /// <summary>
    /// Gets a value indicating whether <see cref="ImportLayoutPolicy.MatchDestination"/> copies the layout of the source into the target master when it finds no match; the default is
    /// <see langword="true"/>. Otherwise the slide takes the first layout of the master.
    /// </summary>
    public bool AllowCopyMissingLayout { get; init; } = true;
}
