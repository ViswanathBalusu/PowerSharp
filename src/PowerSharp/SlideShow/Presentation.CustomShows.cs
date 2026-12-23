// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

// The custom shows of the presentation (spec 07 section 3.4, T07.08.04). A separate file keeps this block apart from the page
// and settings members of Presentation.cs.
public sealed partial class Presentation
{
    // Created on first use so that a presentation that never reads its custom shows pays nothing. Published with a
    // compare-and-swap so that concurrent readers of an unmodified presentation (FR-ARC-070) see one collection.
    private CustomShowCollection? _customShows;

    // For readers: a deck that never made the collection has no custom shows.
    internal CustomShowCollection? CustomShowsOrNull => Volatile.Read(ref _customShows);

    /// <summary>
    /// Gets the custom shows of the presentation (FR-DOM-262). Never <see langword="null"/>; the presentation owns the
    /// collection for its whole life.
    /// </summary>
    public CustomShowCollection CustomShows
    {
        get
        {
            CustomShowCollection? existing = Volatile.Read(ref _customShows);
            if (existing is not null)
            {
                return existing;
            }

            var created = new CustomShowCollection(this);
            return Interlocked.CompareExchange(ref _customShows, created, null) ?? created;
        }
    }

    /// <summary>
    /// Gets or sets the reporter that edits of the model use for the diagnostics of their repairs and cascades, such as
    /// <c>PS0706</c> when removing a custom show resets what refers to it (spec 07 section 8.1). <see langword="null"/>, the
    /// default, discards them. The entry points set it from the diagnostics options of the operation that created the
    /// presentation.
    /// </summary>
    internal DiagnosticsReporter? EditDiagnostics { get; set; }

    /// <summary>Gets or sets how the workbooks of charts are read and calculated.</summary>
    internal Spreadsheet.ChartWorkbookOptions ChartOptions { get; set; } = Spreadsheet.ChartWorkbookOptions.Default;

    /// <summary>Gets the slide show settings if they were created, without creating them.</summary>
    internal SlideShowSettings? ExistingSlideShow => Volatile.Read(ref _slideShow);
}
