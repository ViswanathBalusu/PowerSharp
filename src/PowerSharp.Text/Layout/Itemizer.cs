// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

/// <summary>
/// Turns a paragraph of the layout input into items (chapter 12 section 6.11.1 steps 1 to 3, FR-LYT-191, FR-LYT-192): it joins the text of
/// the runs, applies the caps, runs the bidi algorithm and the script itemization, gives every character a font slot and a face with
/// fallback, and cuts the text wherever one of these changes.
/// </summary>
/// <remarks>
/// Neighbouring runs whose styles are equal give one item, so that a word that the model holds in two runs still gets its kerning and its
/// ligatures. The object holds no state of a paragraph and is as thread-safe as the resolver and the fallback that it is given.
/// </remarks>
internal sealed class Itemizer
{
    /// <summary>The size of the capitals that stand for lower-case letters in synthesized small capitals (section 6.21, <c>SmallCapsScale</c>).</summary>
    internal const float SmallCapsScale = 0.8f;

    /// <summary>The size of superscript and subscript text (section 6.21, <c>SuperSubScale</c>).</summary>
    internal const float SuperSubScale = 2f / 3f;

    // Never changed.
    private static readonly List<(int Start, int Length)> s_none = [];

    private const char TabCharacter = '\t';
    private const char LineSeparator = '\u2028';
    private const char ObjectReplacement = '\uFFFC';

    private readonly IFontProvider _provider;
    private readonly FontResolver _resolver;
    private readonly FontFallback _fallback;
    private readonly string _defaultHanScript;

    /// <summary>Initializes an itemizer.</summary>
    /// <param name="provider">The provider that has the faces.</param>
    /// <param name="resolver">The resolver of typeface names.</param>
    /// <param name="fallback">The fallback for clusters that a face does not cover.</param>
    /// <param name="options">The font options for a provider that is not a <see cref="FontProvider"/>.</param>
    internal Itemizer(IFontProvider provider, FontResolver resolver, FontFallback fallback, FontOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(fallback);
        _provider = provider;
        _resolver = resolver;
        _fallback = fallback;
        _defaultHanScript = (provider is FontProvider concrete ? concrete.Options : options ?? FontOptions.Default).DefaultHanScript;
    }

    /// <summary>Itemizes a paragraph.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="verticalType">The text direction of the body: it decides which characters stand upright.</param>
    /// <param name="transform">A transform of the text of the runs, or <see langword="null"/>.</param>
    /// <returns>The text, levels and items of the paragraph.</returns>
    internal ItemizedParagraph Itemize(LayoutParagraph paragraph, LayoutVerticalType verticalType = LayoutVerticalType.Horizontal, ITextTransform? transform = null)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        List<(int Start, int Length)>? reduced = null;
        InlineSpan[] spans = BuildText(paragraph, transform, ref reduced, out string text, out MappedItemText? letters);
        var bidi = BidiParagraph.Create(text, paragraph.Style.RightToLeft ? BidiDirection.RightToLeft : BidiDirection.LeftToRight, GetEmbeddings(spans));
        IReadOnlyList<ScriptRun> scripts = ScriptItemizer.Itemize(text);
        var items = new List<LayoutItem>(1);
        var builder = new ItemBuilder(text, bidi, scripts, reduced ?? s_none, verticalType, items);
        for (int i = 0; i < spans.Length; i++)
        {
            InlineSpan span = spans[i];
            if (span.Length == 0)
            {
                continue;
            }

            if (span.Inline is LayoutInline.Text)
            {
                foreach (FaceRun run in ResolveFaces(text.AsSpan(span.Start, span.Length), span.Inline.Style))
                {
                    builder.AddText(i, span, run);
                }
            }
            else
            {
                items.Add(CreateStyleItem(span.Inline.Style) with
                {
                    Kind = span.Inline is LayoutInline.Object ? LayoutItemKind.Object : LayoutItemKind.Break,
                    Start = span.Start,
                    Length = span.Length,
                    InlineIndex = i,
                    Level = bidi.Levels[span.Start],
                    InlineObject = span.Inline as LayoutInline.Object,
                });
            }
        }

        LayoutItem end = CreateStyleItem(paragraph.EndStyle) with { Start = text.Length, InlineIndex = spans.Length, Level = bidi.ParagraphLevel };
        return new ItemizedParagraph(paragraph, text, spans, bidi, items.AsReadOnly(), end, letters);
    }

    /// <summary>
    /// Creates an item without text that has the face and the size of a style: the height of a line break, of an empty paragraph and of an
    /// inline object comes from it. The face is that of the Latin slot.
    /// </summary>
    private LayoutItem CreateStyleItem(LayoutRunStyle style)
    {
        ResolvedTypeface primary = ResolvePrimary(style, FontSlot.Latin, UnicodeScript.Common);
        return new LayoutItem
        {
            Kind = LayoutItemKind.Break,
            Start = 0,
            Length = 0,
            InlineIndex = 0,
            Style = style,
            Typeface = primary.Request.Family ?? string.Empty,
            Face = primary.Face,
            SyntheticBold = primary.SyntheticBold,
            SyntheticItalic = primary.SyntheticItalic,
            PrimarySubstitutions = primary.Substitutions,
            SizeScale = GetBaselineScale(style),
        };
    }

    private InlineSpan[] BuildText(LayoutParagraph paragraph, ITextTransform? transform, ref List<(int Start, int Length)>? reduced, out string text, out MappedItemText? letters)
    {
        var spans = new InlineSpan[paragraph.Inlines.Count];
        if (spans.Length == 1 && transform is null && paragraph.Inlines[0] is LayoutInline.Text { Style.Caps: LayoutCaps.None } only)
        {
            // The usual paragraph: its text is that of its one run.
            text = only.Value;
            letters = null;
            spans[0] = new InlineSpan(only, 0, text.Length, null);
            return spans;
        }

        var all = new StringBuilder();
        List<(int Start, int Length, string Letters, OffsetMap Offsets)>? smallCapitals = null;
        for (int i = 0; i < spans.Length; i++)
        {
            LayoutInline inline = paragraph.Inlines[i];
            int start = all.Length;
            OffsetMap? map = null;
            switch (inline)
            {
                case LayoutInline.Text run:
                    string value = run.Value;
                    TransformedText? transformed = value.Length == 0 ? null : transform?.Transform(value, run.Style.Language);
                    value = transformed?.Text ?? value;
                    if (run.Style.Caps == LayoutCaps.All)
                    {
                        value = CapsTransform.ToCapitals(value, run.Style.Language, out map);
                    }
                    else if (run.Style.Caps == LayoutCaps.Small)
                    {
                        string typed = value;
                        value = SynthesizeSmallCaps(value, run.Style, start, reduced ??= [], out map);
                        if (map is not null)
                        {
                            (smallCapitals ??= []).Add((start, value.Length, typed, map));
                        }
                    }

                    map = transformed is null ? map : TransformedText.Join(transformed.CreateMap(run.Value.Length), map);
                    _ = all.Append(value);
                    break;
                case LayoutInline.Object:
                    _ = all.Append(ObjectReplacement);
                    break;
                default:
                    _ = all.Append(LineSeparator);
                    break;
            }

            spans[i] = new InlineSpan(inline, start, all.Length - start, map);
        }

        text = all.ToString();
        letters = smallCapitals is null ? null : GetLetters(text, smallCapitals);
        return spans;
    }

    /// <summary>Puts the letters that synthesized small capitals stand for back into a text.</summary>
    private static MappedItemText GetLetters(string text, List<(int Start, int Length, string Letters, OffsetMap Offsets)> smallCapitals)
    {
        var result = new StringBuilder(text.Length);
        int[] offsets = new int[text.Length + 1];
        int position = 0;
        foreach ((int start, int length, string letters, OffsetMap map) in smallCapitals)
        {
            Keep(start);
            for (int i = 0; i < length; i++)
            {
                offsets[start + i] = result.Length + map[i];
            }

            _ = result.Append(letters);
            position = start + length;
        }

        Keep(text.Length);
        offsets[^1] = result.Length;
        return new MappedItemText(result.ToString(), new OffsetMap(offsets));

        void Keep(int end)
        {
            for (int i = position; i < end; i++)
            {
                offsets[i] = result.Length + i - position;
            }

            _ = result.Append(text, position, end - position);
        }
    }

    private string SynthesizeSmallCaps(string value, LayoutRunStyle style, int start, List<(int Start, int Length)> reduced, out OffsetMap? map)
    {
        var ranges = new List<(int Start, int Length)>();
        foreach (FaceRun run in ResolveFaces(value, style))
        {
            if (!run.SmallCaps)
            {
                ranges.Add((run.Start, run.Length));
            }
        }

        var local = new List<(int Start, int Length)>();
        string result = CapsTransform.ToSmallCapitals(value, ranges, style.Language, local, out map);
        foreach ((int from, int length) in local)
        {
            reduced.Add((start + from, length));
        }

        return result;
    }

    /// <summary>Gives every character of a run its slot and face (sections 6.4.1 and 6.4.2).</summary>
    private List<FaceRun> ResolveFaces(ReadOnlySpan<char> text, LayoutRunStyle style)
    {
        var runs = new List<FaceRun>(1);
        bool hasSymbol = style.Fonts.Symbol is { Typeface.Length: > 0 };
        LanguageSystemTag language = style.Caps == LayoutCaps.Small ? LanguageSystemTag.FromLanguage(style.Language) : default;
        foreach (FontSlotRun slotRun in FontSlotClassifier.Itemize(text, style.Language, style.AlternateLanguage, hasSymbol))
        {
            ResolvedTypeface primary = ResolvePrimary(style, slotRun.Slot, slotRun.Script);
            string typeface = primary.Request.Family ?? string.Empty;
            ReadOnlySpan<char> part = text.Slice(slotRun.Start, slotRun.Length);
            if (style.Caps != LayoutCaps.Small && FontFallback.IsWhollyPrimary(primary, part))
            {
                runs.Add(new FaceRun(slotRun.Start, slotRun.Length, primary.Face, primary.SyntheticBold, primary.SyntheticItalic, FallbackOrigin.Primary, slotRun.Slot, null, false, typeface, primary.Substitutions));
                continue;
            }

            foreach (FallbackSegment segment in _fallback.Resolve(_provider, primary, part).Segments)
            {
                MappedItemText? mapped = null;
                if (!part.Slice(segment.Start, segment.Length).SequenceEqual(segment.Text))
                {
                    mapped = MapSymbols(typeface, part.Slice(segment.Start, segment.Length), segment.Text);
                }

                bool smallCaps = style.Caps == LayoutCaps.Small
                    && segment.Face is { } face
                    && FeatureSettings.SupportsSmallCaps(face, ScriptTag.FromScript(slotRun.Script), language);
                runs.Add(new FaceRun(slotRun.Start + segment.Start, segment.Length, segment.Face, segment.SyntheticBold, segment.SyntheticItalic, segment.Origin, slotRun.Slot, mapped, smallCaps, typeface, primary.Substitutions));
            }
        }

        return runs;
    }

    private ResolvedTypeface ResolvePrimary(LayoutRunStyle style, FontSlot slot, UnicodeScript script)
    {
        FontSlotRequest request = slot switch
        {
            FontSlot.EastAsian => style.Fonts.EastAsian,
            FontSlot.ComplexScript => style.Fonts.ComplexScript,
            FontSlot.Symbol when style.Fonts.Symbol is { } symbol => symbol,
            _ => style.Fonts.Latin,
        };
        string family = request.Typeface;

        // The Latin slot asks the script map first; the other slots only when the theme font names no typeface (section 6.4.3).
        if (request.Scripts is { } map && (slot == FontSlot.Latin || string.IsNullOrWhiteSpace(family)))
        {
            family = map.Resolve(slot, script, style.Language, style.AlternateLanguage, _defaultHanScript) ?? family;
        }

        return _resolver.Resolve(_provider, new FontRequest(family, style.Bold, style.Italic, slot, script, style.Language));
    }

    /// <summary>Finds the offsets of a text whose symbol characters the fallback replaced, one character at a time.</summary>
    private static MappedItemText MapSymbols(string family, ReadOnlySpan<char> source, string mapped)
    {
        string name = family.Trim().TrimStart('@').Trim();
        int[] sources = new int[mapped.Length + 1];
        int count = 0;
        for (int i = 0; i < source.Length; i++)
        {
            int units = SymbolFontRemapping.TryMap(name, source[i], out int codePoint) && codePoint > char.MaxValue ? 2 : 1;
            for (int unit = 0; unit < units && count < mapped.Length; unit++)
            {
                sources[count++] = i;
            }
        }

        sources[mapped.Length] = source.Length;
        return new MappedItemText(mapped, new OffsetMap(sources));
    }

    private static float GetBaselineScale(LayoutRunStyle style)
    {
        return style.BaselineShift == 0 ? 1 : SuperSubScale;
    }

    /// <summary>The runs with an effective right-to-left flag (FR-LYT-105); neighbours are one embedding.</summary>
    private static BidiEmbeddingRun[] GetEmbeddings(InlineSpan[] spans)
    {
        List<BidiEmbeddingRun>? runs = null;
        foreach (InlineSpan span in spans)
        {
            if (span.Length == 0 || !span.Inline.Style.RightToLeft || span.Inline is LayoutInline.Break)
            {
                continue;
            }

            runs ??= [];
            if (runs.Count > 0 && runs[^1].End == span.Start)
            {
                runs[^1] = new BidiEmbeddingRun(runs[^1].Start, runs[^1].Length + span.Length);
            }
            else
            {
                runs.Add(new BidiEmbeddingRun(span.Start, span.Length));
            }
        }

        return runs is null ? [] : [.. runs];
    }

    private readonly record struct FaceRun(int Start, int Length, FontFace? Face, bool SyntheticBold, bool SyntheticItalic, FallbackOrigin Origin, FontSlot Slot, MappedItemText? Mapped, bool SmallCaps, string Typeface, IReadOnlyList<FontSubstitutionInfo> Substitutions);

    /// <summary>Cuts the stretches of one face at the other changes and appends the items.</summary>
    private sealed class ItemBuilder(
        string text,
        BidiParagraph bidi,
        IReadOnlyList<ScriptRun> scripts,
        List<(int Start, int Length)> reduced,
        LayoutVerticalType verticalType,
        List<LayoutItem> items)
    {
        // The stretches come in text order, so the script run and the reduced range only move forward.
        private int _script;
        private int _reduced;

        internal void AddText(int inlineIndex, InlineSpan span, FaceRun run)
        {
            int start = span.Start + run.Start;
            int end = start + run.Length;
            int position = start;
            while (position < end)
            {
                Traits traits = GetTraits(position, run.Face, span.Inline.Style.Kumimoji);
                int next = GraphemeEnd(position, end);
                while (next < end && traits.Kind == LayoutItemKind.Text && GetTraits(next, run.Face, span.Inline.Style.Kumimoji) == traits)
                {
                    next = GraphemeEnd(next, end);
                }

                var item = new LayoutItem
                {
                    Kind = traits.Kind,
                    Start = position,
                    Length = next - position,
                    InlineIndex = inlineIndex,
                    Style = span.Inline.Style,
                    Level = traits.Level,
                    Script = scripts[traits.ScriptIndex].Script,
                    Slot = run.Slot,
                    Typeface = run.Typeface,
                    Face = run.Face,
                    SyntheticBold = run.SyntheticBold,
                    SyntheticItalic = run.SyntheticItalic,
                    Origin = run.Origin,
                    PrimarySubstitutions = run.Substitutions,
                    UsesSmallCapsFeature = run.SmallCaps,
                    SizeScale = GetBaselineScale(span.Inline.Style) * (traits.IsReduced ? SmallCapsScale : 1),
                    Orientation = traits.Orientation,
                    Mapped = CutMapped(run.Mapped, position - start, next - position),
                };
                if (items.Count > 0 && items[^1].CanMergeWith(item))
                {
                    items[^1] = items[^1] with { Length = items[^1].Length + item.Length };
                }
                else
                {
                    items.Add(item);
                }

                position = next;
            }
        }

        private int GraphemeEnd(int position, int end)
        {
            return position + GraphemeEnumerator.NextBoundary(text.AsSpan(position, end - position), 0);
        }

        private Traits GetTraits(int position, FontFace? face, bool kumimoji)
        {
            while (_script + 1 < scripts.Count && scripts[_script + 1].Start <= position)
            {
                _script++;
            }

            while (_reduced < reduced.Count && reduced[_reduced].Start + reduced[_reduced].Length <= position)
            {
                _reduced++;
            }

            LayoutItemKind kind = text[position] switch
            {
                TabCharacter => LayoutItemKind.Tab,
                LineSeparator => LayoutItemKind.Break,
                _ => LayoutItemKind.Text,
            };
            bool isReduced = _reduced < reduced.Count && reduced[_reduced].Start <= position;
            return new Traits(kind, bidi.Levels[position], _script, isReduced, GetOrientation(position, face, kumimoji));
        }

        private LayoutItemOrientation GetOrientation(int position, FontFace? face, bool kumimoji)
        {
            switch (verticalType)
            {
                case LayoutVerticalType.WordArtVertical or LayoutVerticalType.WordArtVerticalRtl:
                    // Punctuation with a glyph for vertical text has that one and its vertical advance, not a cell.
                    int stacked = GraphemeEnumerator.Decode(text, position, out int size);
                    return VerticalOrientation.UsesVerticalAlternate(stacked) && HasVerticalGlyph(face, position, size) ? LayoutItemOrientation.Upright : LayoutItemOrientation.Stacked;
                case LayoutVerticalType.EastAsianVertical or LayoutVerticalType.MongolianVertical:
                    if (kumimoji && TateChuYoko.IsDigit(text[position]) && GraphemeEnd(position, text.Length) == position + 1)
                    {
                        return LayoutItemOrientation.HorizontalInVertical;
                    }

                    int codePoint = GraphemeEnumerator.Decode(text, position, out int length);
                    bool alternate = VerticalOrientation.UsesVerticalAlternate(codePoint) && HasVerticalGlyph(face, position, length);
                    return VerticalOrientation.IsUpright(codePoint, alternate) ? LayoutItemOrientation.Upright : LayoutItemOrientation.Sideways;
                default:
                    return LayoutItemOrientation.Horizontal;
            }
        }

        /// <summary>Tells whether the face has a glyph of its own for a character in vertical text: shaping it upright gives another glyph.</summary>
        private bool HasVerticalGlyph(FontFace? face, int position, int length)
        {
            if (face is null)
            {
                return false;
            }

            var request = new ShapingRequest(face, 1, TextDirection.LeftToRight, ScriptTag.FromScript(scripts[_script].Script), default, Vertical: false);
            ShapedText horizontal = TextShaper.Shared.Shape(text, position, length, request);
            ShapedText vertical = TextShaper.Shared.Shape(text, position, length, request with { Vertical = true });
            return !horizontal.GlyphIds.SequenceEqual(vertical.GlyphIds);
        }

        private static MappedItemText? CutMapped(MappedItemText? mapped, int start, int length)
        {
            if (mapped is null)
            {
                return null;
            }

            int from = 0;
            while (from < mapped.Text.Length && mapped.Offsets[from] < start)
            {
                from++;
            }

            int to = from;
            while (to < mapped.Text.Length && mapped.Offsets[to] < start + length)
            {
                to++;
            }

            int[] sources = new int[to - from + 1];
            for (int i = from; i < to; i++)
            {
                sources[i - from] = mapped.Offsets[i] - start;
            }

            sources[^1] = length;
            return new MappedItemText(mapped.Text[from..to], new OffsetMap(sources));
        }

        private readonly record struct Traits(LayoutItemKind Kind, byte Level, int ScriptIndex, bool IsReduced, LayoutItemOrientation Orientation);
    }
}
