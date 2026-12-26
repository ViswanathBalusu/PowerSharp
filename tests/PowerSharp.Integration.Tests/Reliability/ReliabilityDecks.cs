// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using PowerSharp.Conversion;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Web;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Integration.Tests.Reliability;

/// <summary>The decks and the options of the reliability tests: the size classes of spec 35 section 3.3, and a font that is built here, so that no font of the computer is needed.</summary>
internal static class ReliabilityDecks
{
    private const string Family = "Reliability Sans";

    private static readonly ConcurrentDictionary<(SizeClass, DocumentFormat), Lazy<byte[]>> s_decks = new();

    private static readonly Lazy<FontOptions> s_fonts = new(static () => new FontOptions
    {
        Sources = new FontSources { MemoryFonts = [BuildFont()], IncludeSystemFonts = false },
        DefaultRegularFont = Family,
        DefaultEastAsianFont = Family,
        DefaultSymbolFont = Family,
    });

    /// <summary>Gets whether the long form of a test runs (the job reliability of the nightly workflow sets <c>POWERSHARP_RELIABILITY</c>).</summary>
    internal static bool IsNightly => string.Equals(Environment.GetEnvironmentVariable("POWERSHARP_RELIABILITY"), "1", StringComparison.Ordinal);

    /// <summary>Gets the fonts of the tests.</summary>
    internal static FontOptions Fonts => s_fonts.Value;

    /// <summary>Gets the file of a size class in a format; it is generated once in a process.</summary>
    internal static byte[] File(SizeClass size, DocumentFormat format = DocumentFormat.Pptx)
    {
        return s_decks.GetOrAdd((size, format), static key => new Lazy<byte[]>(() => CorpusGenerator.Generate(key.Item1, key.Item2))).Value;
    }

    /// <summary>Loads the deck of a size class.</summary>
    internal static Presentation Load(SizeClass size)
    {
        return Presentation.Load(File(size), new LoadOptions { Fonts = Fonts });
    }

    /// <summary>Gets options for the scene with the fonts of the tests and a clock that stands still.</summary>
    internal static RenderOptions Render()
    {
        return new RenderOptions { Fonts = Fonts, Time = new TestClock() };
    }

    /// <summary>Converts a deck. A format that writes pictures or pages beside its first file goes to a folder; the result has the names and the content of all files.</summary>
    internal static byte[] Convert(Presentation deck, ExportFormat format, ConvertOptions options, CancellationToken cancellationToken = default)
    {
        using var all = new MemoryStream();
        // The videos of the large deck are too big for a page that has everything in one file, which is what the converter makes of these formats also for a path.
        bool hasFilesBeside = IsNightly && format is ExportFormat.Html or ExportFormat.Html5;
        if (format is not (ExportFormat.Markdown or ExportFormat.Xaml) && !hasFilesBeside)
        {
            _ = Converter.Convert(deck, all, format, options, cancellationToken);
            return all.ToArray();
        }

        using var folder = new TestTempDirectory();
        if (!hasFilesBeside)
        {
            _ = Converter.Convert(deck, folder.GetPath("deck" + ExportFormats.GetDefaultExtension(format)), options with { Format = format }, cancellationToken);
        }
        else if (format == ExportFormat.Html)
        {
            _ = deck.SaveAsHtml(new DirectoryExportOutput(folder.Path), new HtmlExportOptions { Rendering = options.Rendering! }, cancellationToken);
        }
        else
        {
            _ = deck.SaveAsHtml5(new DirectoryExportOutput(folder.Path), new Html5ExportOptions { Rendering = options.Rendering! }, cancellationToken);
        }

        foreach (string file in Directory.EnumerateFiles(folder.Path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            all.Write(Encoding.UTF8.GetBytes(Path.GetRelativePath(folder.Path, file).Replace('\\', '/')));
            all.Write(System.IO.File.ReadAllBytes(file));
        }

        return all.ToArray();
    }

    // Squares of nine sizes for the letters.
    private static byte[] BuildFont()
    {
        var writer = new TrueTypeFontWriter { Family = Family, GlyphNames = [".notdef", .. Enumerable.Range(1, 9).Select(static glyph => "square" + glyph.ToString(CultureInfo.InvariantCulture))] };
        (int, int)[] map = [.. Enumerable.Range(0x20, 0x160).Concat(Enumerable.Range(0x2010, 0x17)).Select(static code => (code, 1 + (code % 9)))];
        return writer.Map(3, 10, map).Write();
    }
}
