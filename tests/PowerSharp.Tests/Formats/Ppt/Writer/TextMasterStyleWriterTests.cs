// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="TextMasterStyleWriter"/> (T22.19.05, FR-PPT-320): the text styles of a master are read back with equal effective values, five levels from the records of the
/// format and nine from the round-trip records.
/// </summary>
[TestClass]
public sealed class TextMasterStyleWriterTests
{
    private static void Change(ListStyle style)
    {
        for (int level = 0; level < 9; level++)
        {
            ParagraphProperties paragraph = style.GetOrCreateLevel(level);
            paragraph.Alignment = level % 2 == 0 ? TextAlignment.Left : TextAlignment.Right;
            paragraph.MarginLeft = Length.FromInches(0.25 * (level + 1));
            paragraph.Indent = Length.FromInches(-0.25);
            paragraph.SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(level + 1));
            paragraph.Bullet = level == 2 ? new Bullet.AutoNumber(AutoNumberScheme.AlphaLcPeriod, 2) : new Bullet.Character(level == 1 ? "-" : "\u2022");
            RunProperties run = paragraph.DefaultRunProperties;
            run.Size = Length.FromPoints(40 - (3 * level));
            run.Bold = level == 3;
            run.Latin = new TextFont(level == 4 ? "Georgia" : "Verdana");
            run.Fill = new SolidFill(level == 0 ? ColorSpec.FromScheme(SchemeColor.Accent2) : ColorSpec.FromSrgb((byte)(20 * level), 0, 9));
        }
    }

    private static void AssertEqualStyles(Presentation expected, Presentation actual, int levels)
    {
        Assert.HasCount(expected.Masters.Count, actual.Masters);
        for (int i = 0; i < expected.Masters.Count; i++)
        {
            SlideMaster source = expected.Masters[i];
            SlideMaster read = actual.Masters[i];
            CollectionAssert.AreEqual(TextSnapshot.OfStyle(source, source.TextStyles.Title, levels), TextSnapshot.OfStyle(read, read.TextStyles.Title, levels), "title");
            CollectionAssert.AreEqual(TextSnapshot.OfStyle(source, source.TextStyles.Body, levels), TextSnapshot.OfStyle(read, read.TextStyles.Body, levels), "body");
            CollectionAssert.AreEqual(TextSnapshot.OfStyle(source, source.TextStyles.Other, levels), TextSnapshot.OfStyle(read, read.TextStyles.Other, levels), "other");
        }
    }

    [TestMethod]
    [DataRow(true, 9)]
    [DataRow(false, 5)]
    public void Write_ChangedStyles_AreReadBack(bool roundTrip, int levels)
    {
        using var presentation = Presentation.Create();
        Change(presentation.Masters[0].TextStyles.Title);
        Change(presentation.Masters[0].TextStyles.Body);
        Change(presentation.Masters[0].TextStyles.Other);

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = roundTrip });

        AssertEqualStyles(presentation, written.Presentation, levels);
    }

    [TestMethod]
    [DataRow("ppt-basic", true, 9)]
    [DataRow("ppt-basic", false, 5)]
    [DataRow("ppt-round-trip", true, 9)]
    [DataRow("ppt-round-trip", false, 5)]
    [DataRow("ppt-text-legacy", true, 9)]
    [DataRow("ppt-text-legacy", false, 5)]
    public void Write_DeckOfPowerPoint_StylesAreReadBack(string name, bool roundTrip, int levels)
    {
        using Presentation presentation = PptCorpus.Load(name);

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = roundTrip });

        AssertEqualStyles(presentation, written.Presentation, levels);
    }

    [TestMethod]
    public void Write_Atoms_AreThoseOfPowerPoint()
    {
        using var presentation = Presentation.Create();

        WrittenRecord[] atoms = [.. WrittenPpt.Write(presentation).MainMasters[0].Children.Where(static record => record.Type == RecordType.TextMasterStyleAtom)];

        WrittenRecord.AreEqual(atoms.Select(static atom => atom.Instance), 0, 1, 2, 4, 5, 6, 7, 8);

        // The first level of a base type states every value; the levels of a derived type have their number in front.
        foreach (WrittenRecord atom in atoms.Take(4))
        {
            Assert.AreEqual(5, atom.Body[0]);
            Assert.AreEqual(0x003F_FDFFu, atom.Number(2));
        }

        Assert.AreEqual(0, atoms[4].Body[2]);
    }

    [TestMethod]
    public void Write_NumbersInAStyle_AreInTheTagOfPowerPoint2000()
    {
        using var presentation = Presentation.Create();
        Change(presentation.Masters[0].TextStyles.Body);

        WrittenRecord[] records = WrittenPpt.Write(presentation).MainMasters[0].Tag("___PPT9");

        Assert.IsTrue(records.Any(static record => record is { Type: RecordType.TextMasterStyle9Atom, Instance: 1 }));
    }
}
