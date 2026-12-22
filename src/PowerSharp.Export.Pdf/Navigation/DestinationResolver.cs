// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Tags;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>Where the slides are in the file (spec 27 FR-PDF-232, FR-PDF-253), and the actions of the slide show (FR-PDF-233).</summary>
internal sealed class DestinationResolver
{
    private readonly Dictionary<int, int> _pages = [];

    /// <summary>Initializes the map of the exported slides to the pages that show them.</summary>
    /// <param name="slides">The zero-based indices of the exported slides, in the order of the file.</param>
    /// <param name="slidesPerPage">1 for slide and notes pages, the slots of a handout page otherwise.</param>
    public DestinationResolver(IReadOnlyList<int> slides, int slidesPerPage)
    {
        for (int i = 0; i < slides.Count; i++)
        {
            // A slide that a selection names twice keeps its first page.
            _pages.TryAdd(slides[i], i / slidesPerPage);
        }
    }

    /// <summary>Gets the page that shows a slide.</summary>
    /// <param name="slide">The zero-based index of the slide.</param>
    /// <param name="page">The zero-based index of the page.</param>
    /// <returns><see langword="false"/> when the slide is not exported.</returns>
    public bool TryGetPage(int slide, out int page)
    {
        return _pages.TryGetValue(slide, out page);
    }

    /// <summary>Gets the name of the PDF named action of a slide-show action, or <see langword="null"/> for the end of the show.</summary>
    public static string? GetNamedAction(NamedAction action)
    {
        return action switch
        {
            NamedAction.NextPage => "NextPage",
            NamedAction.PreviousPage => "PrevPage",
            NamedAction.FirstPage => "FirstPage",
            NamedAction.LastPage => "LastPage",
            _ => null,
        };
    }

    /// <summary>Writes the explicit destination <c>[page /Fit]</c>.</summary>
    public static void WriteFit(PdfValueWriter values, int pageObject)
    {
        values.BeginArray();
        values.WriteReference(pageObject);
        values.WriteName("Fit"u8);
        values.EndArray();
    }
}
