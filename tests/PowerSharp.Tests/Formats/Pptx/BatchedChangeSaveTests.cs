// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Operations that change several parts as one change of the presentation, each on a presentation that was loaded and is saved without any other edit: every part that the operation changed is written from the
/// model and not copied from the source (FR-PPTX-067), and so is what an undo put back.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-067")]
public sealed class BatchedChangeSaveTests
{
    private static readonly ColorSpec s_accent = ColorSpec.FromSrgb(0x44, 0x55, 0x66);
    private static readonly Uri s_link = new("https://example.com/found.png");

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EmbedLinkedImages_IsSaved_AndSoIsItsUndo(bool keepLink)
    {
        using Presentation deck = Reload(NewDeck(), static deck =>
        {
            deck.Slides[1].Shapes.Shapes.Add(Linked());
            deck.Slides[0].Layout!.Shapes.Shapes.Add(Linked());
        });

        using (var transaction = DeckTransaction.Begin(deck))
        {
            Assert.HasCount(2, deck.Images.EmbedLinkedImages(Resolver(), keepLink));
            Check(deck, embedded: true);
            transaction.Rollback();
        }

        Check(deck, embedded: false);

        void Check(Presentation presentation, bool embedded)
        {
            using Presentation saved = SaveAndLoad(presentation);
            foreach (SlideBase page in new SlideBase[] { saved.Slides[1], saved.Slides[0].Layout! })
            {
                Blip blip = page.Shapes.Shapes.OfType<PictureFrame>().Single().Fill.Blip;
                Assert.AreEqual(embedded, blip.Image is not null);
                Assert.AreEqual(embedded && !keepLink ? null : s_link, blip.Link);
            }
        }
    }

    [TestMethod]
    public void EmbedLinkedImage_OfOnePicture_IsSaved()
    {
        using Presentation deck = Reload(NewDeck(), static deck => deck.Slides[1].Shapes.Shapes.Add(Linked()));

        Assert.IsTrue(deck.Slides[1].Shapes.Shapes.OfType<PictureFrame>().Single().EmbedLinkedImage(Resolver())!.IsEmbedded);

        using Presentation saved = SaveAndLoad(deck);
        Assert.IsNotNull(saved.Slides[1].Shapes.Shapes.OfType<PictureFrame>().Single().Fill.Blip.Image);
    }

    [TestMethod]
    public void HeaderFooterApply_IsSavedOnEveryPage_AndSoIsItsUndo()
    {
        const string Footer = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"F\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"ftr\" idx=\"11\"/></p:nvPr></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:p><a:r><a:t>old</a:t></a:r></a:p></p:txBody></p:sp>";
        using Presentation deck = PageRoundTrip.Load(new RepairDeck().With(RepairDeck.Slide1, Slide(Footer)).With(RepairDeck.Slide2, Slide(Footer)).Build().Build());

        using (var transaction = DeckTransaction.Begin(deck))
        {
            deck.HeaderFooter.Apply(new HeaderFooterSettings(FooterText: "new"));
            Check(deck, "new", true);
            transaction.Rollback();
        }

        Check(deck, "old", null);

        static void Check(Presentation deck, string text, bool? footer)
        {
            using Presentation saved = SaveAndLoad(deck);
            CollectionAssert.AreEqual(new[] { text, text }, saved.Slides.Select(static slide => slide.HeaderFooter.FooterText).ToArray());
            foreach (SlideMaster master in saved.Masters)
            {
                Assert.AreEqual(footer, master.HeaderFooter?.Footer);
                Assert.IsTrue(master.Layouts.All(layout => layout.HeaderFooter?.Footer == footer));
            }
        }
    }

    [TestMethod]
    public void ApplyColorVariant_IsSaved_AndSoIsItsUndo()
    {
        using Presentation deck = Reload(NewDeck(), static deck =>
        {
            foreach (Theme theme in ThemesOf(deck))
            {
                _ = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "Dark", Accent1 = s_accent }, ColorMap.Inverted);
            }
        });
        ColorSpec before = deck.Masters[0].Theme.Colors.Accent1;

        using (var transaction = DeckTransaction.Begin(deck))
        {
            foreach (Theme theme in ThemesOf(deck))
            {
                theme.ApplyColorVariant(theme.ExtraColorSchemes[0]);
            }

            Check(deck, s_accent, ThemeColorSlot.Dark1);
            transaction.Rollback();
        }

        Check(deck, before, ThemeColorSlot.Light1);

        static void Check(Presentation deck, ColorSpec accent, ThemeColorSlot background)
        {
            using Presentation saved = SaveAndLoad(deck);
            foreach (Theme theme in ThemesOf(saved))
            {
                Assert.AreEqual(accent, theme.Colors.Accent1);
            }

            Assert.AreEqual(background, saved.Masters[0].ColorMap.Background1);
            Assert.AreEqual(background, saved.NotesMaster!.ColorMap.Background1);
            Assert.AreEqual(background, saved.HandoutMaster!.ColorMap.Background1);
        }
    }

    [TestMethod]
    public void ApplyTheme_ThatClearsOverrides_IsSaved_AndSoIsItsUndo()
    {
        using Presentation deck = Reload(NewDeck(), static deck =>
        {
            Slide slide = deck.Slides[0];
            slide.Layout!.ThemeOverride = new ThemeOverride();
            slide.Layout.ThemeOverride!.InitializeFromInherited(ThemeComponents.Colors);
            slide.ThemeOverride = new ThemeOverride();
            slide.ThemeOverride!.InitializeFromInherited(ThemeComponents.Colors);
            slide.Notes!.ThemeOverride = new ThemeOverride();
            slide.Notes.ThemeOverride!.InitializeFromInherited(ThemeComponents.Colors);
        });
        Check(deck, overridden: true, "One");

        using (var transaction = DeckTransaction.Begin(deck))
        {
            deck.ApplyTheme(new Theme { Name = "New" }, [deck.Masters[0], deck.NotesMaster!, deck.HandoutMaster!], new ApplyThemeOptions { ClearOverrides = true });
            Check(deck, overridden: false, "New");
            transaction.Rollback();
        }

        Check(deck, overridden: true, "One");

        static void Check(Presentation deck, bool overridden, string name)
        {
            using Presentation saved = SaveAndLoad(deck);
            Slide slide = saved.Slides[0];
            Assert.AreEqual(name, saved.Masters[0].Theme.Name);
            Assert.AreEqual(overridden, slide.ThemeOverride is not null);
            Assert.AreEqual(overridden, slide.Layout!.ThemeOverride is not null);
            Assert.AreEqual(overridden, slide.Notes!.ThemeOverride is not null);
        }
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the slide")]
    [DataRow(true, DisplayName = "its section")]
    public void RemovingASlide_SavesTheLinksThatJumpedToIt(bool section)
    {
        using Presentation deck = Reload(NewDeck(), deck =>
        {
            deck.Slides[1].Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.ToSlide(deck.Slides[0]) });
            deck.Masters[0].Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.ToSlide(deck.Slides[0]) });
            if (section)
            {
                _ = deck.Sections.Add("A", deck.Slides[0]);
                _ = deck.Sections.Add("B", deck.Slides[1]);
            }
        });
        Assert.IsNotNull(LinkOf(deck.Slides[1]));

        if (section)
        {
            deck.Sections.Remove(deck.Sections[0], SectionRemoval.DeleteSlides);
        }
        else
        {
            deck.Slides.RemoveAt(0);
        }

        // A link that does nothing and has no other attribute is left out of the file (SR-DOM-084).
        Assert.AreEqual(Hyperlink.None, LinkOf(deck.Slides[0]));
        using Presentation saved = SaveAndLoad(deck);
        Assert.HasCount(1, saved.Slides);
        Assert.IsNull(LinkOf(saved.Slides[0]));
        Assert.IsNull(LinkOf(saved.Masters[0]));
    }

    [TestMethod]
    public void NestedBatches_WriteThePagesThatChanged_AndCopyEveryOtherPart()
    {
        byte[] source;
        using (Presentation clean = NewDeck())
        {
            source = Save(clean);
        }

        using Presentation deck = PageRoundTrip.Load(source);

        // The scopes of both batches are a page that does not change.
        using (ChangeBatch.Begin(deck.Slides[0]))
        {
            deck.Slides[1].Shapes.Shapes.Add(new AutoShape());
            using (ChangeBatch.Begin(deck.Slides[0]))
            {
                deck.Masters[1].Shapes.Shapes.Add(new AutoShape());
            }
        }

        AssertWritten(source, deck, RepairDeck.Slide2, RepairDeck.Master2);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AShapeThatMoves_IsWrittenWhereItIsEditedNext(bool batch)
    {
        byte[] source;
        using (Presentation prepared = NewDeck())
        {
            prepared.Slides[0].Shapes.Shapes.Add(new AutoShape { Name = "a" });
            source = Save(prepared);
        }

        using Presentation deck = PageRoundTrip.Load(source);
        Shape shape = deck.Slides[0].Shapes.Shapes[0];
        using (batch ? ChangeBatch.Begin(deck.Slides[0]) : default)
        {
            shape.Name = "b";
            Assert.IsTrue(deck.Slides[0].Shapes.Shapes.Remove(shape));
            deck.Slides[1].Shapes.Shapes.Add(shape);
            shape.Name = "c";
        }

        AssertWritten(source, deck, RepairDeck.Slide1, RepairDeck.Slide2);
        using Presentation saved = SaveAndLoad(deck);
        Assert.HasCount(0, saved.Slides[0].Shapes.Shapes);
        Assert.AreEqual("c", saved.Slides[1].Shapes.Shapes.Single().Name);
    }

    [TestMethod]
    public void ABatchThatChangesNothing_MarksNothing()
    {
        byte[] source;
        using (Presentation clean = NewDeck())
        {
            source = Save(clean);
        }

        using Presentation deck = PageRoundTrip.Load(source);

        using (ChangeBatch.Begin(deck.Slides[0]))
        {
            deck.Slides[0].Layout!.HeaderFooter = deck.Slides[0].Layout!.HeaderFooter;
        }

        AssertWritten(source, deck);
    }

    [TestMethod]
    public void UndoAndRedo_AreSaved_AndCopyEveryPartThatNothingChanged()
    {
        byte[] source;
        using (Presentation prepared = NewDeck())
        {
            prepared.Slides[1].Shapes.Shapes.Add(Linked());
            source = Save(prepared);
        }

        using Presentation deck = PageRoundTrip.Load(source);
        PresentationHistory history = deck.EnableHistory(new HistoryOptions());
        _ = deck.Images.EmbedLinkedImages(Resolver());
        Check(embedded: true);
        Assert.IsNotNull(history.Undo());
        Check(embedded: false);
        Assert.IsNotNull(history.Redo());
        Check(embedded: true);

        void Check(bool embedded)
        {
            using Presentation saved = SaveAndLoad(deck);
            Assert.AreEqual(embedded, saved.Slides[1].Shapes.Shapes.OfType<PictureFrame>().Single().Fill.Blip.Image is not null);
            CollectionAssert.AreEqual(new[] { RepairDeck.Slide2 }, Dirty(deck));
        }
    }

    // The parts of the source that the save wrote anew are the given ones, with their relationships; every other entry of the package has the same bytes.
    private static void AssertWritten(byte[] source, Presentation deck, params string[] parts)
    {
        CollectionAssert.AreEquivalent(parts, Dirty(deck));
        Dictionary<string, byte[]> before = Entries(source);
        Dictionary<string, byte[]> after = Entries(Save(deck));
        CollectionAssert.AreEquivalent(before.Keys, after.Keys);
        CollectionAssert.AreEquivalent(parts, before.Where(entry => !entry.Value.AsSpan().SequenceEqual(after[entry.Key])).Select(static entry => PartOf(entry.Key)).Distinct().ToArray());
    }

    private static string PartOf(string entry)
    {
        return entry.EndsWith(".rels", StringComparison.Ordinal) ? entry.Replace("/_rels/", "/", StringComparison.Ordinal)[..^".rels".Length] : entry;
    }

    private static string[] Dirty(Presentation deck)
    {
        return [.. deck.SourcePackage!.Content.Tracker!.DirtyParts.Select(static name => name.Value)];
    }

    private static Dictionary<string, byte[]> Entries(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package, writable: false));
        return archive.Entries.ToDictionary(static entry => "/" + entry.FullName, static entry =>
        {
            using Stream content = entry.Open();
            using var bytes = new MemoryStream();
            content.CopyTo(bytes);
            return bytes.ToArray();
        });
    }

    private static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static Hyperlink? LinkOf(SlideBase page)
    {
        return page.Shapes.Shapes.OfType<AutoShape>().Single().ClickAction;
    }

    private static Theme[] ThemesOf(Presentation deck)
    {
        return [deck.Masters[0].Theme, deck.NotesMaster!.Theme, deck.HandoutMaster!.Theme];
    }

    private static PictureFrame Linked()
    {
        return new PictureFrame { Fill = new PictureFill(new Blip(null, s_link)) };
    }

    private static IResourceResolver Resolver()
    {
        // The signature and header of a PNG of one pixel.
        byte[] png =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
        ];
        return ResourceResolvers.Callback((_, _) => ValueTask.FromResult<ResourceResolution>(
            new ResourceResolution.Provided(new ResourceContent(_ => ValueTask.FromResult<Stream>(new MemoryStream(png, writable: false)), png.Length, null))));
    }

    private static string Slide(string shapes)
    {
        return "<p:sld xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + shapes + "</p:spTree></p:cSld></p:sld>";
    }

    private static Presentation NewDeck()
    {
        return PageRoundTrip.Load(new RepairDeck().Build().Build());
    }

    // The deck as a file holds it after the preparation, so that no part of it is dirty.
    private static Presentation Reload(Presentation deck, Action<Presentation> prepare)
    {
        using (deck)
        {
            prepare(deck);
            return SaveAndLoad(deck);
        }
    }

    private static Presentation SaveAndLoad(Presentation deck)
    {
        return PageRoundTrip.Load(Save(deck));

    }
}
