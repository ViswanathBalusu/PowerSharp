// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>
/// Adds the text of a page that is only a picture (T31.20.03, spec 31 FR-IMP-229): the page is drawn, the recognizer of the options reads it, and each line that it finds becomes a text mark
/// that paints nothing, as programs that recognize text write it into PDF files. From there on it is treated like any invisible text.
/// </summary>
/// <param name="recognizer">The recognizer of the options.</param>
/// <param name="renderer">Draws the page.</param>
/// <param name="font">Finds the font of the text.</param>
/// <param name="mostGlyphs">The most characters of a page.</param>
/// <param name="guard">Receives PS3119 and cancels.</param>
/// <param name="language">The language of the document, or <see langword="null"/>.</param>
internal sealed class OcrTextLayer(ITextRecognizer recognizer, PageRenderer renderer, Func<PdfFont> font, ImportLimit mostGlyphs, LimitGuard guard, string? language)
{
    /// <summary>The resolution that recognizers expect.</summary>
    public const int LeastDpi = 300;

    private const int InvisibleMode = 3;
    private const double WideWidth = 1;
    private const double NarrowWidth = 0.5;

    // Characters from the Hangul letters on are as wide as high in the fonts of East Asia, with a few exceptions that do not matter for text that nobody sees.
    private const int FirstWide = 0x1100;

    // The box of a line can be lower than the font when no character has a descender, and higher when there is an accent on a capital.
    private const double LeastFill = 0.6;
    private const double MostFill = 1.4;

    /// <summary>Reads the text of a page.</summary>
    /// <param name="marks">The marks of the page.</param>
    /// <param name="geometry">The box of the page.</param>
    /// <returns>The marks of the lines, in the order of the recognizer.</returns>
    public IReadOnlyList<PageMark> Read(IReadOnlyList<PageMark> marks, in PageGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(marks);
        PdfMatrix toPicture = PageToSlideTransform.Create(geometry, geometry.Width, geometry.Height, PageFit.Stretch);
        if (!toPicture.TryInvert(out PdfMatrix toPage))
        {
            return [];
        }

        PagePicture picture = renderer.Render(marks, toPicture, new PdfRectangle(0, 0, geometry.Width, geometry.Height));
        IReadOnlyList<RecognizedLine>? lines = Recognize(picture.Data, new SizeF((float)geometry.Width, (float)geometry.Height));
        guard.ThrowIfCancellationRequested();
        List<PageMark> texts = [];
        long glyphs = 0;
        foreach (RecognizedLine line in lines ?? [])
        {
            guard.Tick();
            string text = PdfImportRun.Clean(line?.Text?.ReplaceLineEndings(" "))?.Trim() ?? string.Empty;
            glyphs += text.Length;
            if (guard.Check(mostGlyphs, glyphs) != LimitDecision.WithinLimit)
            {
                break;
            }

            if (text.Length > 0 && CreateMark(text, line!.Bounds, toPage) is { } mark)
            {
                texts.Add(mark);
            }
        }

        return texts;
    }

    // The import is synchronous. Where the thread has a synchronization context, the recognizer runs on the pool, so that one that returns to its context cannot wait for this thread.
    private IReadOnlyList<RecognizedLine>? Recognize(ReadOnlyMemory<byte> png, SizeF size)
    {
        CancellationToken ct = guard.CancellationToken;
        return SynchronizationContext.Current is null
            ? recognizer.RecognizeAsync(png, size, language, ct).AsTask().GetAwaiter().GetResult()
            : Task.Run(() => recognizer.RecognizeAsync(png, size, language, ct).AsTask(), ct).GetAwaiter().GetResult();
    }

    // The size of the font is the one with which the text is as wide as its box, as far as the height of the box allows that. The characters are moved so that they fill the box.
    private TextMark? CreateMark(string text, RectangleF bounds, in PdfMatrix toPage)
    {
        if (!(float.IsFinite(bounds.X) && float.IsFinite(bounds.Y) && float.IsFinite(bounds.Width) && float.IsFinite(bounds.Height) && bounds.Width > 0 && bounds.Height > 0))
        {
            return null;
        }

        PdfFont used = font();
        string[] elements = [.. GetElements(text)];
        double[] widths = [.. elements.Select(element => GetWidth(used, element))];
        double natural = widths.Sum();
        double height = Math.Max(0.1, used.Ascent - used.Descent);
        double size = Math.Clamp(bounds.Width / natural, LeastFill * bounds.Height / height, MostFill * bounds.Height / height);
        double stretch = bounds.Width / natural;

        // The baseline divides the box as it divides the font.
        double baseline = bounds.Y + (bounds.Height * Math.Clamp(used.Ascent / height, 0, 1));
        double x = bounds.X;
        ImmutableArray<TextGlyph>.Builder glyphs = ImmutableArray.CreateBuilder<TextGlyph>(elements.Length);
        for (int i = 0; i < elements.Length; i++)
        {
            double advance = widths[i] * stretch;
            PdfPoint origin = toPage.Transform(x, baseline);
            PdfPoint next = toPage.Transform(x + advance, baseline);
            glyphs.Add(new TextGlyph(0, 0, elements[i], origin, new PdfPoint(next.X - origin.X, next.Y - origin.Y), widths[i]));
            x += advance;
        }

        // The y-axis of text points up, that of the picture down.
        PdfMatrix em = new PdfMatrix(size, 0, 0, -size, 0, 0) * (toPage with { E = 0, F = 0 });
        var state = new GraphicsState { Text = PdfTextState.Default with { FontSize = size, RenderingMode = InvisibleMode } };
        return new TextMark(state, null, used, em, glyphs.DrainToImmutable());
    }

    private static IEnumerable<string> GetElements(string text)
    {
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            string element = elements.GetTextElement();
            yield return string.IsNullOrWhiteSpace(element) ? " " : element;
        }
    }

    private static double GetWidth(PdfFont font, string element)
    {
        char first = element[0];
        double width = first is >= ' ' and <= '~' ? font.GetGlyph(new PdfCode(first, 1)).Width : 0;
        return width > 0 ? width : first >= FirstWide ? WideWidth : NarrowWidth;
    }
}
