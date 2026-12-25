// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>A changed timing that is written from the XML of the file is the one that a writer of the whole tree makes (T20.29.07).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("NFR-ANI-002")]
[Requirement("SR-ANI-003")]
public sealed class TimingPatchTests
{
    private const string Builds = "<p:bldLst><p:bldP spid=\"2\" grpId=\"0\"/><p:bldP spid=\"3\" grpId=\"0\" animBg=\"1\"/></p:bldLst>";

    private static readonly string s_timing = Timing(
        MainSequence(Level(3, "indefinite", Level(4, "0", Effect(5) + Effect(7, "withEffect", 3))) + Level(9, "indefinite", Level(10, "0", Effect(11, "afterEffect", 3, " custom=\"1\" grpId=\"1\"")))),
        Builds).Replace("></p:spTgt>", "/>", StringComparison.Ordinal);

    private static readonly Dictionary<string, Action<SlideTiming>> s_edits = new(StringComparer.Ordinal)
    {
        ["duration"] = static timing => timing.FindNode(6)!.Timing.Duration = TimeValue.FromMilliseconds(750),
        ["two levels"] = static timing =>
        {
            timing.FindNode(6)!.Timing.Duration = TimeValue.FromMilliseconds(750);
            timing.FindNode(5)!.Timing.Fill = TimeNodeFill.Remove;
        },
        ["condition"] = static timing => timing.FindNode(7)!.Timing.StartConditions.Replace(0, new TimeCondition(delay: TimeValue.FromMilliseconds(20))),
        ["no condition"] = static timing => timing.FindNode(7)!.Timing.StartConditions.Clear(),
        ["end condition"] = static timing => timing.FindNode(5)!.Timing.EndConditions.Add(new TimeCondition(delay: TimeValue.FromMilliseconds(20))),
        ["attribute name"] = static timing => ((BehaviorNode)timing.FindNode(6)!).AttributeNames.Add(AnimatedAttribute.PptX),
        ["target"] = static timing => ((BehaviorNode)timing.FindNode(6)!).Target = new ShapeTarget(3),
        ["insert first"] = static timing => timing.FindNode(4)!.Timing.Children.Insert(0, new ParallelTimeNode()),
        ["insert last"] = static timing => timing.FindNode(4)!.Timing.Children.Add(new ParallelTimeNode()),
        ["remove"] = static timing => timing.FindNode(4)!.Timing.Children.Remove(timing.FindNode(5)!),
        ["remove all"] = static timing => timing.FindNode(10)!.Timing.Children.Remove(timing.FindNode(11)!),
        ["reorder"] = static timing => timing.FindNode(4)!.Timing.Children.Move(0, 1),
        ["move to another node"] = static timing =>
        {
            TimeNode effect = timing.FindNode(7)!;
            _ = timing.FindNode(4)!.Timing.Children.Remove(effect);
            timing.FindNode(10)!.Timing.Children.Insert(0, effect);
        },
        ["change inside of a moved node"] = static timing =>
        {
            timing.FindNode(8)!.Timing.Duration = TimeValue.Zero;
            timing.FindNode(4)!.Timing.Children.Move(1, 0);
        },
        ["sequence"] = static timing => ((SequenceTimeNode)timing.FindNode(2)!).Concurrent = false,
        ["build"] = static timing => ((ParagraphBuild)timing.Builds[1]).AnimateBackground = false,
        ["build removed"] = static timing => timing.Builds.Remove(timing.Builds[0]),
        ["all builds removed"] = static timing =>
        {
            _ = timing.Builds.Remove(timing.Builds[1]);
            _ = timing.Builds.Remove(timing.Builds[0]);
        },
    };

    public static IEnumerable<object[]> Edits => s_edits.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Edits))]
    public void AnEdit_IsWrittenAsTheWholeTreeWouldBe(string edit)
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(s_timing, shapes: ShapeXml));
        SlideTiming timing = presentation.Slides[0].Timing!;
        s_edits[edit](timing);

        Assert.IsTrue(TryPatch(presentation, out bool hasPieces));
        Assert.IsTrue(hasPieces);
        Assert.IsTrue(TimingWriter.TryWriteChanged(timing, timing.Loaded!, out XElement? whole));
        string saved = AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1);
        Assert.AreNotEqual(s_timing, saved);
        Assert.AreEqual(Text(whole!), saved);

        // The model of the saved file has the same content.
        using Presentation again = AnimationDeck.Load(AnimationDeck.Build(saved, shapes: ShapeXml));
        Assert.AreEqual(saved, AnimationDeck.Tail(AnimationDeck.Save(again), RepairDeck.Slide1));
    }

    [TestMethod]
    [DynamicData(nameof(Edits))]
    public void AnEditThatIsRolledBack_LeavesTheTextOfTheFile(string edit)
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(s_timing, shapes: ShapeXml));
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            s_edits[edit](presentation.Slides[0].Timing!);
            transaction.Rollback();
        }

        Assert.IsTrue(TryPatch(presentation, out bool hasPieces));
        Assert.IsFalse(hasPieces);
        Assert.AreEqual(s_timing, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    // The writer of the whole tree makes the lists of nodes anew, without what is between the elements.
    [TestMethod]
    public void AFileThatIsNotCompact_IsWrittenAsAWholeTree()
    {
        string spaced = s_timing.Replace("<p:childTnLst>", "<p:childTnLst>\n  <!-- a note -->", StringComparison.Ordinal);
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(spaced, shapes: ShapeXml));
        presentation.Slides[0].Timing!.FindNode(6)!.Timing.Duration = TimeValue.FromMilliseconds(750);

        Assert.IsFalse(TryPatch(presentation, out _));
        string saved = AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1);
        Assert.Contains("<p:cTn id=\"6\" dur=\"750\" fill=\"hold\"/>", saved);
        Assert.DoesNotContain("<!-- a note -->", saved);
    }

    // What is between the changed elements is copied from the file. That may not show in the bytes when the file says something in another way than a writer does.
    [TestMethod]
    [DataRow("attributeName=\"&gt;\"", " custom=\"a&gt;b\"")]
    [DataRow("a line break", " custom=\"a&#xA;b\"")]
    [DataRow("a declaration below", " xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" custom=\"1\"")]
    [DataRow("nothing", " custom=\"1\"")]
    public void WhatIsBetweenTheChanges_IsWrittenAsTheWholeTreeWouldBe(string what, string attribute)
    {
        Assert.IsNotNull(what);
        string timing = s_timing.Replace(" custom=\"1\"", attribute, StringComparison.Ordinal);
        Assert.AreEqual(attribute == " custom=\"1\"", timing == s_timing);
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(timing, shapes: ShapeXml));
        presentation.Slides[0].Timing!.FindNode(6)!.Timing.Duration = TimeValue.FromMilliseconds(750);

        string expected = s_timing.Replace("<p:cTn id=\"6\" dur=\"500\"", "<p:cTn id=\"6\" dur=\"750\"", StringComparison.Ordinal);
        string saved = AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1);
        Assert.IsTrue(TimingWriter.TryWriteChanged(presentation.Slides[0].Timing!, presentation.Slides[0].Timing!.Loaded!, out XElement? whole));
        Assert.AreEqual(Text(whole!).Replace(" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"", string.Empty, StringComparison.Ordinal), saved);
        Assert.HasCount(expected.Split('<').Length, saved.Split('<'));
    }

    [TestMethod]
    public void ASecondSave_WritesTheSame()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(s_timing, shapes: ShapeXml));
        presentation.Slides[0].Timing!.FindNode(6)!.Timing.Duration = TimeValue.FromMilliseconds(750);
        byte[] first = AnimationDeck.Save(presentation);

        CollectionAssert.AreEqual(AnimationDeck.Bytes(first, RepairDeck.Slide1), AnimationDeck.Bytes(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    // The nodes of the file that a save finds serve the next save, whatever changed meanwhile.
    [TestMethod]
    public void ALaterSaveAfterAnotherEdit_IsWrittenAsTheWholeTreeWouldBe()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(s_timing, shapes: ShapeXml));
        SlideTiming timing = presentation.Slides[0].Timing!;
        PreservedPayload payload = AnimationXml.FindPayload(presentation.Slides[0], PptxNames.Timing)!;
        TimingDocument loaded = timing.Loaded!.Root.Document!;
        Assert.IsNull(loaded.TakeSaved(payload));
        foreach (string edit in new[] { "duration", "condition", "insert first", "reorder", "build" })
        {
            s_edits[edit](timing);
            Assert.IsTrue(TimingWriter.TryWriteChanged(timing, timing.Loaded!, out XElement? whole));

            Assert.AreEqual(Text(whole!), AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1), edit);
        }

        using PowerSharp.Packaging.Xml.PlainXmlElement? saved = loaded.TakeSaved(payload);
        Assert.IsNotNull(saved);
    }

    private static bool TryPatch(Presentation presentation, out bool hasPieces)
    {
        SlideTiming timing = presentation.Slides[0].Timing!;
        PreservedPayload payload = AnimationXml.FindPayload(presentation.Slides[0], PptxNames.Timing)!;
        bool isMade = TimingPatch.TryMake(timing, payload, null!, null, out TimingPatch? patch);
        hasPieces = patch is not null;
        return isMade;
    }

    private static string Text(XElement element)
    {
        return element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting).Replace(" />", "/>", StringComparison.Ordinal).Replace(" xmlns:p=\"" + RepairDeck.P + "\"", string.Empty, StringComparison.Ordinal);
    }
}
