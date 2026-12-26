// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Text;

/// <summary>A change that font resolution makes to what a presentation asks for, and where (FR-LYT-073).</summary>
/// <param name="Info">The requested typeface, the font that is used and why.</param>
/// <param name="Refs">The runs, and the paragraphs for their bullets, in the order met.</param>
public sealed record FontSubstitutionUse(FontSubstitutionInfo Info, IReadOnlyList<ElementRef> Refs);

/// <summary>The font services of a presentation that need the fonts themselves (chapter 12 section 3.5).</summary>
public static partial class PresentationFontExtensions
{
    extension(Presentation presentation)
    {
        /// <summary>Lists the fonts that are used in place of the requested ones, with fallback fonts and synthesized styles (FR-LYT-073, FR-LYT-397).</summary>
        /// <remarks>The text of shapes and table cells counts, and that of the layouts and masters that the slides show. The model does not change.</remarks>
        /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
        /// <param name="slides">The slides, or <see langword="null"/> for all.</param>
        /// <param name="cancellationToken">Cancels the analysis.</param>
        /// <returns>One entry for each change, in the order met; none when every font is there.</returns>
        /// <exception cref="ArgumentNullException">The presentation is <see langword="null"/>.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public IReadOnlyList<FontSubstitutionUse> GetSubstitutions(IFontProvider? fonts = null, IReadOnlyList<Slide>? slides = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(presentation);
            return SubstitutionReport.Create(DeckFontUse.Of(slides ?? presentation.Slides, SharedFonts.For(presentation, fonts), cancellationToken));
        }
    }
}

/// <summary>Collects the substitutions of text.</summary>
internal static class SubstitutionReport
{
    internal static IReadOnlyList<FontSubstitutionUse> Create(IEnumerable<DeckFontUse> uses)
    {
        var result = new List<FontSubstitutionUse>();
        var places = new Dictionary<FontSubstitutionInfo, RefList>();
        foreach (DeckFontUse use in uses)
        {
            foreach (FontSubstitutionInfo info in use.Use.GetSubstitutions())
            {
                if (!places.TryGetValue(info, out RefList? refs))
                {
                    refs = new RefList();
                    places.Add(info, refs);
                    result.Add(new FontSubstitutionUse(info, refs.Refs));
                }

                refs.Add(use.Ref);
            }
        }

        return result.AsReadOnly();
    }
}

/// <summary>Refs without duplicates in the order met.</summary>
internal sealed class RefList
{
    private readonly List<ElementRef> _refs = [];
    private readonly HashSet<ElementRef> _seen = [];

    /// <summary>Gets the refs; the list shows later additions.</summary>
    internal IReadOnlyList<ElementRef> Refs => field ??= _refs.AsReadOnly();

    internal void Add(ElementRef? reference)
    {
        if (reference is not null && _seen.Add(reference))
        {
            _refs.Add(reference);
        }
    }
}
