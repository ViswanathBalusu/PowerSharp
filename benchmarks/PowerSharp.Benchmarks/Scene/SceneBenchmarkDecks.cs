// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.CorpusGen;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Scene;

/// <summary>A deck of the scene benchmarks.</summary>
/// <param name="Id">The ID of the input in the results.</param>
/// <param name="Slides">The number of slides.</param>
/// <param name="ContentHash">The hash of <see cref="SceneBenchmarkDecks.Hash"/>. It changes with the generator and with what the library writes; both start a new baseline (FR-NFR-052).</param>
/// <param name="Create">Builds the deck, which the caller disposes.</param>
internal sealed record SceneBenchmarkDeck(string Id, int Slides, string ContentHash, Func<Presentation> Create);

/// <summary>T24.27.01: the decks that the scene benchmarks of spec 24 section 8 build, the same on every run.</summary>
internal static class SceneBenchmarkDecks
{
    /// <summary>The number of glyphs of the warped text.</summary>
    public const int WarpedGlyphs = 100;

    /// <summary>The number of glyphs in the notes of each slide of the deck with notes, about one page.</summary>
    public const int NotesGlyphs = 1500;

    /// <summary>One typical slide of spec 35 section 3.1: 40 shapes, two images and 500 glyphs.</summary>
    public static SceneBenchmarkDeck Typical { get; } = new(
        "scene/typical-1.pptx", 1, "c84779600a14d4a26a710081248e84215ce969535efd2fb4ac7d3039be63edbb", static () => CorpusGenerator.Create(SizeClass.XS));

    /// <summary>100 slides with one master and three layouts: opening slides, text, and typical slides with pictures, tables, charts and diagrams.</summary>
    public static SceneBenchmarkDeck Hundred { get; } = new(
        "scene/hundred-1.pptx", 100, "5e83bec8e6330a8aba221572ea4acd808624f297580573726a2271da1a60a94d", static () => Mixed(100, SlideLayoutType.Title, SlideLayoutType.SingleObject, SlideLayoutType.TitleOnly));

    /// <summary>50 slides of one layout, whose master and layout content is built once (NFR-SCN-004).</summary>
    public static SceneBenchmarkDeck SingleLayout { get; } = new(
        "scene/single-layout-1.pptx", 50, "500512032a4045d598d155543988360416ef8d4c5aa5c0bafcdeba6ff0d7ae06", static () => Mixed(50, SlideLayoutType.SingleObject));

    /// <summary>20 text slides with a page of notes each (NFR-SCN-003).</summary>
    public static SceneBenchmarkDeck Notes { get; } = new("scene/notes-1.pptx", 20, "a4cd329dbbb4daf879dea5a57be7855da6de64ed947e06eaa886124d972aa856", CreateNotes);

    /// <summary>One slide with 100 glyphs on an arch (NFR-SCN-007).</summary>
    public static SceneBenchmarkDeck Warped { get; } = new("scene/warped-1.pptx", 1, "c56acb975072321ab76c46d73a5207bd2013bb96ddbb1b5d77a32e079a341e1d", CreateWarped);

    public static IReadOnlyList<SceneBenchmarkDeck> All { get; } = [Typical, Hundred, SingleLayout, Notes, Warped];

    /// <summary>Gets the SHA-256 of the names and the unpacked content of the parts of a deck that is saved as PPTX, which does not depend on the deflater of the platform.</summary>
    public static string Hash(Presentation presentation)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, CorpusGenerator.Save(presentation, DocumentFormat.Pptx));
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    // The workbook of a chart is a package in the package.
    private static void Append(IncrementalHash hash, byte[] data)
    {
        if (!data.AsSpan().StartsWith("PK\u0003\u0004"u8))
        {
            hash.AppendData(data);
            return;
        }

        using var package = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in package.Entries)
        {
            using Stream stream = entry.Open();
            using var content = new MemoryStream();
            stream.CopyTo(content);
            hash.AppendData(Encoding.UTF8.GetBytes(entry.FullName));
            Append(hash, content.ToArray());
        }
    }

    // The layouts take turns. What is on a slide goes with its number, so that neighbours differ.
    private static Presentation Mixed(int slides, params SlideLayoutType[] types)
    {
        Presentation presentation = CorpusGenerator.CreateEmpty(1);
        var random = new CorpusRandom(1);
        SlideLayout[] layouts = [.. types.Select(type => presentation.Layouts.First(layout => layout.LayoutType == type))];
        ImageReference[] pictures = [.. Enumerable.Range(0, 4).Select(_ => presentation.Images.Add(CorpusGenerator.Jpeg(random.NextUInt64(), 640, 480, 40)).Reference)];
        for (int i = 0; i < slides; i++)
        {
            Slide slide = presentation.Slides.Add(layouts[i % layouts.Length]);
            if (i % 4 != 3)
            {
                FillText(slide, random);
                continue;
            }

            var content = new SlideContent(Table: i % 8 == 3, Chart: i % 8 == 7) { SmartArt = i % 20 == 19 };
            TypicalSlide.Fill(slide, random, [pictures[i / 4 % pictures.Length], pictures[((i / 4) + 1) % pictures.Length]], content);
        }

        _ = presentation.Masters[0].Layouts.RemoveUnused();
        return presentation;
    }

    private static Presentation CreateNotes()
    {
        Presentation presentation = CorpusGenerator.CreateEmpty(1);
        var random = new CorpusRandom(1);
        SlideLayout layout = presentation.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.SingleObject);
        for (int i = 0; i < 20; i++)
        {
            Slide slide = presentation.Slides.Add(layout);
            FillText(slide, random);
            slide.EnsureNotes().Text = string.Join('\n', Enumerable.Range(0, 10).Select(_ => random.Words(NotesGlyphs / 10)));
        }

        return presentation;
    }

    private static Presentation CreateWarped()
    {
        Presentation presentation = CorpusGenerator.CreateEmpty(1);
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        AutoShape box = slide.Shapes.Shapes.AddTextBox(TypicalSlide.Box(60, 60, 840, 420), new CorpusRandom(1).Words(WarpedGlyphs));
        box.TextBody!.Properties.Warp = new TextWarp(TextWarpPreset.ArchUp);
        return presentation;
    }

    // A title, and five lines in the body when the layout has one.
    private static void FillText(Slide slide, CorpusRandom random)
    {
        foreach (AutoShape shape in slide.Shapes.Shapes.OfType<AutoShape>())
        {
            int lines = shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle ? 1 : 5;
            shape.EnsureTextBody().SetText(string.Join('\n', Enumerable.Range(0, lines).Select(_ => random.Words(30))));
        }
    }
}
