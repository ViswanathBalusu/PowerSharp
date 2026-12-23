// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Actions;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Media;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Review;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt;

/// <summary>A main master as the slides see it.</summary>
/// <param name="Master">The slide master.</param>
/// <param name="Styles">Its text styles.</param>
internal sealed record PptMaster(SlideMaster Master, MasterTextStyleSet Styles)
{
    /// <summary>Gets or sets the color scheme, or <see langword="null"/> when the master has none.</summary>
    internal PptColorScheme? Scheme { get; set; }

    /// <summary>Gets or sets the content of the atom with its transition, or <see langword="null"/> when the master has none.</summary>
    internal byte[]? TransitionAtom { get; set; }
}

/// <summary>What a <c>masterIdRef</c> names: a main master, or a title master with the layout it became.</summary>
/// <param name="Owner">The main master.</param>
/// <param name="TitleLayout">The layout of the title master, or <see langword="null"/>.</param>
/// <param name="Scheme">The color scheme that a slide following it has, or <see langword="null"/>.</param>
internal readonly record struct PptMasterTarget(PptMaster Owner, SlideLayout? TitleLayout, PptColorScheme? Scheme);

/// <summary>What the page readers of one load share.</summary>
internal sealed class PptLoadContext
{
    private readonly Dictionary<uint, PptMasterTarget> _masters = [];
    private readonly Dictionary<SlideMaster, MasterTextStyleSet> _styles = [];
    private readonly Dictionary<(uint MasterId, int Number), SlideLayout> _roundTripLayouts = [];
    private readonly HashSet<uint> _originalMasters = [];
    private readonly HashSet<SlideLayout> _namedLayouts = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the presentation that is built.</summary>
    internal required Presentation Presentation { get; init; }

    /// <summary>Gets the reporter of the load.</summary>
    internal required DiagnosticsReporter Reporter { get; init; }

    /// <summary>Gets the reader of the document container.</summary>
    internal required RecordReader DocumentReader { get; init; }

    /// <summary>Gets the document container.</summary>
    internal required RecordEntry DocumentRecord { get; init; }

    /// <summary>Gets the persist objects.</summary>
    internal required PersistObjectStore Store { get; init; }

    /// <summary>Gets the sounds of the file, for actions, transitions, animations and audio frames.</summary>
    internal required PptSounds Sounds { get; init; }

    /// <summary>Gets what reads the comments of the slides.</summary>
    internal required CommentMapper Comments { get; init; }

    /// <summary>Gets the reader of drawings.</summary>
    internal required DrawingReader Drawings { get; init; }

    /// <summary>Gets what made the media frames.</summary>
    internal required MediaFrameMapper Media { get; init; }

    /// <summary>Gets the context of the text mappers.</summary>
    internal required TextMappingContext Text { get; init; }

    /// <summary>Gets the class that fills text bodies.</summary>
    internal required TextBodyFiller Filler { get; init; }

    /// <summary>Gets the class that maps the actions of shapes and text.</summary>
    internal required InteractiveInfoMapper Actions { get; init; }

    /// <summary>Gets the text defaults of the document.</summary>
    internal required DocumentTextDefaults Defaults { get; init; }

    /// <summary>Gets the PP9 to PP11 properties of the outline texts.</summary>
    internal required IReadOnlyDictionary<(uint SlideId, int Index), TextExtensions> OutlineExtensions { get; init; }

    /// <summary>Gets the reader of what PowerPoint 2007 and later keep in the file, or <see langword="null"/> to ignore that.</summary>
    internal RoundTripPayloads? RoundTrip { get; init; }

    /// <summary>Gets the number of layouts that a master may have.</summary>
    internal long MaxLayoutsPerMaster { get; init; } = long.MaxValue;

    /// <summary>Gets which animation records count.</summary>
    internal LegacyAnimationMode LegacyAnimation { get; init; }

    /// <summary>Gets the limits of a timing.</summary>
    internal TimingLimits TimingLimits { get; init; } = new();

    /// <summary>Gets the layouts.</summary>
    internal required LayoutSynthesis Layouts { get; init; }

    /// <summary>Gets what shapes outside the content placeholders declare to follow the styles of the master.</summary>
    internal required FreeTextStyles FreeStyles { get; init; }

    /// <summary>Gets the masters for slides with their own colors.</summary>
    internal required DerivedMasterFactory DerivedMasters { get; init; }

    /// <summary>Gets the classifier of records.</summary>
    internal required RecordClassifier Classifier { get; init; }

    /// <summary>Gets the header and footer settings of the slides.</summary>
    internal required HeadersFooters SlideHeadersFooters { get; init; }

    /// <summary>Gets the header and footer settings of notes pages and handouts.</summary>
    internal required HeadersFooters NotesHeadersFooters { get; init; }

    /// <summary>Gets a value indicating whether title slides show no header and footer items.</summary>
    internal bool OmitOnTitleSlides { get; init; }

    /// <summary>Gets the local time that date fields show.</summary>
    internal DateTime Now { get; init; }

    /// <summary>Gets or sets the text style of notes, which the first main master that has one gives.</summary>
    internal MasterTextStyleSet? NotesStyles { get; set; }

    /// <summary>Gets the first main master, or <see langword="null"/> before one was added.</summary>
    internal PptMaster? FirstMaster { get; private set; }

    /// <summary>Adds what a master identifier names.</summary>
    /// <param name="masterId">The identifier; the first master with it counts.</param>
    /// <param name="target">The master.</param>
    internal void AddMaster(uint masterId, in PptMasterTarget target)
    {
        FirstMaster ??= target.Owner;
        _styles[target.Owner.Master] = target.Owner.Styles;
        _ = _masters.TryAdd(masterId, target);
    }

    /// <summary>Adds a layout that the file has with a number.</summary>
    /// <param name="masterId">The original number of the main master, or <see langword="null"/> when no slide can name the layout.</param>
    /// <param name="number">The number; the first layout with it counts.</param>
    /// <param name="layout">The layout.</param>
    internal void AddRoundTripLayout(uint? masterId, int number, SlideLayout layout)
    {
        if (masterId is { } original)
        {
            _ = _roundTripLayouts.TryAdd((original, number), layout);
        }

        _ = _namedLayouts.Add(layout);
    }

    /// <summary>Claims the original number of a main master.</summary>
    /// <param name="masterId">The number.</param>
    /// <returns><see langword="false"/> when an earlier master has it.</returns>
    internal bool TryAddOriginalMaster(uint masterId)
    {
        return _originalMasters.Add(masterId);
    }

    /// <summary>Finds a layout by its number.</summary>
    /// <param name="masterId">The original number of the main master.</param>
    /// <param name="number">The number.</param>
    /// <returns>The layout, or <see langword="null"/>.</returns>
    internal SlideLayout? FindRoundTripLayout(uint masterId, int number)
    {
        return _roundTripLayouts.GetValueOrDefault((masterId, number));
    }

    /// <summary>Tells whether the file has the layout itself, so that it is not one that stands for the geometry of slides.</summary>
    /// <param name="layout">The layout.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal bool IsRoundTripLayout(SlideLayout layout)
    {
        return _namedLayouts.Contains(layout);
    }

    /// <summary>Adds what the identifier of a layout names that the file has as a master.</summary>
    /// <param name="masterId">The identifier; the first master with it counts.</param>
    /// <param name="target">The master with the layout.</param>
    internal void AddLayoutTarget(uint masterId, in PptMasterTarget target)
    {
        _ = _masters.TryAdd(masterId, target);
    }

    /// <summary>Gives the text styles of a slide master.</summary>
    /// <param name="master">The master.</param>
    /// <returns>The styles, or <see langword="null"/> for one that the file does not have, which was derived from another.</returns>
    internal MasterTextStyleSet? StylesOf(SlideMaster master)
    {
        return _styles.GetValueOrDefault(master);
    }

    /// <summary>Finds a master.</summary>
    /// <param name="masterId">The identifier.</param>
    /// <param name="target">The master.</param>
    /// <returns>Whether there is one.</returns>
    internal bool TryGetMaster(uint masterId, out PptMasterTarget target)
    {
        return _masters.TryGetValue(masterId, out target);
    }

    /// <summary>Finds a master, or reports the broken reference (PS2208) and gives the first one.</summary>
    /// <param name="masterId">The identifier.</param>
    /// <param name="offset">The offset of the record that refers to it.</param>
    /// <returns>The master.</returns>
    internal PptMasterTarget ResolveMaster(uint masterId, long offset)
    {
        if (TryGetMaster(masterId, out PptMasterTarget target))
        {
            return target;
        }

        DocumentReports.Report(Reporter, DiagnosticDescriptors.BrokenSlideMasterOrNotesReference, offset, "masterIdRef");
        PptMaster first = FirstMaster!;
        return new PptMasterTarget(first, null, first.Scheme);
    }

    /// <summary>Reads an atom of a persist object.</summary>
    /// <param name="persistId">The persist identifier.</param>
    /// <param name="kind">The kinds that are expected.</param>
    /// <param name="persistObject">The object.</param>
    /// <returns>Whether it was found.</returns>
    internal bool TryGetObject(uint persistId, PersistObjectRecordKind kind, [NotNullWhen(true)] out PersistObject persistObject)
    {
        return Store.TryGet(persistId, kind, out persistObject) == PersistLookupStatus.Found;
    }
}
