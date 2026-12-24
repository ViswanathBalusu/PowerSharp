// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Resources;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>PSL3503: a deck that is large for sharing (spec 35 FR-NFR-302, T35.18.03). The size is estimated, nothing is saved.</summary>
internal sealed class DeckSizeRule : ILintRule
{
    private const double Megabyte = 1_000_000;

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3503",
        LintRuleTarget.Deck,
        [
            new LintThreshold("maxFileMegabytes", 200, 0, 1e6, "The largest file that is not reported, in megabytes of 1,000,000 bytes."),
            new LintThreshold("maxMediaMegabytes", 100, 0, 1e6, "The most embedded audio and video that is not reported, in megabytes of 1,000,000 bytes."),
        ]);

    public void Check(LintContext context)
    {
        var size = DeckSizeEstimate.Of(context.Presentation);
        double file = size.FileBytes / Megabyte;
        double media = size.MediaBytes / Megabyte;
        if (file > context.GetThreshold("maxFileMegabytes") || media > context.GetThreshold("maxMediaMegabytes"))
        {
            context.Report(
                ElementRef.Deck,
                "The file has about {fileMegabytes} MB, of which {mediaMegabytes} MB are audio and video and {imageMegabytes} MB are images.",
                [
                    new LintValue("fileMegabytes", Math.Round(file, 1)),
                    new LintValue("mediaMegabytes", Math.Round(media, 1)),
                    new LintValue("imageMegabytes", Math.Round(size.ImageBytes / Megabyte, 1)),
                ]);
        }
    }
}

/// <summary>The estimated size of a deck as a PPTX file, from the sizes of its parts and blobs.</summary>
/// <param name="FileBytes">The whole file.</param>
/// <param name="MediaBytes">The embedded audio and video.</param>
/// <param name="ImageBytes">The images that are used.</param>
/// <remarks>
/// Images, media, fonts and embedded objects are stored as they are or hardly get smaller, so they count with their size. The XML of a loaded deck is what its
/// file has besides them, corrected for the slides that were added and removed since. A deck without a PPTX file has its XML estimated from its content. The
/// estimate is within a few percent when the deck has a size worth a warning; that of a small deck without a file is rough.
/// </remarks>
internal readonly record struct DeckSizeEstimate(long FileBytes, long MediaBytes, long ImageBytes)
{
    // Measured on decks that the library wrote: the compressed size of what every new deck has, and of the XML of one slide, shape, paragraph and chart.
    private const long BaseBytes = 21_000;
    private const long SlideBytes = 860;
    private const long ShapeBytes = 70;
    private const long ParagraphBytes = 40;
    private const long ChartBytes = 6_600;

    // The XML of slides gets two to ten times smaller, that of slides with text about four times.
    private const long XmlRatio = 4;

    internal static DeckSizeEstimate Of(Presentation presentation)
    {
        long images = presentation.ImagesOrNull?.SumUsedBytes() ?? 0;
        long media = presentation.SumMediaBytes();
        long fonts = 0;
        foreach (EmbeddedFont font in presentation.EmbeddedFontList)
        {
            fonts += new[] { font.Regular, font.Bold, font.Italic, font.BoldItalic }.Sum(static face => face?.Length ?? 0);
        }

        long total = images + media + fonts;
        if (presentation.SourcePackage is not { } source)
        {
            total += BaseBytes + presentation.Slides.Sum(slide => XmlOf(presentation, slide));
            return new DeckSizeEstimate(total, media, images);
        }

        long binary = source.Package.Parts.Where(static part => IsBinary(part.ContentType)).Sum(static part => part.Length ?? 0);
        long xml = Math.Max(source.Document.Length - binary, BaseBytes / 2);
        var kept = new HashSet<SlideBase>(presentation.Slides, ReferenceEqualityComparer.Instance);
        foreach (SlideBase page in source.Pages.Keys)
        {
            if (page is Slide && !kept.Remove(page))
            {
                xml -= (source.Package.GetPart(source.Pages[page].Part.Name)?.Length ?? 0) / XmlRatio;
            }
        }

        // What is left was added after the load.
        xml += kept.OfType<Slide>().Sum(slide => XmlOf(presentation, slide));
        return new DeckSizeEstimate(total + Math.Max(xml, 0), media, images);
    }

    private static bool IsBinary(string contentType)
    {
        return contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || contentType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)
            || contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase)
            || contentType.StartsWith("application/x-font", StringComparison.OrdinalIgnoreCase)
            || contentType.StartsWith("application/vnd.openxmlformats-officedocument.obfuscatedFont", StringComparison.OrdinalIgnoreCase);
    }

    private static long XmlOf(Presentation presentation, Slide slide)
    {
        long bytes = SlideBytes;
        foreach (Shape shape in ShapeCollection.ListSubtrees([.. slide.Shapes.Shapes]))
        {
            bytes += ShapeBytes;
            if (shape is ChartFrame)
            {
                bytes += ChartBytes;
            }
            else if (shape is OleObjectFrame { Source: EmbeddedOle { Data: { } data } })
            {
                bytes += presentation.Blobs.Get(data.Data).Length;
            }

            foreach (TextBody body in ContentRules.Bodies(shape))
            {
                // Text gets about three times smaller.
                foreach (Paragraph paragraph in body.Paragraphs)
                {
                    long characters = paragraph.Items.OfType<Run>().Sum(static run => (long)run.Text.Length);
                    bytes += characters == 0 ? 0 : ParagraphBytes + (characters / 3);
                }
            }
        }

        return bytes;
    }
}
