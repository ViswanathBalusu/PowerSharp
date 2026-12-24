// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;

namespace PowerSharp.Tests.Agent.History;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-171")]
public sealed class ReadEarlierTests
{
    [TestMethod]
    public void ReadEarlier_ShowsTheStateOfThen_AndLeavesEverythingAsItWas()
    {
        // No file is behind this deck: which parts of one were ever touched stays with an undo.
        using var deck = Presentation.Create(new CreateOptions { EnableHistory = true });
        _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        PresentationHistory history = deck.History!;

        // They are off while an earlier state is read; the next test sees them come back.
        deck.EditDiagnostics = null;
        long start = deck.Version;

        // Every field of the model, by reflection. Nothing is saved here, because a save fills caches; the next test compares files.
        var dump = new ModelStateDump();
        string unchanged = dump.Dump(deck);
        deck.Slides[0].Name = "Changed";
        long middle = deck.Version;
        deck.Slides.RemoveAt(1);
        long version = deck.Version;
        Slide first = deck.Slides[0];
        ChangeSet[] sets = [.. history.ChangeSets];
        string changed = dump.Dump(deck);

        Assert.AreEqual(0, history.CountSince(version));
        Assert.AreEqual(1, history.CountSince(middle));
        Assert.AreEqual(2, history.CountSince(start));
        Assert.IsNull(history.CountSince(version + 1));

        (int, string?) then = history.ReadEarlier(2, presentation =>
        {
            Assert.AreSame(deck, presentation);
            Assert.AreSame(first, presentation.Slides[0]);
            ModelStateDump.AssertSame(unchanged, dump.Dump(presentation));
            return (presentation.Slides.Count, presentation.Slides[0].Name);
        });

        Assert.AreEqual((2, null), (then.Item1, string.IsNullOrEmpty(then.Item2) ? null : then.Item2));
        Assert.AreEqual(version, deck.Version);
        CollectionAssert.AreEqual(sets, history.ChangeSets.ToArray());
        Assert.IsEmpty(history.UndoneChangeSets);
        ModelStateDump.AssertSame(changed, dump.Dump(deck));
        Assert.IsNotNull(history.Undo());
        Assert.IsNotNull(history.Undo());
        ModelStateDump.AssertSame(unchanged, dump.Dump(deck));
    }

    [TestMethod]
    public void ReadEarlier_TakesBackWhatTheReaderDoes_AlsoWhenItFails()
    {
        using Presentation deck = Load("One");
        PresentationHistory history = deck.History!;
        deck.Slides[0].Name = "Changed";
        long version = deck.Version;
        object? diagnostics = deck.EditDiagnostics;
        Assert.IsNotNull(diagnostics);
        byte[] saved = Save(deck);

        _ = history.ReadEarlier(1, presentation => presentation.Slides[0].Name = "By the reader");
        _ = Assert.ThrowsExactly<NotSupportedException>(() => history.ReadEarlier<int>(1, _ => throw new NotSupportedException()));

        Assert.AreEqual(version, deck.Version);
        Assert.AreSame(diagnostics, deck.EditDiagnostics);
        Assert.AreEqual("Changed", deck.Slides[0].Name);
        Assert.HasCount(1, history.ChangeSets);
        CollectionAssert.AreEqual(saved, Save(deck));

        // A number that was used on the way is not used for another state.
        deck.Slides[0].Name = "Next";
        Assert.IsGreaterThan(version + 1, deck.Version);
        Assert.AreEqual(1, history.CountSince(version));
    }

    [TestMethod]
    public void ReadEarlier_OfWhatIsNotThere_IsRefused()
    {
        using Presentation deck = Load("One");
        PresentationHistory history = deck.History!;
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => history.ReadEarlier(1, static _ => 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => history.ReadEarlier(-1, static _ => 0));
        using ChangeSetScope scope = history.BeginChangeSet();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => history.ReadEarlier(0, static _ => 0));
    }

    private static Presentation Load(params string[] names)
    {
        using var source = Presentation.Create();
        for (int i = 0; i < names.Length; i++)
        {
            _ = source.Slides.Add(source.Masters[0].Layouts[0]);
        }

        using var file = new MemoryStream(Save(source));
        return Presentation.Load(file, new LoadOptions { EnableHistory = true, SourceAccess = SourceAccess.LoadIntoMemory });
    }

    private static byte[] Save(Presentation deck)
    {
        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        return file.ToArray();
    }
}
