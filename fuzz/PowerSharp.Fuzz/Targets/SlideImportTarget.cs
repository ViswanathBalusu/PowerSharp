// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The slide importer (S07.14, spec 07 section 6.7): <see cref="Importer"/>. The input is a presentation package, as for <see cref="PptxReaderTarget"/>. The target imports the slides twice into a new
/// presentation, with the target's master and with the source formatting, closes the source, saves the new presentation and loads the result. The oracle checks that each slide has its own ID and the shapes
/// of its source, and that the saved file holds the same slides.
/// </summary>
internal sealed class SlideImportTarget : IFuzzTarget
{
    // Two passes over a deck of many slides would only make the target slow.
    private const int MaxSlides = 8;

    /// <inheritdoc />
    public string Name => "slide-import";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Pptx;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => PptxSeedPackages.Templates;

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => PptxSeedPackages.Dictionary;

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var target = Presentation.Create(new CreateOptions { KeepSlides = false });
        using (var stream = new MemoryStream(input.ToArray(), writable: false))
        using (Presentation source = PptxPresentationLoader.Load(stream, DocumentFormat.Pptx, PptxReaderTarget.OptionsOf(scope), cancellationToken: scope.Cancellation))
        {
            Slide[] slides = [.. source.Slides.Take(MaxSlides)];
            foreach (ImportLayoutPolicy policy in (ImportLayoutPolicy[])[ImportLayoutPolicy.MatchDestination, ImportLayoutPolicy.KeepSourceFormatting])
            {
                int first = target.Slides.Count;
                _ = target.Importer.ImportSlides(source, slides, first, new CloneOptions { Layout = policy });
                Require(target.Slides.Count == first + slides.Length, "The importer added another number of slides.");
            }
        }

        var ids = new HashSet<uint>();
        foreach (Slide slide in target.Slides)
        {
            Require(ids.Add(slide.Id), "Two slides have one ID.");
        }

        using var saved = new MemoryStream();
        target.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using Presentation loaded = PptxPresentationLoader.Load(saved, DocumentFormat.Pptx, PptxReaderTarget.OptionsOf(scope), cancellationToken: scope.Cancellation);
        Require(loaded.Slides.Count == target.Slides.Count, "The saved file does not hold the imported slides.");

        var digest = new StringBuilder();
        for (int i = 0; i < loaded.Slides.Count; i++)
        {
            int shapes = loaded.Slides[i].Shapes.Descendants().Count();
            Require(shapes == target.Slides[i].Shapes.Descendants().Count(), "A saved slide does not hold the imported shapes.");
            _ = digest.Append(CultureInfo.InvariantCulture, $"{loaded.Slides[i].Id}|{shapes}|{loaded.Slides[i].Layout?.Name}\n");
        }

        return new FuzzRunResult(loaded.Slides.Count, TextInput.Ok, ZipFuzz.HashOf(digest.ToString()));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
