// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>A size in points in a <see cref="LayoutExplanation"/>.</summary>
/// <param name="Width">The width along the lines, or <see langword="null"/> when it does not matter.</param>
/// <param name="Height">The height across the lines.</param>
public sealed record ExplainedSize(double? Width, double Height);

/// <summary>What the autofit did. Pairs are the font scale and the line-spacing reduction in percent.</summary>
/// <param name="Mode"><c>none</c>, <c>normal</c> or <c>shape</c>.</param>
/// <param name="Tried">The pairs that were tried, in order.</param>
/// <param name="Chosen">The pair that the layout has, or <see langword="null"/> without normal autofit.</param>
/// <param name="Reason">
/// Why: <c>declared</c> (the values of the presentation, whose text did not change), <c>firstFit</c>, <c>minimumReached</c> (the text does not fit at the last pair either)
/// or <c>notRecomputed</c> (the text changed, but the options keep the declared values); <see langword="null"/> without normal autofit.
/// </param>
public sealed record ExplainedAutofit(string Mode, IReadOnlyList<IReadOnlyList<double>> Tried, IReadOnlyList<double>? Chosen, string? Reason);

/// <summary>A typeface that the text asks for and the font that draws it.</summary>
/// <param name="Requested">The typeface that the text names, with theme fonts resolved; empty when it names none.</param>
/// <param name="Slot"><c>latin</c>, <c>eastAsian</c>, <c>complexScript</c> or <c>symbol</c>.</param>
/// <param name="Used">The family that is used, or <see langword="null"/> when there is none.</param>
/// <param name="Reason">A <see cref="SubstitutionReason"/>, or <see langword="null"/> when it is the requested one.</param>
/// <param name="Synthetic"><c>bold</c>, <c>italic</c> or <c>boldItalic</c> when the font has no such face, else <see langword="null"/>.</param>
/// <param name="Refs">The runs, and the paragraphs for their bullets, in reading order.</param>
public sealed record ExplainedFont(string Requested, string Slot, string? Used, string? Reason, string? Synthetic, IReadOnlyList<string> Refs);

/// <summary>A line and why it ends.</summary>
/// <param name="Para">The index of the paragraph.</param>
/// <param name="Range">The offsets of the first character and behind the last one, in the text of the paragraph.</param>
/// <param name="Break">A <see cref="LineEndReason"/>.</param>
/// <param name="Width">The width in points.</param>
/// <param name="Baseline">The position of the baseline from the top of the text area in points.</param>
public sealed record ExplainedLine(int Para, IReadOnlyList<int> Range, string Break, double Width, double Baseline);

/// <summary>Something that a reader may see as a defect.</summary>
/// <param name="Code">The diagnostic code.</param>
/// <param name="Ref">The place, or <see langword="null"/> for the whole text.</param>
/// <param name="Message">What it is, in English.</param>
public sealed record ExplainedWarning(string Code, string? Ref, string Message);

/// <summary>How many entries a budget took from the ends of the lists of a <see cref="LayoutExplanation"/>.</summary>
/// <param name="Lines">The number of lines.</param>
/// <param name="Warnings">The number of warnings.</param>
/// <param name="Fonts">The number of fonts.</param>
public sealed record ExplainedOmissions(int Lines, int Warnings, int Fonts);

/// <summary>
/// Why a text looks as it does (chapter 12 section 6.16, FR-LYT-314): the fonts that are used in place of the requested ones, the line breaks, what does not fit and
/// what the autofit did. Equal text, formatting and fonts give an equal explanation.
/// </summary>
public sealed record LayoutExplanation
{
    // Letters of every script stay as they are: the text never goes into HTML.
    private static readonly LayoutExplanationJsonContext s_json = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>Gets the ref of the text, or <see langword="null"/> when it is not in a presentation; the other refs are then relative.</summary>
    public string? Ref { get; init; }

    /// <summary>Gets a value indicating whether the text fits its area.</summary>
    public required bool Fits { get; init; }

    /// <summary>Gets the size of the area.</summary>
    public required ExplainedSize Available { get; init; }

    /// <summary>Gets the size that the text needs. It has a width only when a line is too wide.</summary>
    public required ExplainedSize Needed { get; init; }

    /// <summary>Gets the index of the first paragraph that does not fit, or <see langword="null"/>.</summary>
    public int? FirstOverflowParagraph { get; init; }

    /// <summary>Gets what the autofit did.</summary>
    public required ExplainedAutofit Autofit { get; init; }

    /// <summary>Gets the fonts in the order of their first use.</summary>
    public IReadOnlyList<ExplainedFont> Fonts { get; init; } = [];

    /// <summary>Gets the lines that are shown.</summary>
    public IReadOnlyList<ExplainedLine> Lines { get; init; } = [];

    /// <summary>Gets the warnings in reading order.</summary>
    public IReadOnlyList<ExplainedWarning> Warnings { get; init; } = [];

    /// <summary>Gets what was left out to stay within a budget, or <see langword="null"/>.</summary>
    public ExplainedOmissions? Omitted { get; init; }

    /// <summary>Writes the explanation as JSON on one line.</summary>
    /// <returns>The JSON text; equal explanations give equal text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, s_json.LayoutExplanation);
    }

    /// <summary>Shortens the explanation until it is within a budget: lines go first, then warnings, then fonts, each from the end. The other fields always stay.</summary>
    /// <param name="budget">The budget.</param>
    /// <param name="measure">Measures a JSON text in the unit of the budget, for example in tokens.</param>
    /// <returns>This explanation when it is within the budget, else a shorter one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="measure"/> is <see langword="null"/>.</exception>
    public LayoutExplanation Shorten(int budget, Func<string, int> measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        if (measure(ToJson()) <= budget)
        {
            return this;
        }

        // The number of entries to take, counted through the three lists in the order in which they go.
        int low = 1;
        int high = Lines.Count + Warnings.Count + Fonts.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (measure(Without(middle).ToJson()) <= budget)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return high == 0 ? this : Without(high);
    }

    /// <summary>Explains a layout.</summary>
    /// <param name="input">What was laid out.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="reference">The ref of the text, or <see langword="null"/>.</param>
    /// <param name="getRunRef">Gives the ref of a run or paragraph from the paragraph index and the index of the inline, which is -1 for the paragraph itself.</param>
    internal static LayoutExplanation Create(TextLayoutInput input, TextLayout layout, string? reference = null, Func<int, int, string>? getRunRef = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(layout);
        getRunRef ??= RelativeRef;
        LayoutTrace trace = layout.Trace;
        OverflowInfo overflow = layout.Overflow;
        var lines = new ExplainedLine[layout.Lines.Count];
        for (int i = 0; i < lines.Length; i++)
        {
            LayoutLine line = layout.Lines[i];
            lines[i] = new ExplainedLine(line.ParagraphIndex, [line.Start, line.Start + line.Length], line.EndReason.ToString(), Round(line.Bounds.Width), Round(line.BaselinePt));
        }

        return new LayoutExplanation
        {
            Ref = reference,
            Fits = overflow.Fits,
            Available = new ExplainedSize(Round(trace.Available.Width), Round(trace.Available.Height)),
            Needed = new ExplainedSize(
                overflow.ExcessWidthPt > 0 ? Round(GetLineWidth(layout, trace) + overflow.ExcessWidthPt) : null,
                Round(overflow.ExcessHeightPt > 0 ? trace.Available.Height + overflow.ExcessHeightPt : layout.ContentBounds.Height)),
            FirstOverflowParagraph = trace.FirstOverflowParagraph < 0 ? null : trace.FirstOverflowParagraph,
            Autofit = ExplainAutofit(input.Box.Autofit, layout.Autofit, trace.Trials),
            Fonts = ExplainFonts(layout, getRunRef),
            Lines = lines,
            Warnings = ExplainWarnings(layout, trace, getRunRef),
        };
    }

    // The columns are narrower than the area.
    private static float GetLineWidth(TextLayout layout, LayoutTrace trace)
    {
        return layout.Columns.Count > 0 ? layout.Columns[0].Bounds.Width : trace.Available.Width;
    }

    private static ExplainedAutofit ExplainAutofit(LayoutAutofit declared, AutofitResult? result, IReadOnlyList<AutofitTrial> trials)
    {
        if (result is null || declared.Kind != LayoutAutofitKind.Normal)
        {
            return new ExplainedAutofit(declared.Kind == LayoutAutofitKind.Shape ? "shape" : "none", [], null, null);
        }

        var tried = new IReadOnlyList<double>[trials.Count];
        for (int i = 0; i < tried.Length; i++)
        {
            tried[i] = Pair(trials[i].FontScale, trials[i].LineSpacingReduction);
        }

        string reason = trials.Count > 0
            ? trials[^1].Fits ? "firstFit" : "minimumReached"
            : declared.IsStale ? "notRecomputed" : "declared";
        return new ExplainedAutofit("normal", tried, Pair(result.FontScale, result.LineSpacingReduction), reason);
    }

    private static double[] Pair(float scale, float reduction)
    {
        return [Round(scale * 100), Round(reduction * 100)];
    }

    private static List<ExplainedFont> ExplainFonts(TextLayout layout, Func<int, int, string> getRunRef)
    {
        var fonts = new List<ExplainedFont>();
        var refs = new Dictionary<(string, FontSlot, string?, string?, string?), List<string>>();
        foreach (FontUse use in FontUse.Of(layout))
        {
            LayoutItem item = use.Item;
            string? reason = null;
            foreach (FontSubstitutionInfo change in use.GetSubstitutions())
            {
                reason = change.Reason == SubstitutionReason.SyntheticStyle ? reason : change.Reason.ToString();
            }

            string? synthetic = (item.SyntheticBold, item.SyntheticItalic) switch
            {
                (true, true) => "boldItalic",
                (true, false) => "bold",
                (false, true) => "italic",
                _ => null,
            };
            (string Typeface, FontSlot Slot, string? Used, string? Reason, string? Synthetic) key = (item.Typeface.Trim(), item.Slot, item.Face?.FamilyName, reason, synthetic);
            if (!refs.TryGetValue(key, out List<string>? places))
            {
                places = [];
                refs.Add(key, places);
                fonts.Add(new ExplainedFont(key.Typeface, NameOf(item.Slot), key.Used, reason, synthetic, places.AsReadOnly()));
            }

            string place = GetRef(use, getRunRef);
            if (places.Count == 0 || !places.Contains(place))
            {
                places.Add(place);
            }
        }

        return fonts;
    }

    private static List<ExplainedWarning> ExplainWarnings(TextLayout layout, LayoutTrace trace, Func<int, int, string> getRunRef)
    {
        var warnings = new List<ExplainedWarning>();
        if (trace.Trials.Count > 0 && !trace.Trials[^1].Fits)
        {
            warnings.Add(new ExplainedWarning("PS1214", null, "normal autofit reached its minimum scale and the text still overflows"));
        }

        var seen = new HashSet<(string, string)>();
        foreach (FontUse use in FontUse.Of(layout))
        {
            string place = GetRef(use, getRunRef);
            if (use.IsMissing)
            {
                foreach (Rune rune in MissingCharacters(use))
                {
                    Add("PS1204", place, string.Create(CultureInfo.InvariantCulture, $"no available font has the character U+{rune.Value:X4}"));
                }
            }

            if (use.Item.SyntheticBold || use.Item.SyntheticItalic)
            {
                string style = use.Item.SyntheticBold ? use.Item.SyntheticItalic ? "bold and italic are" : "bold is" : "italic is";
                Add("PS1207", place, $"{style} synthesized because the font {use.Item.Face?.FamilyName} has no such face");
            }
        }

        foreach (LayoutLine line in layout.Lines)
        {
            if (line.EndReason == LineEndReason.Emergency)
            {
                Add("PS1213", getRunRef(line.ParagraphIndex, -1), "emergency break inside a word");
            }
        }

        return warnings;

        void Add(string code, string place, string message)
        {
            if (seen.Add((place, message)))
            {
                warnings.Add(new ExplainedWarning(code, place, message));
            }
        }
    }

    /// <summary>Gets the characters of a text without a font that its face does not have, without those that need no glyph.</summary>
    internal static IEnumerable<Rune> MissingCharacters(FontUse use)
    {
        var result = new List<Rune>();
        foreach (Rune rune in use.Text.EnumerateRunes())
        {
            if (FontFallback.IsMissing(use.Item.Face, rune) && !result.Contains(rune))
            {
                result.Add(rune);
            }
        }

        return result;
    }

    private static string GetRef(FontUse use, Func<int, int, string> getRunRef)
    {
        return getRunRef(use.ParagraphIndex, use.IsBullet ? -1 : use.Item.InlineIndex);
    }

    private static string RelativeRef(int paragraph, int inline)
    {
        return inline < 0 ? string.Create(CultureInfo.InvariantCulture, $"para:{paragraph}") : string.Create(CultureInfo.InvariantCulture, $"para:{paragraph}/run:{inline}");
    }

    private static string NameOf(FontSlot slot)
    {
        return JsonNamingPolicy.CamelCase.ConvertName(slot.ToString());
    }

    private static double Round(float value)
    {
        return Math.Round((double)value, 2, MidpointRounding.AwayFromZero) + 0.0;
    }

    private LayoutExplanation Without(int count)
    {
        int lines = Math.Min(count, Lines.Count);
        int warnings = Math.Min(count - lines, Warnings.Count);
        int fonts = Math.Min(count - lines - warnings, Fonts.Count);
        return this with
        {
            Lines = Head(Lines, lines),
            Warnings = Head(Warnings, warnings),
            Fonts = Head(Fonts, fonts),
            Omitted = new ExplainedOmissions((Omitted?.Lines ?? 0) + lines, (Omitted?.Warnings ?? 0) + warnings, (Omitted?.Fonts ?? 0) + fonts),
        };
    }

    private static T[] Head<T>(IReadOnlyList<T> list, int without)
    {
        var result = new T[list.Count - without];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = list[i];
        }

        return result;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, GenerationMode = JsonSourceGenerationMode.Metadata, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LayoutExplanation))]
internal sealed partial class LayoutExplanationJsonContext : JsonSerializerContext;
#pragma warning restore PSR003
