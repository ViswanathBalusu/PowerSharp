// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Threading;
using PowerSharp.Formats.Pptx.Animation;

namespace PowerSharp.Animation;

// The build list, and what a timing keeps of the file that it was read from (FR-ANI-120, FR-ANI-800).
public sealed partial class SlideTiming
{
    // Allocated on first use: a timing without text, chart or diagram builds has none.
    private BuildList? _builds;

    /// <summary>Gets the build list (<c>p:bldLst</c>): how the text, the charts and the diagrams that the effects animate are built.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public BuildList Builds
    {
        get
        {
            BuildList? existing = Volatile.Read(ref _builds);
            if (existing is not null)
            {
                return existing;
            }

            var created = new BuildList(this);
            return Interlocked.CompareExchange(ref _builds, created, null) ?? created;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the timing is beyond a limit (FR-ANI-800, PS2008). Such a timing is kept as the file has it: it has no nodes here, <see cref="Root"/> throws, and saving writes it
    /// unchanged. Load the file with higher limits to read it.
    /// </summary>
    public bool IsReadOnly { get; internal init; }

    /// <summary>Gets the build list, or <see langword="null"/> when nothing asked for it yet.</summary>
    internal BuildList? BuildsOrNull => Volatile.Read(ref _builds);

    /// <summary>Gets or sets what the timing was read from, or <see langword="null"/> for a new one.</summary>
    internal LoadedTiming? Loaded { get; set; }

    /// <summary>Throws when the timing is read-only.</summary>
    /// <exception cref="InvalidOperationException">The timing is read-only.</exception>
    // The timing that a page has.
    internal static SlideTiming? Of(SlideBase page)
    {
        return page switch
        {
            Slide slide => slide.Timing,
            SlideLayout layout => layout.Timing,
            SlideMaster master => master.Timing,
            _ => null,
        };
    }

    internal void ThrowIfReadOnly()
    {
        if (IsReadOnly)
        {
            throw new InvalidOperationException("Cannot read or change the nodes of " + DiagnosticName + ": it is beyond a limit and kept as the file has it (PS2008). Load the presentation with higher limits.");
        }
    }
}
