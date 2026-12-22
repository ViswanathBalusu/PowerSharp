// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// The numbering sequences of spec 11 section 6.2 against PowerPoint 2019 (16.0 build 20625), T11.06.03: the deck
/// team-authored/numbering-sequences has one slide for each case. 0 and "-" stand for a paragraph that shows no number.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-TXT-006")]
public sealed class NumberingReferenceTests
{
    [TestMethod]
    [DataRow("flat", 0, new[] { 1, 2, 3 }, "1. 2. 3.")]
    [DataRow("flat-start5", 1, new[] { 5, 6, 7 }, "5. 6. 7.")]
    [DataRow("nested", 2, new[] { 1, 1, 2, 2, 1 }, "1. 1. 2. 2. 1.")]
    [DataRow("three-levels", 3, new[] { 1, 1, 1, 2, 2, 1, 2 }, "1. 1. 1. 2. 2. 1. 2.")]
    [DataRow("scheme-and-start-changes", 4, new[] { 1, 2, 1, 1, 5, 6, 1 }, "1. 2. 1) 1. 5. 6. 1.")]
    [DataRow("text-without-bullet", 5, new[] { 1, 2, 0, 1, 0, 2, 1, 0, 1 }, "1. 2. - 1. - 2. 1. - 1.")]
    [DataRow("text-character-bullet", 6, new[] { 1, 2, 0, 1 }, "1. 2. - 1.")]
    [DataRow("empty-no-bullet", 7, new[] { 1, 2, 0, 1 }, "1. 2. - 1.")]
    [DataRow("empty-bunone", 8, new[] { 1, 2, 0, 1 }, "1. 2. - 1.")]
    [DataRow("empty-deeper-no-bullet", 9, new[] { 1, 2, 0, 3 }, "1. 2. - 3.")]
    [DataRow("empty-shallower-no-bullet", 10, new[] { 1, 1, 2, 0, 1, 1 }, "1. 1. 2. - 1. 1.")]
    [DataRow("empty-same-level-no-bullet", 11, new[] { 1, 1, 0, 1, 2 }, "1. 1. - 1. 2.")]
    [DataRow("empty-character-bullet", 12, new[] { 1, 2, 0, 1 }, "1. 2. - 1.")]
    [DataRow("empty-numbered", 13, new[] { 1, 0, 0, 2 }, "1. - - 2.")]
    [DataRow("empty-other-scheme", 14, new[] { 1, 2, 0, 1 }, "1. 2. - 1.")]
    [DataRow("empty-other-start", 15, new[] { 1, 2, 0, 1 }, "1. 2. - 1.")]
    [DataRow("empty-numbered-shallower", 16, new[] { 1, 1, 2, 0, 1, 2 }, "1. 1. 2. - 1. 2.")]
    [DataRow("empty-numbered-deeper", 17, new[] { 1, 2, 0, 3 }, "1. 2. - 3.")]
    [DataRow("empty-numbered-first", 18, new[] { 0, 5, 6 }, "- 5. 6.")]
    [DataRow("space-without-bullet", 19, new[] { 1, 2, 0, 1 }, "1. 2. - 1.")]
    [DataRow("break-without-bullet", 20, new[] { 1, 2, 0, 1 }, "1. 2. - 1.")]
    [DataRow("past-32767", 21, new[] { 32766, 32767, 32768, 32769 }, "32766. 32767. 1. 2.")]
    public void Numbers_AreThoseOfPowerPoint(string name, int slide, int[] numbers, string labels)
    {
        using Presentation presentation = NumberingReferenceDeck.Load("numbering-sequences");
        IReadOnlyList<Paragraph> paragraphs = NumberingReferenceDeck.Paragraphs(presentation.Slides[slide]);

        CollectionAssert.AreEqual(numbers, paragraphs.Select(static paragraph => paragraph.GetEffectiveBullet().Number ?? 0).ToArray(), name);
        Assert.AreEqual(labels, string.Join(' ', paragraphs.Select(static paragraph => paragraph.GetEffectiveBullet().Label ?? "-")), name);
    }
}
