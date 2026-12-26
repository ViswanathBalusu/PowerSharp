// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering;

/// <summary>The read-only calls of agents about the layout and the fonts of text (chapter 12 section 12.2, FR-LYT-451). They take refs, return JSON and never change the deck.</summary>
public static class TextLayoutReads
{
    /// <summary>Explains how a text is laid out: the lines and why they end, what does not fit, the autofit, the fonts and what looks like a defect.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="target">The ref of a shape, cell or text body.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
    /// <param name="maxTokens">The most tokens of the result, or <see langword="null"/> for no limit; lines are left out first.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    /// <returns>The JSON of chapter 12 section 6.16.</returns>
    /// <exception cref="ArgumentNullException">The presentation or the target is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The target is no ref, leads nowhere, or has no text.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxTokens"/> is not positive.</exception>
    /// <exception cref="InvalidOperationException">No shape with a size and no table cell shows the text.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static string ExplainTextLayout(Presentation presentation, string target, IFontProvider? fonts = null, int? maxTokens = null, CancellationToken cancellationToken = default)
    {
        return GetBody(presentation, target).ExplainTextLayout(new MeasureOptions { Fonts = fonts }, maxTokens, cancellationToken).ToJson();
    }

    /// <summary>Measures where a text is on the slide.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="target">The ref of a shape, cell or text body.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    /// <returns>
    /// <c>ref</c>, <c>fits</c>, <c>overflowPt</c>, <c>bounds</c> and <c>paragraphs</c> {<c>paragraph</c>, <c>lines</c>, <c>bounds</c>, <c>runs</c> {<c>line</c>, <c>item</c>,
    /// <c>range</c>, <c>bounds</c>, <c>baseline</c>}}. Boxes are [x, y, width, height] and baselines [x, y] in points on the slide.
    /// </returns>
    /// <exception cref="ArgumentNullException">The presentation or the target is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The target is no ref, leads nowhere, or has no text.</exception>
    /// <exception cref="InvalidOperationException">No shape with a size and no table cell shows the text.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static string MeasureText(Presentation presentation, string target, IFontProvider? fonts = null, CancellationToken cancellationToken = default)
    {
        TextBody body = GetBody(presentation, target);
        TextMeasurement measurement = body.MeasureText(new MeasureOptions { Fonts = fonts }, cancellationToken);
        return Write(writer =>
        {
            writer.WriteString("ref", ElementRef.Of(body).ToString());
            writer.WriteBoolean("fits", measurement.Overflow.Fits);
            writer.WriteNumber("overflowPt", Round(Math.Max(measurement.Overflow.ExcessHeightPt, 0)));
            WriteBox(writer, "bounds", measurement.Bounds.Slide);
            writer.WriteStartArray("paragraphs");
            foreach (ParagraphMeasurement paragraph in measurement.Paragraphs)
            {
                writer.WriteStartObject();
                writer.WriteNumber("paragraph", paragraph.ParagraphIndex);
                writer.WriteNumber("lines", paragraph.LineCount);
                if (paragraph.Bounds is { } bounds)
                {
                    WriteBox(writer, "bounds", bounds.Slide);
                }

                writer.WriteStartArray("runs");
                foreach (RunMeasurement run in paragraph.Runs)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("line", run.LineIndex);
                    writer.WriteNumber("item", run.ItemIndex);
                    WriteNumbers(writer, "range", run.Start, run.Start + run.Length);
                    WriteBox(writer, "bounds", run.Bounds.Slide);
                    WriteNumbers(writer, "baseline", Round(run.Baseline.Slide.X), Round(run.Baseline.Slide.Y));
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>Lists the fonts that are used in place of the requested ones, with fallback fonts and synthesized styles.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="targets">The refs of slides, or <see langword="null"/> for the deck.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns><c>substitutions</c> {<c>font</c>, <c>slot</c>, <c>fontUsed</c>, <c>reason</c>, <c>refs</c>}.</returns>
    /// <exception cref="ArgumentNullException">The presentation is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A target is no ref of a slide.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static string GetSubstitutions(Presentation presentation, IReadOnlyList<string>? targets = null, IFontProvider? fonts = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<FontSubstitutionUse> uses = presentation.GetSubstitutions(fonts, GetSlides(presentation, targets), cancellationToken);
        return Write(writer =>
        {
            writer.WriteStartArray("substitutions");
            foreach (FontSubstitutionUse use in uses)
            {
                writer.WriteStartObject();
                writer.WriteString("font", use.Info.RequestedTypeface);
                writer.WriteString("slot", FontViewContributor.NameOf(use.Info.Slot));
                writer.WriteString("fontUsed", use.Info.UsedFamily);
                writer.WriteString("reason", FontViewContributor.NameOf(use.Info.Reason));
                WriteRefs(writer, use.Refs);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>Lists the characters that no available font has, and the fonts that draw each script.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="targets">The refs of slides, or <see langword="null"/> for the deck.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns><c>missing</c> {<c>character</c>, <c>refs</c>} and <c>fonts</c> {<c>script</c>, <c>font</c>, <c>characters</c>}.</returns>
    /// <exception cref="ArgumentNullException">The presentation is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A target is no ref of a slide.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static string AnalyzeGlyphCoverage(Presentation presentation, IReadOnlyList<string>? targets = null, IFontProvider? fonts = null, CancellationToken cancellationToken = default)
    {
        Slide[] slides = GetSlides(presentation, targets);
        GlyphCoverageReport report = GlyphCoverageAnalyzer.Analyze(DeckFontUse.Of(slides, SharedFonts.For(presentation, fonts), cancellationToken));
        return Write(writer =>
        {
            writer.WriteStartArray("missing");
            foreach (MissingGlyph glyph in report.Missing)
            {
                writer.WriteStartObject();
                writer.WriteString("character", string.Create(CultureInfo.InvariantCulture, $"U+{glyph.Character.Value:X4}"));
                WriteRefs(writer, glyph.Refs);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("fonts");
            foreach (ScriptFont font in report.Fonts)
            {
                writer.WriteStartObject();
                writer.WriteString("script", FontViewContributor.NameOf(font.Script));
                writer.WriteString("font", font.Family);
                writer.WriteNumber("characters", font.CharacterCount);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    private static TextBody GetBody(Presentation presentation, string target)
    {
        return Resolve(presentation, target, nameof(target)) switch
        {
            TextBody body => body,
            ITextBodyOwner { TextBody: { } body } => body,
            _ => throw new ArgumentException("The target is no shape, cell or text body with text.", nameof(target)),
        };
    }

    private static Slide[] GetSlides(Presentation presentation, IReadOnlyList<string>? targets)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return targets is null
            ? [.. presentation.Slides]
            : [.. targets.Select(target => Resolve(presentation, target, nameof(targets)) as Slide ?? throw new ArgumentException("A target is no slide.", nameof(targets)))];
    }

    private static object Resolve(Presentation presentation, string target, string parameter)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(target, parameter);
        if (!ElementRef.TryParse(target, out ElementRef? reference, out RefSyntaxError? syntax))
        {
            throw new ArgumentException(syntax.Message, parameter);
        }

        return RefResolver.Default.TryResolve(presentation, reference, out object? node, out RefError? error) ? node : throw new ArgumentException(error.Message, parameter);
    }

    private static string Write(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    private static void WriteRefs(Utf8JsonWriter writer, IReadOnlyList<ElementRef> refs)
    {
        writer.WriteStartArray("refs");
        foreach (ElementRef reference in refs)
        {
            writer.WriteStringValue(reference.ToString());
        }

        writer.WriteEndArray();
    }

    private static void WriteBox(Utf8JsonWriter writer, string name, RectangleF box)
    {
        WriteNumbers(writer, name, Round(box.X), Round(box.Y), Round(box.Width), Round(box.Height));
    }

    private static void WriteNumbers(Utf8JsonWriter writer, string name, params ReadOnlySpan<double> values)
    {
        writer.WriteStartArray(name);
        foreach (double value in values)
        {
            writer.WriteNumberValue(value);
        }

        writer.WriteEndArray();
    }

    private static double Round(double value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero) + 0.0;
    }
}
