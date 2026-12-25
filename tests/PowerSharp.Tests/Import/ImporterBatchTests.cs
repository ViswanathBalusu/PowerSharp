// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using PowerSharp.AgentInterface.History;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;
using static PowerSharp.Tests.Import.ImportDecks;

namespace PowerSharp.Tests.Import;

/// <summary>Tests of the import of several slides as one step (T07.14.06, FR-DOM-287 to FR-DOM-289).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-287")]
[Requirement("FR-DOM-288")]
[Requirement("FR-DOM-289")]
public sealed class ImporterBatchTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheCopies_HoldEverything_AndNothingOfTheSource(bool keep)
    {
        using Presentation built = Create();
        Presentation source = Reload(built);
        using Presentation target = Deck();
        var options = new CloneOptions { Layout = keep ? ImportLayoutPolicy.KeepSourceFormatting : ImportLayoutPolicy.MatchDestination };

        ImportResult result = target.Importer.ImportSlides(source, [.. source.Slides], 1, options);
        source.Dispose();

        AssertFirst(result.Slides[0]);
        Assert.AreEqual("Slide A|Slide A|Slide B|Slide C|Slide B|Slide C", string.Join('|', Titles(target)));
        Assert.IsEmpty(result.Warnings);
        using Presentation again = Reload(target);
        AssertFirst(again.Slides[1]);
        Assert.IsNotNull(again.NotesMaster);
        using Presentation twice = Reload(again);
        AssertFirst(twice.Slides[1]);
    }

    [TestMethod]
    [DataRow(0, "A|a,b,B,C")]
    [DataRow(2, "A|B,a,b,C")]
    [DataRow(3, "A|B,C,a,b")]
    public void WithASection_TheCopiesJoinIt_InTheOrderAskedFor(int index, string expected)
    {
        using Presentation source = Create();
        SetText(source.Slides[0], 0, "Slide a");
        SetText(source.Slides[1], 0, "Slide b");
        using Presentation target = Deck();
        _ = target.Sections.Add("One", target.Slides[0]);
        Section two = target.Sections.Add("Two", target.Slides[1]);

        _ = target.Importer.ImportSlides(source, [source.Slides[0], source.Slides[1]], index, new CloneOptions { TargetSection = two });

        Assert.AreEqual(expected, string.Join('|', target.Sections.Select(static section => string.Join(',', section.Slides.Select(static slide => TitleOf(slide)[^1])))));
    }

    [TestMethod]
    public void AFailingHook_LeavesTheTargetAsItWas()
    {
        using Presentation source = Create();
        using Presentation target = Deck();
        byte[] before = Save(target);
        string state = Describe(target);
        int shapes = 0;
        target.Importer.Hooks = [.. CloneHooks.All, new CloneHook("fails") { OnShape = (_, _) => shapes = shapes > 8 ? throw new InvalidDataException("no") : shapes + 1 }];

        foreach (ImportLayoutPolicy policy in new[] { ImportLayoutPolicy.MatchDestination, ImportLayoutPolicy.KeepSourceFormatting })
        {
            shapes = 0;
            source.Masters[0].Name = "Other";
            InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => target.Importer.ImportSlides(source, [.. source.Slides], 0, new CloneOptions { Layout = policy }));
            Assert.AreEqual("no", error.Message);
            Assert.AreEqual(state, Describe(target));
            CollectionAssert.AreEqual(before, Save(target));
        }
    }

    [TestMethod]
    public void AFailureAtTheEnd_AlsoTakesBackTheAttachedSlides()
    {
        using Presentation source = Create();
        using Presentation target = Deck();
        byte[] before = Save(target);
        string state = Describe(target);
        target.Importer.Hooks = [.. CloneHooks.All, new CloneHook("fails") { OnCompleted = static _ => throw new InvalidDataException("no") }];

        Assert.ThrowsExactly<InvalidDataException>(() => target.Importer.ImportSlides(source, [.. source.Slides], 0, new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting }));

        Assert.AreEqual(state, Describe(target));
        CollectionAssert.AreEqual(before, Save(target));
    }

    [TestMethod]
    public void AnImport_IsOneStepForUndoAndRedo()
    {
        using Presentation source = Create();
        using Presentation target = Deck();
        PresentationHistory history = History(target);
        string before = Describe(target);

        _ = target.Importer.ImportSlides(source, [.. source.Slides], 0, new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting });
        string after = Describe(target);
        byte[] saved = Save(target);
        _ = history.Undo();

        Assert.AreEqual(before, Describe(target));
        Assert.IsFalse(history.CanUndo);
        _ = history.Redo();
        Assert.AreEqual(after, Describe(target));
        CollectionAssert.AreEqual(saved, Save(target));
    }

    [TestMethod]
    public void TwoEqualImports_AreSavedAsTheSameBytes()
    {
        byte[][] saved = [.. Enumerable.Range(0, 2).Select(static round =>
        {
            var options = new CreateOptions { IdSeed = new Guid("01020304-0506-0708-090a-0b0c0d0e0f10"), TimeProvider = new Clock() };
            using Presentation source = Create(options);
            using var target = Presentation.Create(options);
            _ = target.Importer.ImportSlides(source, [.. source.Slides], 0, new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting });
            return Save(target);
        })];

        CollectionAssert.AreEqual(saved[0], saved[1]);
    }

    [TestMethod]
    public void AddClone_OfAForeignSlide_IsAnImport()
    {
        using Presentation source = Create();
        using Presentation target = Deck();

        Slide copy = target.Slides.AddClone(source.Slides[1]);

        Assert.AreEqual(3, copy.Index);
        Assert.AreEqual("Slide B", TitleOf(copy));
        Assert.AreSame(target, copy.HomePresentation);
    }

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        using Presentation source = Create();
        using Presentation target = Deck();
        long version = target.Version;
        Importer importer = target.Importer;

        Assert.ThrowsExactly<ArgumentNullException>(() => importer.ImportSlides(null!, [], 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => importer.ImportSlides(source, null!, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => importer.ImportSlides(source, [source.Slides[0]], 4));
        Assert.ThrowsExactly<ArgumentException>(() => importer.ImportSlides(source, [target.Slides[0]], 0));
        Assert.ThrowsExactly<ArgumentException>(() => importer.ImportSlides(source, [source.Slides[0], source.Slides[0]], 0));
        Assert.ThrowsExactly<ArgumentException>(() => importer.ImportSlides(target, [target.Slides[0]], 0));
        target.Slides.Limits = new ResourceLimits { MaxSlides = 5 };
        Assert.ThrowsExactly<global::PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException>(() => importer.ImportSlides(source, [.. source.Slides], 0));
        Assert.AreEqual(version, target.Version);
        Assert.IsEmpty(importer.ImportSlides(source, [], 0).Slides);
    }

    [TestMethod]
    public void TheSource_IsNotHeld()
    {
        using Presentation target = Deck();
        WeakReference source = ImportAll(target);

        for (int i = 0; i < 5 && source.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.IsFalse(source.IsAlive);
        Assert.IsNotEmpty(Save(target));
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return Written;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ImportAll(Presentation target)
    {
        using Presentation built = Create();
        Presentation source = Reload(built);
        _ = target.Importer.ImportSlides(source, [.. source.Slides], 0, new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting });
        return new WeakReference(source);
    }

    // Slides with other pictures, notes and so on would hide what the import adds.
    private static Presentation Deck()
    {
        var deck = Presentation.Create();
        while (deck.Slides.Count > 0)
        {
            deck.Slides.RemoveAt(0);
        }

        foreach (string title in new[] { "Slide A", "Slide B", "Slide C" })
        {
            SetText(deck.Slides.Add(deck.Layouts[0]), 0, title);
        }

        return deck;
    }

    private static string Describe(Presentation deck)
    {
        return string.Join('|', Titles(deck)) + $" masters {deck.Masters.Count} layouts {deck.Layouts.Count} authors {deck.CommentAuthors.Count} xml {deck.CustomXmlParts.Count} notes {deck.NotesMaster is not null}";
    }

    private static void AssertFirst(Slide slide)
    {
        Presentation deck = slide.HomePresentation;
        Assert.IsTrue(slide.Hidden);
        Assert.AreEqual("Slide A", TitleOf(slide));
        Assert.HasCount(5, slide.Shapes.Shapes);
        ImageReference image = ((PowerSharp.Formatting.PictureFill)slide.Shapes.Shapes.OfType<PictureFrame>().Single().Fill).Blip.Image!.Value;
        Assert.IsNotNull(deck.Images.Find(image));
        Assert.AreSame(deck.Slides[slide.Index + 1], RunLink(slide).TargetSlide);
        Assert.AreSame(deck.Slides[slide.Index + 2], ShapeLink(slide).TargetSlide);
        Assert.AreEqual("Notes of A", slide.Notes!.Text);
        Comment comment = slide.Comments.Single();
        Assert.AreEqual("Look", comment.Text);
        Assert.AreEqual(Written, comment.Created);
        Assert.AreEqual("Bob", comment.Replies.Single().Author.Name);
        Assert.AreEqual("opening", slide.CustomData.Tags["KIND"]);
        Assert.AreEqual("<data>1</data>", slide.CustomData.Parts.Single().GetXml());
        Assert.AreEqual(TransitionKind.Fade, slide.Transition!.Kind);
        Assert.AreEqual("chime.wav", ((StartTransitionSound)slide.Transition.Sound!).Name);
    }
}
