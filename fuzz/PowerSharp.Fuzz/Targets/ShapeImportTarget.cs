// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The cross-presentation shape importer (T09.08.07, FR-SHP-254): <see cref="ShapeImporter"/>. The input is a presentation package, as for <see cref="PptxReaderTarget"/>. The target imports every
/// shape of its slides into a new presentation, closes the source, saves the new presentation and loads the result. The oracle checks that each clone has an ID that is unique on its slide, that the save
/// needs nothing of the closed source, and that the saved file holds as many shapes on its slide as were imported.
/// </summary>
internal sealed class ShapeImportTarget : IFuzzTarget
{
    /// <inheritdoc />
    public string Name => "shape-import";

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
        using var target = Presentation.Create();
        Slide slide = target.Slides.Add(target.Masters[0].Layouts[0]);
        ShapeCollection shapes = slide.Shapes.Shapes;
        int before = shapes.Count;
        int imported = 0;
        int refused = 0;
        using (var stream = new MemoryStream(input.ToArray(), writable: false))
        using (Presentation source = PptxPresentationLoader.Load(stream, DocumentFormat.Pptx, PptxReaderTarget.OptionsOf(scope), cancellationToken: scope.Cancellation))
        {
            foreach (Slide page in source.Slides)
            {
                foreach (Shape shape in page.Shapes.Shapes)
                {
                    try
                    {
                        ShapeImporter.ThrowIfNotImportable(shape);
                    }
                    catch (InvalidOperationException)
                    {
                        // A zoom shows the slides of its own presentation; it is the one kind of shape that the importer refuses.
                        refused++;
                        continue;
                    }
                    _ = shapes.InsertClone(shapes.Count, shape);
                    imported++;
                }
            }
        }

        var ids = new HashSet<uint> { slide.Shapes.RootId };
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            Require(shape.HasId && ids.Add(shape.Id), "An imported shape has no ID or one that is taken.");
        }

        using var saved = new MemoryStream();
        target.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using Presentation loaded = PptxPresentationLoader.Load(saved, DocumentFormat.Pptx, PptxReaderTarget.OptionsOf(scope), cancellationToken: scope.Cancellation);
        int found = loaded.Slides[0].Shapes.Shapes.Count;
        Require(found == before + imported, "The saved file does not hold the imported shapes.");

        var digest = new StringBuilder();
        foreach (Shape shape in loaded.Slides[0].Shapes.Descendants())
        {
            _ = digest.Append(CultureInfo.InvariantCulture, $"{shape.Kind}|{shape.Id}|{shape.Name}\n");
        }

        return new FuzzRunResult(imported + refused, TextInput.Ok, ZipFuzz.HashOf(digest.ToString()));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
