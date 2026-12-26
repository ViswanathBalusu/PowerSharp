// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Import.ImportDecks;

namespace PowerSharp.Tests.Import;

/// <summary>Tests of what imported slides refer to (T07.14.05, FR-DOM-284 to FR-DOM-286).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-284")]
[Requirement("FR-DOM-285")]
[Requirement("FR-DOM-286")]
public sealed class ReferenceRemapperTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LinksWithinTheImport_LeadToTheCopies_AndOthersAreReset(bool isLoaded)
    {
        using Presentation built = Create();
        using Presentation? loaded = isLoaded ? Reload(built) : null;
        Presentation source = loaded ?? built;
        using var target = Presentation.Create();
        var sink = new CollectingDiagnosticsSink();
        target.EditDiagnostics = new DiagnosticsReporter(sink);

        // The slide that the first one links to is asked for before it.
        ImportResult result = target.Importer.ImportSlides(source, [source.Slides[1], source.Slides[0]], 0);

        Slide copy = result.Slides[1];
        Assert.AreSame(result.Slides[0], RunLink(copy).TargetSlide);
        Assert.AreEqual(Hyperlink.None, ShapeLink(copy));
        Assert.AreEqual("PS0717", result.Warnings.Single().Code.ToString());
        Assert.AreEqual(result.Warnings.Single().ElementRef, sink.Diagnostics.Single().ElementRef);
        StringAssert.StartsWith(result.Warnings.Single().ElementRef, "slide:" + copy.Id + "/shape:");
        using Presentation again = Reload(target);
        Assert.AreSame(again.Slides[0], RunLink(again.Slides[1]).TargetSlide);
    }

    [TestMethod]
    public void AuthorsAreFoundByModernId_ThenByNameAndInitials_ElseCreated()
    {
        using Presentation source = Create();
        using Presentation target = Create();
        var id = new Guid("aaaaaaaa-0000-0000-0000-000000000001");
        Slide slide = source.Slides[1];
        CommentAuthor known = target.CommentAuthors.AddLoaded("Renamed", "R", null, id, null, null, 0);
        _ = slide.Comments.Add(source.CommentAuthors.AddLoaded("Cyd", "C", null, id, null, null, 0), "by id");
        _ = slide.Comments.Add(source.CommentAuthors[0], "by name");
        _ = slide.Comments.Add(source.CommentAuthors.Add("Ada", "X"), "other initials");
        int before = target.CommentAuthors.Count;

        Slide copy = target.Importer.ImportSlides(source, [slide], 0).Slides[0];

        Assert.AreSame(known, copy.Comments[0].Author);
        Assert.AreSame(target.CommentAuthors[0], copy.Comments[1].Author);
        Assert.AreEqual("X", copy.Comments[2].Author.Initials);
        Assert.HasCount(before + 1, target.CommentAuthors);
        Assert.AreEqual("by id|by name|other initials", string.Join('|', copy.Comments.Select(static comment => comment.Text)));
    }

    [TestMethod]
    [DataRow(CommentStorage.Legacy)]
    [DataRow(CommentStorage.Modern)]
    public void Comments_KeepTheirStorage_UnlessTheTargetHasComments(CommentStorage storage)
    {
        using Presentation source = Create();
        Slide slide = source.Slides[1];
        _ = slide.Comments.Add(source.CommentAuthors[0], "one", new CommentOptions { Storage = storage });
        using var empty = Presentation.Create();
        using Presentation target = Create();

        Slide first = empty.Importer.ImportSlides(source, [slide], 0).Slides[0];
        Slide second = target.Importer.ImportSlides(source, [slide], 0).Slides[0];

        Assert.AreEqual(storage, first.Comments.Single().Storage);
        Assert.AreEqual(target.Slides[1].Comments[0].Storage, second.Comments.Single().Storage);
    }

    [TestMethod]
    [Requirement("FR-DOM-202")]
    public void CustomXml_KeepsItsItemId_UnlessTheTargetUsesIt()
    {
        using Presentation source = Create();
        using var target = Presentation.Create();
        var id = new Guid("11111111-2222-3333-4444-555555555555");

        Slide first = target.Importer.ImportSlides(source, [source.Slides[0]], 0).Slides[0];
        Slide second = target.Importer.ImportSlides(source, [source.Slides[0]], 1).Slides[0];

        Assert.AreEqual(id, first.CustomData.Parts.Single().ItemId);
        Assert.AreNotEqual(id, second.CustomData.Parts.Single().ItemId);
        Assert.AreEqual("<data>1</data>", second.CustomData.Parts.Single().GetXml());
        Assert.AreEqual("opening", second.CustomData.Tags["KIND"]);
        using Presentation again = Reload(target);
        Assert.HasCount(2, again.CustomXmlParts);
    }

    [TestMethod]
    public void Macros_AreCopiedAsData_AndReported()
    {
        using Presentation source = Create();
        Slide slide = source.Slides[1];
        slide.Shapes.Shapes[0].ClickAction = Hyperlink.RunMacro("Next");
        _ = slide.Controls.AddWindowsMediaPlayer(Box(1), new Uri("https://example.com/a.wmv"));
        using var target = Presentation.Create();

        ImportResult without = target.Importer.ImportSlides(source, [slide], 0);
        _ = source.EnsureVbaProject();
        ImportResult with = target.Importer.ImportSlides(source, [slide], 0);

        Slide copy = with.Slides[0];
        Assert.AreEqual("PS0718", string.Join(' ', without.Warnings.Select(static warning => warning.Code)));
        Assert.AreEqual("slide:" + copy.Id + "/shape:" + copy.Shapes.Shapes[0].Id + " slide:" + copy.Id, string.Join(' ', with.Warnings.Select(static warning => warning.ElementRef)));
        Assert.AreEqual(HyperlinkActionType.Macro, copy.Shapes.Shapes[0].ClickAction!.ActionType);
        Assert.HasCount(1, copy.Controls);
        Assert.IsNull(target.VbaProject);
    }

    [TestMethod]
    public void AZoom_LeadsToTheCopyOfItsSlide_OrBecomesAPicture()
    {
        using Presentation source = Create();
        _ = source.Slides[1].Shapes.Shapes.AddSlideZoom(source.Slides[2], Box(4));
        using var target = Presentation.Create();

        ImportResult both = target.Importer.ImportSlides(source, [source.Slides[1], source.Slides[2]], 0);
        ImportResult alone = target.Importer.ImportSlides(source, [source.Slides[1]], 0);

        Assert.AreSame(both.Slides[1], both.Slides[0].Shapes.Shapes.OfType<SlideZoomFrame>().Single().Target);
        Assert.IsEmpty(both.Warnings);
        Assert.IsFalse(alone.Slides[0].Shapes.Shapes[^1] is ZoomFrame);
        Assert.AreEqual(source.Slides[1].Shapes.Shapes[^1].Transform, alone.Slides[0].Shapes.Shapes[^1].Transform);
        Assert.AreEqual("PS0717", alone.Warnings.Single().Code.ToString());
        using Presentation again = Reload(target);
        Assert.AreSame(again.Slides[2], again.Slides[1].Shapes.Shapes.OfType<SlideZoomFrame>().Single().Target);
    }

    // A zoom that was read from a file has the block of that file; the copy needs one of its own, because its slide has another identifier.
    [TestMethod]
    public void AZoomOfAFile_IsWrittenWithAFallback_ThatLeadsToTheCopyOfItsSlide()
    {
        using Presentation built = Create();
        _ = built.Slides[1].Shapes.Shapes.AddSlideZoom(built.Slides[2], Box(4));
        using Presentation source = Reload(built);
        Assert.IsNotNull(source.Slides[1].Shapes.Shapes[^1].AlternateContent);
        using var target = Presentation.Create();

        ImportResult result = target.Importer.ImportSlides(source, [source.Slides[1], source.Slides[2]], 0);

        Assert.IsNull(result.Slides[0].Shapes.Shapes[^1].AlternateContent);
        XNamespace mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        XNamespace p = "http://schemas.openxmlformats.org/presentationml/2006/main";
        using var package = new ZipArchive(new MemoryStream(Save(target), writable: false));
        XElement[] blocks =
        [
            .. package.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal)).SelectMany(entry =>
            {
                using Stream part = entry.Open();
                return XElement.Load(part).Descendants(mc + "AlternateContent").ToArray();
            }),
        ];
        Assert.HasCount(1, blocks);
        Assert.HasCount(1, blocks[0].Element(mc + "Choice")!.Elements(p + "graphicFrame"));
        Assert.HasCount(1, blocks[0].Element(mc + "Fallback")!.Elements(p + "pic").Descendants().Where(static element => (string?)element.Attribute("action") == "ppaction://hlinksldjump"));
    }
}
