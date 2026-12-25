// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Formats.Pptx;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Save;

/// <summary>T35.04.02: <c>ForceRewrite</c> saves, verbatim saves and load, ten text edits and save (NFR-NFR-005, 006, 007).</summary>
internal static class PptxSaveBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        foreach (SizeClass size in Enum.GetValues<SizeClass>())
        {
            var deck = Input.Deck(size);
            string[] rewrite = size is SizeClass.S or SizeClass.M or SizeClass.L ? ["NFR-NFR-005"] : [];
            yield return Save(deck, "save.pptx.rewrite." + size, forceRewrite: true, rewrite);
            yield return Save(deck, "save.pptx.unchanged." + size, forceRewrite: false, size == SizeClass.M ? ["NFR-NFR-006"] : []);
            yield return new Case<Target>(
                () => deck.Describe("scenario.pptx.loadeditsave." + size, "save", size == SizeClass.M ? ["NFR-NFR-007"] : []),
                () => new Target(null, new MemoryStream()),
                state => LoadEditSave(deck.Bytes, state.Stream),
                before: static state => state.Stream.SetLength(0));
        }
    }

    public static void LoadEditSave(byte[] deck, Stream target)
    {
        using var presentation = Presentation.Load(deck, new LoadOptions { Format = DocumentFormat.Pptx });
        int edits = 0;
        foreach (AutoShape shape in presentation.Slides.SelectMany(slide => slide.Shapes.Shapes).OfType<AutoShape>())
        {
            if (shape.TextBody is { } body && body.Paragraphs.Count > 0 && body.Paragraphs[0].Text.Length > 0)
            {
                body.SetText("edited for the benchmark");
                if (++edits == 10)
                {
                    break;
                }
            }
        }

        if (edits == 0)
        {
            throw new InvalidOperationException("The deck has no text to edit.");
        }

        presentation.Save(target, DocumentFormat.Pptx);
    }

    private static Case<Target> Save(Input deck, string id, bool forceRewrite, string[] budgets)
    {
        var options = new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = forceRewrite } };
        return new Case<Target>(
            () => deck.Describe(id, "save", budgets),
            () => new Target(Presentation.Load(deck.Bytes), new MemoryStream()),
            state => state.Presentation!.Save(state.Stream, DocumentFormat.Pptx, options),
            before: static state => state.Stream.SetLength(0));
    }

    private sealed record Target(Presentation? Presentation, MemoryStream Stream) : IDisposable
    {
        public void Dispose()
        {
            Presentation?.Dispose();
            Stream.Dispose();
        }
    }
}
