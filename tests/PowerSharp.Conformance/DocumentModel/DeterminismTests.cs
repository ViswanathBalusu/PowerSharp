// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.DocumentModel;

/// <summary>
/// Determinism of the document model (T07.24.02, TR-DOM-011): the same scripted edits, through the typed API and the operations, of two
/// decks with the same ID seed and clock give the same bytes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DOM-011")]
public sealed class DocumentModelDeterminismTests
{
    private const string Script = """
        [
          { "op": "addSlide", "layout": { "type": "obj" }, "placeholders": { "title": "Added" }, "notes": "Say this." },
          { "op": "addSection", "name": "Intro", "index": 0 },
          { "op": "setProperties", "core": { "title": "Deck" } },
          { "op": "setSlideSize", "preset": "screen4x3", "scaling": "ensureFit" }
        ]
        """;

    [TestMethod]
    public void TheSameEdits_GiveTheSameBytes()
    {
        byte[] first = Run();
        byte[] second = Run();

        Assert.AreEqual(Convert.ToHexString(SHA256.HashData(first)), Convert.ToHexString(SHA256.HashData(second)));
    }

    [TestMethod]
    public void TheSameEditsOfALoadedDeck_GiveTheSameBytes()
    {
        byte[] package = Run();

        CollectionAssert.AreEqual(Edit(package), Edit(package));
    }

    private static byte[] Run()
    {
        var clock = new FixedClock();
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("6c1f0a3e-2b7d-4e58-9a41-d3e5f7081b26"), TimeProvider = clock });
        SlideLayout layout = presentation.Masters[0].Layouts[1];
        Slide slide = presentation.Slides.Add(layout);
        Slide copy = presentation.Slides.AddClone(slide);
        CommentAuthor author = presentation.CommentAuthors.Add("Reviewer", "R");
        _ = copy.Comments.Add(author, "Check this", new CommentOptions { Storage = CommentStorage.Modern });
        _ = presentation.Sections.Append("Body");
        copy.Hidden = true;
        presentation.Slides.Move(copy, 0);
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(presentation, "{ \"ops\": " + Script + " }");
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        return FixtureRoundTrip.Save(presentation, new SaveOptions { TimeProvider = clock });
    }

    private static byte[] Edit(byte[] package)
    {
        var clock = new FixedClock();
        using var presentation = Presentation.Load(
            new MemoryStream(package, writable: false),
            new LoadOptions { IdSeed = new Guid("0b7d9a10-5c2e-4f7a-b1d4-2a9e8c6f4031"), TimeProvider = clock });
        _ = presentation.Slides.AddClone(presentation.Slides[0]);
        presentation.Slides.RemoveAt(1);
        _ = presentation.Masters[0].Layouts.RemoveUnused();
        return FixtureRoundTrip.Save(presentation, new SaveOptions { TimeProvider = clock });
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
        }
    }
}
