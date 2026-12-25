// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Benchmarks.Pptx;

/// <summary>
/// What the PPTX benchmarks of chapter 21 share (T21.19.01, T21.19.02, NFR-PPTX-001, NFR-PPTX-002): the generated 100-slide text-heavy deck of the
/// budgets and the median timing loop.
/// </summary>
/// <remarks>
/// The deck is built from the minimal presentation of the test utilities (<see cref="MinimalPptx"/>, literal ECMA-376 XML, never a PowerSharp writer),
/// extended to <see cref="SlideCount"/> slides that each hold a title and a body of <see cref="ParagraphsPerSlide"/> paragraphs of generated words.
/// The words come from a fixed generator, so every run measures the same bytes. The parts are Deflate-compressed, as PowerPoint writes them, and the
/// package has no media (NFR-PPTX-001: "2 MB without media").
/// </remarks>
internal static class PptxBenchmarkSupport
{
    /// <summary>The number of slides of the benchmark deck (NFR-PPTX-001).</summary>
    internal const int SlideCount = 100;

    /// <summary>The number of body paragraphs on each slide.</summary>
    internal const int ParagraphsPerSlide = 210;

    private const int WordsPerParagraph = 28;

    private const string SlideNamespaces =
        "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";

    private const string RelationshipBase = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static readonly string[] s_syllables =
    [
        "ba", "be", "bi", "bo", "ca", "ce", "co", "da", "de", "di", "do", "fa", "fe", "fi", "ga", "ge", "go", "ha", "he", "ho", "ka", "ke", "ki", "la",
        "le", "li", "lo", "ma", "me", "mi", "mo", "na", "ne", "ni", "no", "pa", "pe", "pi", "po", "ra", "re", "ri", "ro", "sa", "se", "si", "so", "ta",
        "te", "ti", "to", "va", "ve", "vi", "wa", "we", "za", "ze",
    ];

    /// <summary>Builds the benchmark deck: <see cref="SlideCount"/> text-heavy slides, Deflate-compressed, Transitional.</summary>
    /// <param name="slideCount">The number of slides.</param>
    /// <param name="paragraphsPerSlide">The number of body paragraphs on each slide.</param>
    /// <returns>The bytes of the PPTX package.</returns>
    internal static byte[] CreateTextHeavyDeck(int slideCount = SlideCount, int paragraphsPerSlide = ParagraphsPerSlide)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        builder.ConfigureEntry = static entry => entry.Method = ZipEntrySpec.MethodDeflate;

        // The first slide of the minimal deck is replaced and 99 more are added; slide parts are named slide<n>.xml and listed in presentation.xml.
        OpcPart presentation = builder.Parts[0];
        var slideIds = new StringBuilder();
        var rng = new WordGenerator(0x5EEDu);
        for (int n = 1; n <= slideCount; n++)
        {
            string slideXml = BuildSlideXml(n, paragraphsPerSlide, rng);
            string partName = string.Create(CultureInfo.InvariantCulture, $"/ppt/slides/slide{n}.xml");
            if (n == 1)
            {
                int index = IndexOfPart(builder, MinimalPptx.SlidePartName);
                OpcPart replacement = new(partName, builder.Parts[index].ContentType, slideXml);
                replacement.AddRelationship(RelationshipBase + "/slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
                builder.Parts[index] = replacement;
            }
            else
            {
                OpcPart slide = new(partName, "application/vnd.openxmlformats-officedocument.presentationml.slide+xml", slideXml);
                slide.AddRelationship(RelationshipBase + "/slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
                builder.AddPart(slide);
                presentation.AddRelationship(
                    RelationshipBase + "/slide",
                    string.Create(CultureInfo.InvariantCulture, $"slides/slide{n}.xml"),
                    id: string.Create(CultureInfo.InvariantCulture, $"rId{100 + n}"));
            }

            string relationshipId = n == 1 ? "rId2" : string.Create(CultureInfo.InvariantCulture, $"rId{100 + n}");
            slideIds.Append(string.Create(CultureInfo.InvariantCulture, $"<p:sldId id=\"{255 + n}\" r:id=\"{relationshipId}\"/>"));
        }

        string presentationXml = MinimalPptx.GetPartXml(MinimalPptxVariant.Transitional, MinimalPptx.PresentationPartName);
        int start = presentationXml.IndexOf("<p:sldIdLst>", StringComparison.Ordinal);
        int end = presentationXml.IndexOf("</p:sldIdLst>", StringComparison.Ordinal) + "</p:sldIdLst>".Length;
        string updated = string.Concat(presentationXml[..start], "<p:sldIdLst>", slideIds.ToString(), "</p:sldIdLst>", presentationXml[end..]);
        OpcPart rewritten = new(MinimalPptx.PresentationPartName, presentation.ContentType, updated);
        foreach (OpcRelationship relationship in presentation.Relationships)
        {
            rewritten.Relationships.Add(relationship);
        }

        builder.Parts[0] = rewritten;
        return builder.Build();
    }

    /// <summary>Returns the median of <paramref name="values"/>; the array is sorted in place.</summary>
    /// <param name="values">The measurements; at least one.</param>
    /// <returns>The middle value, or the mean of the two middle ones.</returns>
    internal static double Median(double[] values)
    {
        Array.Sort(values);
        int middle = values.Length / 2;
        return (values.Length % 2 == 1) ? values[middle] : (values[middle - 1] + values[middle]) / 2.0;
    }

    /// <summary>Returns the median of <paramref name="values"/>; the array is sorted in place.</summary>
    /// <param name="values">The measurements; at least one.</param>
    /// <returns>The middle value, or the mean of the two middle ones.</returns>
    internal static long Median(long[] values)
    {
        Array.Sort(values);
        int middle = values.Length / 2;
        return (values.Length % 2 == 1) ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }

    /// <summary>Runs <paramref name="action"/> <paramref name="warmup"/> times unmeasured, then <paramref name="iterations"/> times, and gives the median time and allocation.</summary>
    /// <param name="action">The operation to measure; it receives the zero-based index of the run, counting the warm-up runs.</param>
    /// <param name="warmup">The runs that are not measured.</param>
    /// <param name="iterations">The measured runs, at least 1.</param>
    /// <returns>The median time in milliseconds and the median number of bytes allocated by all threads in one run.</returns>
    internal static (double Milliseconds, long AllocatedBytes) Time(Action<int> action, int warmup, int iterations)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        for (int i = 0; i < warmup; i++)
        {
            action(i);
        }

        double[] times = new double[iterations];
        long[] allocations = new long[iterations];
        for (int i = 0; i < iterations; i++)
        {
            long allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
            long start = Stopwatch.GetTimestamp();
            action(warmup + i);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            allocations[i] = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;
        }

        return (Median(times), Median(allocations));
    }

    private static int IndexOfPart(OpcBuilder builder, string partName)
    {
        for (int i = 0; i < builder.Parts.Count; i++)
        {
            if (string.Equals(builder.Parts[i].PartName, partName, StringComparison.Ordinal))
            {
                return i;
            }
        }

        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The minimal deck has no part {partName}."));
    }

    private static string BuildSlideXml(int number, int paragraphs, WordGenerator rng)
    {
        var xml = new StringBuilder(paragraphs * 400);
        xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:sld ").Append(SlideNamespaces).Append("><p:cSld><p:spTree>");
        xml.Append("<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>");
        xml.Append("<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>");
        xml.Append("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title 1\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr><p:spPr/>");
        xml.Append("<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Slide ").Append(number.ToString(CultureInfo.InvariantCulture)).Append("</a:t></a:r></a:p></p:txBody></p:sp>");
        xml.Append("<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Content Placeholder 2\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"body\" idx=\"1\"/></p:nvPr></p:nvSpPr><p:spPr/>");
        xml.Append("<p:txBody><a:bodyPr/><a:lstStyle/>");
        for (int p = 0; p < paragraphs; p++)
        {
            xml.Append("<a:p><a:pPr lvl=\"").Append((p % 3).ToString(CultureInfo.InvariantCulture)).Append("\"/>");
            for (int run = 0; run < 2; run++)
            {
                xml.Append("<a:r><a:rPr lang=\"en-US\" dirty=\"0\"").Append(run == 1 ? " b=\"1\"" : string.Empty).Append("/><a:t>");
                rng.AppendWords(xml, WordsPerParagraph / 2);
                xml.Append("</a:t></a:r>");
            }

            xml.Append("</a:p>");
        }

        xml.Append("</p:txBody></p:sp></p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>");
        return xml.ToString();
    }

    // A xorshift generator, so that the words do not depend on the runtime's System.Random.
    private sealed class WordGenerator
    {
        private ulong _state;

        internal WordGenerator(uint seed)
        {
            _state = 0x9E3779B97F4A7C15UL ^ seed;
        }

        internal void AppendWords(StringBuilder target, int count)
        {
            for (int w = 0; w < count; w++)
            {
                if (w > 0)
                {
                    target.Append(' ');
                }

                int syllables = 1 + (int)(Next() % 4UL);
                for (int s = 0; s < syllables; s++)
                {
                    target.Append(s_syllables[(int)(Next() % (ulong)s_syllables.Length)]);
                }
            }

            target.Append(' ');
        }

        private ulong Next()
        {
            _state ^= _state << 13;
            _state ^= _state >> 7;
            _state ^= _state << 17;
            return _state;
        }
    }
}
