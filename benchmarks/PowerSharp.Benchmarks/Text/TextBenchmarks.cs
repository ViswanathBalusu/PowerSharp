// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Rendering;
using PowerSharp.CorpusGen;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Benchmarks.Text;

/// <summary>
/// T35.05.04: opening fonts, outlines, shaping, line breaking, bidirectional analysis, layout, autofit, subsetting, fallback and the hit rate of the outline cache
/// (NFR-NFR-050 to NFR-NFR-056).
/// </summary>
/// <remarks>
/// <para>
/// The fonts are those of the test font set, which has to be in <c>corpus/.cache</c> (eng/fonts/install-test-fonts.sh); only the benchmarks <c>unicode.*</c> need none,
/// and <c>font.cache.outline.M</c> renders with the fonts of the computer.
/// </para>
/// <list type="bullet">
/// <item><description>Opening (050): under 3 ms. The set has no font of 1 MB: one of 0.4 MB and one of 16 MB stand for it. 1,000 warm outlines: under 2 ms.</description></item>
/// <item><description>Shaping (051): at least 100,000 glyphs, whose exact number is a figure of the result: under 33.3 ms for each 100,000 in Latin, 100 ms in Arabic and 125 ms in Devanagari.</description></item>
/// <item><description>Unicode (052): 1 MB (1,000,000 bytes) of UTF-16 text: under 20 ms for the line breaks and 33.3 ms for the bidirectional levels.</description></item>
/// <item><description>Layout (053): under 0.15 ms for the paragraph and 2 ms for the autofit.</description></item>
/// <item><description>Subsets (054): under 40 ms for 500 Han characters and 2 ms for 100 Latin ones.</description></item>
/// <item><description>Fallback (055): 1,000 warm lookups, under 5 ms.</description></item>
/// <item><description>Hit rate (056): the figure <c>outlineHitsPercent</c>, at least 95, of a second pass over the deck.</description></item>
/// </list>
/// </remarks>
internal static class TextBenchmarks
{
    private const string Category = "text";
    private const int Glyphs = 100_000;
    private const int TextBytes = 1_000_000;
    private const int FirstHan = 0x4E00;
    private const string Sentence = "Revenue grew in every region this quarter, and the outlook for next year is stable. ";

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("font.open.latin", Category, static () => TestFontFiles.Get("Noto Sans").ReadAllBytes(), static font => _ = FontBenchmarks.Open(font), "NFR-NFR-050");
        yield return Micro.Of("font.open.cjk", Category, static () => TestFontFiles.Get("Noto Sans CJK SC").ReadAllBytes(), static font => _ = FontBenchmarks.Open(font), "NFR-NFR-050");
        yield return Micro.Of("font.outline.warm.x1000", Category, static () => new Outlines(), static state => state.Read(), "NFR-NFR-050");

        yield return new Shaping("latin", "Noto Sans", ShapingBenchmarks.LatinText, UnicodeScript.Latin, TextDirection.LeftToRight);
        yield return new Shaping("arabic", "Noto Sans Arabic", ShapingBenchmarks.ArabicText, UnicodeScript.Arabic, TextDirection.RightToLeft);
        yield return new Shaping("devanagari", "Noto Sans Devanagari", ShapingBenchmarks.DevanagariText, UnicodeScript.Devanagari, TextDirection.LeftToRight);

        yield return Micro.Of("unicode.linebreak.1MB", Category, static () => Repeat(Sentence), static text => BreakLines(text), "NFR-NFR-052");
        yield return Micro.Of("unicode.bidi.1MB", Category, static () => Repeat(Sentence + ShapingBenchmarks.ArabicText + " (12.5%) "), static text => _ = BidiParagraph.Create(text, BidiDirection.Auto), "NFR-NFR-052");

        yield return Micro.Of("font.layout.paragraph.100words", Category, static () => new Body(18, 100, 1, 400, LayoutAutofit.None), static body => _ = body.LayOut(), "NFR-NFR-053");
        yield return Micro.Of("font.layout.autofit.300words", Category, CreateAutofit, static body => _ = body.LayOut(), "NFR-NFR-053");

        yield return Micro.Of("font.subset.cjk.500", Category, static () => new Subset("Noto Sans CJK SC", Enumerable.Range(FirstHan, 500)), static subset => subset.Take(), "NFR-NFR-054");
        yield return Micro.Of("font.subset.latin.100", Category, static () => new Subset("Noto Sans", Enumerable.Range(0x21, 94).Concat(Enumerable.Range(0xC0, 6))), static subset => subset.Take(), "NFR-NFR-054");
        yield return Micro.Of("font.fallback.warm.x1000", Category, static () => FindFallbacks(TestFonts.Provider), "NFR-NFR-055");
        yield return new OutlineCacheHits();
    }

    private static Body CreateAutofit()
    {
        var body = new Body(28, 300, 6, 360, new LayoutAutofit(LayoutAutofitKind.Normal, IsStale: true));
        return body.LayOut().Autofit is { FontScale: < 1 } ? body : throw new InvalidOperationException("The text of the benchmark has to overflow, so that autofit searches a scale.");
    }

    // One paragraph for each sentence would measure the start of a paragraph; decks have short ones, so that a line feed ends each thousand characters.
    private static string Repeat(string sentence)
    {
        int length = TextBytes / sizeof(char);
        var text = new StringBuilder(length + sentence.Length);
        for (int line = 0; text.Length < length;)
        {
            _ = text.Append(sentence);
            if (text.Length - line > 1_000)
            {
                _ = text.Append('\n');
                line = text.Length;
            }
        }

        return text.ToString(0, length);
    }

    private static void BreakLines(string text)
    {
        int breaks = 0;
        foreach (int unused in new LineBreakEnumerator(text))
        {
            breaks++;
        }

        if (breaks == 0)
        {
            throw new InvalidOperationException("The text of the benchmark has no place to break.");
        }
    }

    private static void FindFallbacks(IFontProvider fonts)
    {
        string[] clusters = ["\u0645", "\u0915", "\u6F22", "\u0E01"];
        for (int i = 0; i < Micro.Batch; i++)
        {
            if (fonts.FindFallback(new FallbackRequest(clusters[i % clusters.Length])) is null)
            {
                throw new InvalidOperationException("No font of the test set has a character of the benchmark.");
            }
        }
    }

    /// <summary>Letters of a face that a provider opened, which has the outline cache.</summary>
    private sealed class Outlines
    {
        private readonly FontFace _face;
        private readonly ushort[] _glyphs;

        public Outlines()
        {
            _face = TestFonts.Provider.Resolve(new FontRequest("Noto Sans")).Face!;
            _glyphs = [.. Enumerable.Range('A', 26).Concat(Enumerable.Range('a', 26)).Select(letter => _face.TryGetGlyph(letter, out ushort glyph) ? glyph : throw new InvalidOperationException("The font lacks a letter."))];
        }

        public void Read()
        {
            bool complete = true;
            for (int i = 0; i < Micro.Batch; i++)
            {
                complete &= !_face.GetOutline(_glyphs[i % _glyphs.Length]).IsEmpty;
            }

            if (!complete)
            {
                throw new InvalidOperationException("A letter has no outline.");
            }
        }
    }

    /// <summary>Text of one size in paragraphs of equal length.</summary>
    private sealed class Body
    {
        private readonly IFontProvider _fonts = TestFonts.Provider;
        private readonly TextLayoutInput _input;

        public Body(float size, int words, int paragraphs, float height, LayoutAutofit autofit)
        {
            string[] source = Sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string text = string.Join(' ', Enumerable.Range(0, words / paragraphs).Select(i => source[i % source.Length]));
            var slot = new FontSlotRequest("Noto Sans");
            var style = new LayoutRunStyle { Fonts = new FontSlotRequests(slot, slot, slot), SizePt = size, Language = "en-US" };
            _input = new TextLayoutInput
            {
                TextRectangle = new SizeF(600, height),
                Box = new TextBoxSettings { Autofit = autofit },
                Paragraphs = [.. Enumerable.Range(0, paragraphs).Select(i => new LayoutParagraph(new LayoutParagraphStyle(), [new LayoutInline.Text(text, style, 0, text.Length)], style, null, i))],
            };
        }

        public TextLayout LayOut()
        {
            return TextLayoutEngine.Layout(_input, _fonts);
        }
    }

    private sealed class Subset(string family, IEnumerable<int> characters)
    {
        private readonly FontFace _face = FontBenchmarks.Open(TestFontFiles.Get(family).ReadAllBytes());
        private readonly HashSet<int> _characters = [.. characters];

        public void Take()
        {
            _ = FontSubsetter.Subset(_face, new SubsetRequest(_characters));
        }
    }

    /// <summary>Shapes a sentence without a cache as often as <see cref="Glyphs"/> glyphs need.</summary>
    private sealed class Shaping(string name, string family, string text, UnicodeScript script, TextDirection direction) : IBenchmark
    {
        private ShapingRequest _request;
        private int _rounds;
        private int _glyphs;

        public BenchmarkDescriptor Descriptor => Micro.Describe("font.shape." + name + ".100000", Category, "NFR-NFR-051");

        public void Setup(int degreeOfParallelism)
        {
            _request = new ShapingRequest(FontBenchmarks.Open(TestFontFiles.Get(family).ReadAllBytes()), 18, direction, ScriptTag.FromScript(script), LanguageSystemTag.Default, false);
            _glyphs = TextShaper.Shared.Shape(text, 0, text.Length, _request).GlyphCount;
            _rounds = (Glyphs + _glyphs - 1) / _glyphs;
        }

        public void Run(int worker)
        {
            for (int i = 0; i < _rounds; i++)
            {
                ShapingBenchmarks.Shape(text, _request);
            }
        }

        public IReadOnlyDictionary<string, double> Measure()
        {
            return new Dictionary<string, double>(StringComparer.Ordinal) { ["glyphs"] = (double)_glyphs * _rounds };
        }
    }

    /// <summary>Renders every slide of the M deck as a thumbnail and counts how often the outline cache has the glyph.</summary>
    private sealed class OutlineCacheHits : IBenchmark
    {
        private readonly Input _deck = Input.Deck(SizeClass.M);
        private readonly RasterOptions _options = RenderBenchmarks.Options(320, 180, RasterBackendKind.Managed);
        private Presentation? _presentation;

        public BenchmarkDescriptor Descriptor => _deck.Describe("font.cache.outline.M", Category, "NFR-NFR-056");

        public void Setup(int degreeOfParallelism)
        {
            _presentation = Presentation.Load(_deck.Bytes);
            RenderAll();
        }

        public void Run(int worker)
        {
            RenderAll();
        }

        public IReadOnlyDictionary<string, double> Measure()
        {
            long hits = 0;
            long misses = 0;
            using var listener = new MeterListener
            {
                InstrumentPublished = static (instrument, published) =>
                {
                    if (instrument.Meter.Name == PowerSharpTelemetry.SourceName && instrument.Name is PowerSharpTelemetry.InstrumentNames.CacheHits or PowerSharpTelemetry.InstrumentNames.CacheMisses)
                    {
                        published.EnableMeasurementEvents(instrument);
                    }
                },
            };
            listener.SetMeasurementEventCallback<long>((instrument, count, tags, _) =>
            {
                foreach (KeyValuePair<string, object?> tag in tags)
                {
                    if (tag.Key == PowerSharpTelemetry.TagNames.CacheName && tag.Value is "outline")
                    {
                        _ = Interlocked.Add(ref instrument.Name == PowerSharpTelemetry.InstrumentNames.CacheHits ? ref hits : ref misses, count);
                    }
                }
            });
            listener.Start();
            RenderAll();
            long all = Interlocked.Read(ref hits) + Interlocked.Read(ref misses);
            var figures = new Dictionary<string, double>(StringComparer.Ordinal) { ["outlineLookups"] = all };
            if (all > 0)
            {
                figures["outlineHitsPercent"] = 100.0 * Interlocked.Read(ref hits) / all;
            }

            return figures;
        }

        public void Teardown()
        {
            _presentation?.Dispose();
            _presentation = null;
        }

        private void RenderAll()
        {
            foreach (Slide slide in _presentation!.Slides)
            {
                using RenderedImage image = slide.RenderToImage(_options);
            }
        }
    }
}
