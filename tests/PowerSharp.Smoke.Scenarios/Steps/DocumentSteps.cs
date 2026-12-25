// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// The M1 document steps (T02.04.03, FR-PLT-060): <c>load</c> opens a deck, <c>edit</c> adds a slide of the second layout with a title, two body
/// paragraphs, a 2 x 2 table and the embedded PNG, <c>save</c> writes PPTX to memory and <c>reload</c> loads those bytes and checks them.
/// The deck that <c>load</c> opens is written in memory first, because decks are not kept in the repository.
/// </summary>
internal static class DocumentSteps
{
    private const string Title = "Smoke slide";

    private const string CellText = "Cell B2";

    internal static SmokeStep[] CreateAll()
    {
        var state = new State();
        return
        [
            new SmokeStep("load", _ => Load(state)),
            new SmokeStep("edit", host => Edit(state, host)),
            new SmokeStep("save", _ => Save(state)),
            new SmokeStep("reload", _ => Reload(state)),
        ];
    }

    private static void Load(State state)
    {
        using var source = new MemoryStream();
        using (var created = Presentation.Create())
        {
            _ = created.Slides.Add(created.Masters[0].Layouts[0]);
            created.Save(source, DocumentFormat.Pptx);
        }

        state.Presentation = Presentation.Load(source.ToArray());
        SmokeFailureException.ThrowUnless(state.Presentation.Slides.Count > 0, "The loaded deck has no slide.");
        state.SlideCount = state.Presentation.Slides.Count;
    }

    private static void Edit(State state, ISmokeHost host)
    {
        Presentation presentation = state.Presentation!;
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[1]);

        AutoShape[] placeholders = [.. slide.Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.Placeholder is not null)];
        AutoShape? title = placeholders.FirstOrDefault(static shape => shape.Placeholder!.Value.Type == PlaceholderType.Title);
        AutoShape? body = placeholders.FirstOrDefault(static shape => shape.Placeholder!.Value.Type != PlaceholderType.Title);
        SmokeFailureException.ThrowUnless(title?.TextBody is not null && body?.TextBody is not null, "The second layout gave no title and body placeholder.");
        title!.TextBody!.SetText(Title);
        body!.TextBody!.SetText("First paragraph");
        _ = body.TextBody.AddParagraph("Second paragraph");

        Table table = slide.Shapes.Shapes.AddTable(2, 2);
        table[1, 1].TextBody!.SetText(CellText);

        using Stream asset = host.OpenAsset("smoke.png");
        using var bytes = new MemoryStream();
        asset.CopyTo(bytes);
        byte[] png = bytes.ToArray();
        state.PictureHash = SHA256.HashData(png);
        PresentationImage image = presentation.Images.Add(png.AsMemory());
        _ = slide.Shapes.Shapes.AddPicture(image.Reference);
    }

    private static void Save(State state)
    {
        using var target = new MemoryStream();
        state.Presentation!.Save(target, DocumentFormat.Pptx);
        state.Saved = target.ToArray();
        state.Presentation.Dispose();
        state.Presentation = null;
    }

    private static void Reload(State state)
    {
        using var reloaded = Presentation.Load(state.Saved!);
        SmokeFailureException.ThrowUnless(reloaded.Slides.Count == state.SlideCount + 1, $"The reloaded deck has {reloaded.Slides.Count} slides.");
        Slide slide = reloaded.Slides[reloaded.Slides.Count - 1];
        SmokeFailureException.ThrowUnless(string.Equals(slide.GetTitle(), Title, StringComparison.Ordinal), $"The reloaded title is '{slide.GetTitle()}'.");

        Table? table = slide.Shapes.Shapes.OfType<Table>().SingleOrDefault();
        string? cell = table?[1, 1].TextBody?.Paragraphs[0].Text;
        SmokeFailureException.ThrowUnless(string.Equals(cell, CellText, StringComparison.Ordinal), $"The reloaded table cell is '{cell}'.");

        PictureFrame? picture = slide.Shapes.Shapes.OfType<PictureFrame>().SingleOrDefault();
        SmokeFailureException.ThrowUnless(picture?.Image is not null, "The reloaded slide has no picture.");
        byte[] hash = SHA256.HashData(picture!.Image!.Value.Resolve(reloaded).ReadAllBytes().Span);
        SmokeFailureException.ThrowUnless(hash.AsSpan().SequenceEqual(state.PictureHash), "The reloaded picture does not have the bytes of smoke.png.");
    }

    private sealed class State
    {
        public Presentation? Presentation { get; set; }

        public int SlideCount { get; set; }

        public byte[]? PictureHash { get; set; }

        public byte[]? Saved { get; set; }
    }
}
