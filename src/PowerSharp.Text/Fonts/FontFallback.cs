// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Diagnostics;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Fonts;

/// <summary>Where the face of a <see cref="FallbackSegment"/> came from.</summary>
internal enum FallbackOrigin
{
    /// <summary>The face of the run renders every cluster of the segment.</summary>
    Primary = 0,

    /// <summary>A family of a caller rule (<see cref="FontFallbackRule"/>).</summary>
    CallerRule = 1,

    /// <summary>A family of a built-in chain (<see cref="BuiltInFallbacks"/>).</summary>
    BuiltIn = 2,

    /// <summary>The first face of the provider that covers the cluster (<see cref="IFontProvider.FindFallback"/>).</summary>
    AnyFace = 3,

    /// <summary>No face renders the cluster: the face of the run draws its <c>.notdef</c> glyph.</summary>
    NotDef = 4,
}

/// <summary>A stretch of text that one face renders: consecutive grapheme clusters that got the same face.</summary>
/// <param name="Start">The index of the first UTF-16 code unit of the segment in the text that was given.</param>
/// <param name="Length">The number of UTF-16 code units of the segment in that text.</param>
/// <param name="Text">
/// The text to shape with <paramref name="Face"/>: the segment of the text itself, or, where a symbol font was remapped
/// (<see cref="SymbolFontRemapping"/>), the characters that replace it (the length can differ from <paramref name="Length"/>).
/// </param>
/// <param name="Face">The face; for <see cref="FallbackOrigin.NotDef"/> the face of the run (its <c>.notdef</c> is drawn), <see langword="null"/> when there is none.</param>
/// <param name="SyntheticBold">Whether the caller has to embolden the face.</param>
/// <param name="SyntheticItalic">Whether the caller has to slant the face.</param>
/// <param name="Origin">Where the face came from.</param>
internal sealed record FallbackSegment(int Start, int Length, string Text, FontFace? Face, bool SyntheticBold, bool SyntheticItalic, FallbackOrigin Origin);

/// <summary>The answer of <see cref="FontFallback"/>.</summary>
/// <param name="Segments">The segments, which partition the text in order; none for empty text.</param>
/// <param name="Substitutions">One <see cref="SubstitutionReason.Fallback"/> entry for each fallback face that was used (and a <see cref="SubstitutionReason.SyntheticStyle"/> entry when it needs a synthesized style), in order of first use.</param>
internal sealed record FallbackResult(IReadOnlyList<FallbackSegment> Segments, IReadOnlyList<FontSubstitutionInfo> Substitutions);

/// <summary>
/// Per-cluster font fallback (chapter 12 section 6.4.1 step 8, section 6.7, FR-LYT-067 to FR-LYT-072): after a typeface has been
/// resolved to a face, every grapheme cluster that the face cannot render is sent to another face.
/// </summary>
/// <remarks>
/// <para>
/// <b>When a cluster needs fallback.</b> A cluster is rendered by the face when the face maps every code point of it except those that
/// need no glyph of their own: default-ignorable code points (joiners, variation selectors, tag characters and the like) and control
/// and line-separator characters. A variation selector whose base is covered therefore does not count. A cluster that consists of such
/// characters only is rendered by the face of the run.
/// </para>
/// <para>
/// <b>Order.</b> For a cluster that the face cannot render: the caller rules whose code-point range holds the first character of the
/// cluster that needs a glyph, in the order of <see cref="FontOptions.FallbackRules"/> and, inside a rule, in the order of its families;
/// then the built-in chains of section 6.7 when <see cref="FontOptions.UseBuiltInFallbacks"/> is set (<see cref="BuiltInFallbacks"/>);
/// then the first face of the provider that covers the cluster (<see cref="IFontProvider.FindFallback"/>); then the <c>.notdef</c> glyph of
/// the face of the run (PS1204, once per code point and reporter). A family is used when the provider has it and the face covers the
/// whole cluster. The face of a family is chosen with the style of the run (section 6.5, FR-LYT-068), so a bold or italic run gets the
/// bold or italic face of the fallback family when it has one, and the style to synthesize otherwise.
/// </para>
/// <para>
/// <b>Emoji.</b> An emoji sequence (UTS #51: emoji, presentation sequences, keycaps, modifier, flag, tag and ZWJ sequences) with emoji
/// presentation prefers colour faces (a face with <c>COLR</c>, <c>SVG </c>, <c>sbix</c> or <c>CBDT</c>): when the face of the run is not
/// a colour face that covers it, the caller rules and the emoji chain are searched for a colour face first, also for a cluster that the
/// face of the run covers. Without a colour face the order above applies. An emoji with text presentation (it ends with U+FE0E, or it is
/// text by default and has no U+FE0F) takes no part in this: the face of the run renders it when it covers it, and otherwise the symbol
/// chain comes before the emoji chain, and a face that has the character in colors only comes last.
/// </para>
/// <para>
/// <b>Symbol fonts.</b> When the requested family is Symbol, Wingdings, Wingdings 2, Wingdings 3 or Webdings and the resolved face is not
/// that family (it is not installed), the characters U+0020 to U+00FF and U+F020 to U+F0FF are first replaced by the Unicode characters
/// of <see cref="SymbolFontRemapping"/>, and the result goes through the steps above. A symbol font that is installed renders its
/// characters through its own <c>cmap</c> (FR-LYT-011), so nothing is remapped. Bullets go through the same pipeline with the
/// resolved bullet typeface (FR-LYT-071): the caller resolves that typeface and passes the bullet character as the text.
/// </para>
/// <para>
/// <b>Cache.</b> The choice of a fallback face for a cluster is cached per (cluster, style, slot, script, language, provider version)
/// and bounded by <see cref="MaxCachedChoices"/>. The rules and defaults come from <see cref="FontProvider"/> itself when the provider is
/// one; the options given to the constructor serve every other provider. The class is thread-safe.
/// </para>
/// </remarks>
internal sealed class FontFallback
{
    /// <summary>The most cluster choices that the cache keeps before it is emptied.</summary>
    internal const int MaxCachedChoices = 4096;

    private const char VerticalPrefix = '@';

    private readonly FontOptions _options;
    private readonly DiagnosticsReporter? _reporter;
    private readonly ConcurrentDictionary<CacheKey, Choice> _cache = new();

    /// <summary>Initializes the fallback.</summary>
    /// <param name="options">The rules and defaults for providers that are not a <see cref="FontProvider"/>; <see langword="null"/> is <see cref="FontOptions.Default"/>.</param>
    /// <param name="reporter">The reporter that receives PS1219 and PS1204, or <see langword="null"/> for none.</param>
    internal FontFallback(FontOptions? options = null, DiagnosticsReporter? reporter = null)
    {
        _options = options ?? FontOptions.Default;
        _reporter = reporter;
    }

    /// <summary>Gets the number of cluster choices in the cache.</summary>
    internal int CachedCount => _cache.Count;

    /// <summary>Empties the cache.</summary>
    internal void ClearCache()
    {
        _cache.Clear();
    }

    /// <summary>Gives every grapheme cluster of a text the face that renders it.</summary>
    /// <param name="provider">The provider that has the fallback faces.</param>
    /// <param name="primary">The resolved typeface of the run (<see cref="FontResolver.Resolve"/>); its request gives the style, slot, script and language.</param>
    /// <param name="text">The text of the run, UTF-16; for a bullet the bullet character.</param>
    /// <returns>The segments and what was substituted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="provider"/> or <paramref name="primary"/> is <see langword="null"/>.</exception>
    internal FallbackResult Resolve(IFontProvider provider, ResolvedTypeface primary, ReadOnlySpan<char> text)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(primary);
        if (text.IsEmpty)
        {
            return new FallbackResult([], []);
        }

        FontOptions options = provider is FontProvider concrete ? concrete.Options : _options;
        FontRequest request = primary.Request;
        string requestedFamily = RequestedFamily(request.Family);
        bool remap = ShouldRemap(requestedFamily, primary.Face);

        if (!remap && primary.Face is { } whole && IsPlainAndCovered(whole, text))
        {
            return new FallbackResult([new FallbackSegment(0, text.Length, text.ToString(), whole, primary.SyntheticBold, primary.SyntheticItalic, FallbackOrigin.Primary)], []);
        }

        var segments = new List<FallbackSegment>();
        var substitutions = new List<FontSubstitutionInfo>();
        var usedFaces = new HashSet<FontFace>(ReferenceEqualityComparer.Instance);
        var shaped = new StringBuilder();
        int segmentStart = 0;
        int segmentEnd = 0;
        Decision current = default;
        bool open = false;

        int position = 0;
        while (position < text.Length)
        {
            int end = position + GraphemeLength(text[position..]);
            ReadOnlySpan<char> source = text[position..end];
            string? mapped = remap ? SymbolFontRemapping.Map(requestedFamily, source) : null;
            Decision decision = Decide(provider, options, primary, mapped is null ? source.ToString() : mapped, mapped is null ? source : mapped, out ClusterFacts facts);

            if (open && !decision.SameAs(current))
            {
                segments.Add(Close(segmentStart, segmentEnd, shaped, current));
                open = false;
            }

            if (!open)
            {
                segmentStart = position;
                shaped.Clear();
                current = decision;
                open = true;
            }

            segmentEnd = end;
            _ = shaped.Append(mapped ?? source.ToString());

            if (decision.Origin is FallbackOrigin.CallerRule or FallbackOrigin.BuiltIn or FallbackOrigin.AnyFace)
            {
                NoteFallback(primary, decision, facts, usedFaces, substitutions);
            }
            else if (decision.Origin == FallbackOrigin.NotDef)
            {
                ReportNotDef(facts);
            }

            position = end;
        }

        if (open)
        {
            segments.Add(Close(segmentStart, segmentEnd, shaped, current));
        }

        return new FallbackResult(segments.AsReadOnly(), substitutions.AsReadOnly());
    }

    /// <summary>
    /// Tells whether the face of the run renders all of a text without a question to anyone: <see cref="Resolve"/> then gives one segment of
    /// <see cref="FallbackOrigin.Primary"/> with the text itself.
    /// </summary>
    internal static bool IsWhollyPrimary(ResolvedTypeface primary, ReadOnlySpan<char> text)
    {
        return !text.IsEmpty && primary.Face is { } face && !ShouldRemap(RequestedFamily(primary.Request.Family), face) && IsPlainAndCovered(face, text);
    }

    // Whether every character is a printable ASCII one, which is a grapheme of its own and no emoji, and the face has all of them: nearly every text, and one segment without asking further.
    private static bool IsPlainAndCovered(FontFace face, ReadOnlySpan<char> text)
    {
        if (text.ContainsAnyExceptInRange(' ', '~'))
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!face.TryGetGlyph(c, out _))
            {
                return false;
            }
        }

        return true;
    }

    private static FallbackSegment Close(int start, int end, StringBuilder shaped, Decision decision)
    {
        return new FallbackSegment(start, end - start, shaped.ToString(), decision.Face, decision.SyntheticBold, decision.SyntheticItalic, decision.Origin);
    }

    private static string RequestedFamily(string? family)
    {
        string name = (family ?? string.Empty).Trim();
        if (name.Length > 1 && name[0] == VerticalPrefix)
        {
            name = name[1..].Trim();
        }

        return name;
    }

    private static bool ShouldRemap(string requestedFamily, FontFace? face)
    {
        return requestedFamily.Length > 0
            && SymbolFontRemapping.IsRemapped(requestedFamily)
            && (face is null || !string.Equals(face.FamilyName.Trim(), requestedFamily, StringComparison.OrdinalIgnoreCase));
    }

    private static int GraphemeLength(ReadOnlySpan<char> text)
    {
        return GraphemeEnumerator.NextBoundary(text, 0);
    }

    /// <summary>Tells whether any code point of a cluster needs a glyph; false for a cluster of joiners, selectors, controls and the like.</summary>
    private static bool NeedsGlyph(ReadOnlySpan<char> cluster)
    {
        for (int i = 0; i < cluster.Length;)
        {
            _ = Rune.DecodeFromUtf16(cluster[i..], out Rune rune, out int length);
            if (!NeedsNoGlyph(rune.Value))
            {
                return true;
            }

            i += length;
        }

        return false;
    }

    private static bool NeedsNoGlyph(int codePoint)
    {
        if (CoreUnicode.IsDefaultIgnorableCodePoint(codePoint))
        {
            return true;
        }

        return CoreUnicode.GetGeneralCategory(codePoint) is UnicodeGeneralCategory.Control or UnicodeGeneralCategory.LineSeparator or UnicodeGeneralCategory.ParagraphSeparator;
    }

    /// <summary>Tells whether a character needs a glyph that a face does not have.</summary>
    internal static bool IsMissing(FontFace? face, Rune rune)
    {
        return !NeedsNoGlyph(rune.Value) && face?.TryGetGlyph(rune.Value, out _) != true;
    }

    /// <summary>Tells whether a face maps every code point of a cluster that needs a glyph.</summary>
    private static bool Covers(FontFace face, ReadOnlySpan<char> cluster)
    {
        for (int i = 0; i < cluster.Length;)
        {
            _ = Rune.DecodeFromUtf16(cluster[i..], out Rune rune, out int length);
            if (!NeedsNoGlyph(rune.Value) && !face.TryGetGlyph(rune.Value, out _))
            {
                return false;
            }

            i += length;
        }

        return true;
    }

    /// <summary>Gets the presentation of a cluster that is one emoji sequence, and <see langword="null"/> for other text.</summary>
    internal static EmojiPresentation? DetectEmoji(ReadOnlySpan<char> cluster)
    {
        // A single code unit below U+00A9 is no emoji (the keycap bases need their keycap, which makes the cluster longer).
        if (cluster.Length == 1 && cluster[0] < '©')
        {
            return null;
        }

        var segments = new EmojiSequenceEnumerator(cluster);
        if (segments.MoveNext() && segments.Kind != EmojiSequenceKind.None && segments.End == cluster.Length)
        {
            return segments.Presentation;
        }

        return null;
    }

    private Decision Decide(IFontProvider provider, FontOptions options, ResolvedTypeface primary, string clusterText, ReadOnlySpan<char> cluster, out ClusterFacts facts)
    {
        FontFace? face = primary.Face;
        bool needsGlyph = NeedsGlyph(cluster);
        EmojiPresentation? emoji = needsGlyph ? DetectEmoji(cluster) : null;
        facts = new ClusterFacts(clusterText, emoji);
        if (!needsGlyph)
        {
            return new Decision(face, primary.SyntheticBold, primary.SyntheticItalic, FallbackOrigin.Primary);
        }

        if (emoji == EmojiPresentation.Emoji)
        {
            bool colourPrimary = face is { ColorFormats: not ColorGlyphFormats.None } && Covers(face, cluster);
            if (!colourPrimary && Find(provider, options, primary.Request, clusterText, emoji, colourOnly: true) is { Face: { } colour } colourChoice)
            {
                return new Decision(colour, colourChoice.SyntheticBold, colourChoice.SyntheticItalic, colourChoice.Origin);
            }
        }

        if (face is not null && Covers(face, cluster))
        {
            return new Decision(face, primary.SyntheticBold, primary.SyntheticItalic, FallbackOrigin.Primary);
        }

        Choice choice = Find(provider, options, primary.Request, clusterText, emoji, colourOnly: false);
        return choice.Face is { } found
            ? new Decision(found, choice.SyntheticBold, choice.SyntheticItalic, choice.Origin)
            : new Decision(face, primary.SyntheticBold, primary.SyntheticItalic, FallbackOrigin.NotDef);
    }

    private Choice Find(IFontProvider provider, FontOptions options, in FontRequest request, string cluster, EmojiPresentation? emoji, bool colourOnly)
    {
        var key = new CacheKey(provider.Version, cluster, request.Bold, request.Italic, request.Slot, request.Script, request.Language, colourOnly);
        if (_cache.TryGetValue(key, out Choice? cached))
        {
            return cached;
        }

        Choice choice = Search(provider, options, request, cluster, emoji, colourOnly);
        if (_cache.Count >= MaxCachedChoices)
        {
            _cache.Clear();
        }

        _ = _cache.TryAdd(key, choice);
        return choice;
    }

    private static Choice Search(IFontProvider provider, FontOptions options, in FontRequest request, string cluster, EmojiPresentation? emoji, bool colourOnly)
    {
        int[] codePoints = DecodeCodePoints(cluster);
        int basePoint = codePoints.Length > 0 ? codePoints[0] : 0;
        foreach (int codePoint in codePoints)
        {
            if (!NeedsNoGlyph(codePoint))
            {
                basePoint = codePoint;
                break;
            }
        }

        foreach (FontFallbackRule rule in options.FallbackRules)
        {
            if (basePoint < rule.FirstCodePoint || basePoint > rule.LastCodePoint)
            {
                continue;
            }

            foreach (string family in rule.Families)
            {
                if (TryFamily(provider, family, request, cluster, colourOnly, FallbackOrigin.CallerRule) is { } served)
                {
                    return served;
                }
            }
        }

        Choice? colored = null;
        if (options.UseBuiltInFallbacks)
        {
            IReadOnlyList<string> chain = BuiltInFallbacks.GetChain(codePoints, request.Slot, request.Script, request.Language, options.DefaultHanScript, emoji);
            foreach (string family in chain)
            {
                if (TryFamily(provider, family, request, cluster, colourOnly, FallbackOrigin.BuiltIn) is { } served)
                {
                    if (emoji != EmojiPresentation.Text || HasOutlines(served.Face!, codePoints))
                    {
                        return served;
                    }

                    // A symbol such as a bullet has the color of the text, which a face with colors only cannot show.
                    colored ??= served;
                }
            }
        }

        if (!colourOnly && provider.FindFallback(new FallbackRequest(cluster, request.Bold, request.Italic, request.Language)) is { } any
            && (colored is null || HasOutlines(any, codePoints)))
        {
            return new Choice(any, request.Bold && !any.IsBold, request.Italic && !any.IsItalic, FallbackOrigin.AnyFace);
        }

        return colored ?? Choice.None;
    }

    /// <summary>Tells whether a face can show the characters in the color of the text, which a face that has them in colors only cannot.</summary>
    internal static bool HasOutlines(FontFace face, int[] codePoints)
    {
        if (face.ColorFormats == ColorGlyphFormats.None)
        {
            return true;
        }

        foreach (int codePoint in codePoints)
        {
            if (!NeedsNoGlyph(codePoint) && face.TryGetGlyph(codePoint, out ushort glyph) && face.GetOutline(glyph).IsEmpty)
            {
                return false;
            }
        }

        return true;
    }

    private static Choice? TryFamily(IFontProvider provider, string family, in FontRequest request, string cluster, bool colourOnly, FallbackOrigin origin)
    {
        FontResolution resolution = provider.Resolve(new FontRequest(family, request.Bold, request.Italic, request.Slot, request.Script, request.Language));
        if (resolution.Face is { } face && Covers(face, cluster) && (!colourOnly || face.ColorFormats != ColorGlyphFormats.None))
        {
            return new Choice(face, resolution.SyntheticBold, resolution.SyntheticItalic, origin);
        }

        return null;
    }

    private static int[] DecodeCodePoints(string cluster)
    {
        var codePoints = new List<int>(cluster.Length);
        foreach (Rune rune in cluster.EnumerateRunes())
        {
            codePoints.Add(rune.Value);
        }

        return [.. codePoints];
    }

    private void NoteFallback(ResolvedTypeface primary, Decision decision, ClusterFacts facts, HashSet<FontFace> usedFaces, List<FontSubstitutionInfo> substitutions)
    {
        FontFace face = decision.Face!;
        string requested = RequestedFamily(primary.Request.Family);
        if (usedFaces.Add(face))
        {
            substitutions.Add(new FontSubstitutionInfo(requested, primary.Request.Slot, face.FamilyName, face.Id, SubstitutionReason.Fallback));
            if (decision.SyntheticBold || decision.SyntheticItalic)
            {
                substitutions.Add(new FontSubstitutionInfo(requested, primary.Request.Slot, face.FamilyName, face.Id, SubstitutionReason.SyntheticStyle));
            }
        }

        DiagnosticsReporter? reporter = _reporter;
        if (reporter is null || !reporter.IsEnabled(DiagnosticDescriptors.FallbackFaceUsedForCluster))
        {
            return;
        }

        string script = ScriptOf(facts.Cluster);
        string family = MessageText.Sanitize(face.FamilyName);
        reporter.Report(
            DiagnosticDescriptors.FallbackFaceUsedForCluster,
            arguments:
            [
                new("face", family),
                new("script", script),
                new("origin", decision.Origin.ToString()),
            ],
            deduplicationKey: string.Concat("Font.Fallback@", family, "@", script));
    }

    private void ReportNotDef(ClusterFacts facts)
    {
        DiagnosticsReporter? reporter = _reporter;
        if (reporter is null || !reporter.IsEnabled(DiagnosticDescriptors.GlyphMissingInEveryAvailableFace))
        {
            return;
        }

        foreach (Rune rune in facts.Cluster.EnumerateRunes())
        {
            if (NeedsNoGlyph(rune.Value))
            {
                continue;
            }

            string codePoint = "U+" + rune.Value.ToString("X4", CultureInfo.InvariantCulture);
            reporter.Report(
                DiagnosticDescriptors.GlyphMissingInEveryAvailableFace,
                arguments: [new("codePoint", codePoint)],
                deduplicationKey: string.Concat("Font.NotDef@", codePoint));
        }
    }

    private static string ScriptOf(string cluster)
    {
        foreach (Rune rune in cluster.EnumerateRunes())
        {
            if (!NeedsNoGlyph(rune.Value))
            {
                UnicodeScript script = CoreUnicode.GetScript(rune.Value);
                if (script is not (UnicodeScript.Common or UnicodeScript.Inherited))
                {
                    return script.ToString();
                }
            }
        }

        return UnicodeScript.Common.ToString();
    }

    private sealed record Choice(FontFace? Face, bool SyntheticBold, bool SyntheticItalic, FallbackOrigin Origin)
    {
        internal static Choice None { get; } = new(null, false, false, FallbackOrigin.NotDef);
    }

    private readonly record struct Decision(FontFace? Face, bool SyntheticBold, bool SyntheticItalic, FallbackOrigin Origin)
    {
        internal bool SameAs(Decision other)
        {
            return ReferenceEquals(Face, other.Face)
                && SyntheticBold == other.SyntheticBold
                && SyntheticItalic == other.SyntheticItalic
                && Origin == other.Origin;
        }
    }

    private readonly record struct ClusterFacts(string Cluster, EmojiPresentation? Emoji);

    private readonly record struct CacheKey(long Version, string Cluster, bool Bold, bool Italic, FontSlot Slot, UnicodeScript? Script, string? Language, bool ColourOnly);
}
