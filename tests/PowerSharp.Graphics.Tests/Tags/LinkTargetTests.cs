// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Tags;

// Link targets and the table and list attributes of structure tags (spec 03 sections 4.8 and 8), as values and in both forms of a display list.
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LinkTargetTests
{
    [TestMethod]
    public void ATarget_HasTheValuesOfItsKindOnly_AndComparesByValue()
    {
        var uri = LinkTarget.ToUri("https://example.com/", "Tip");
        var page = LinkTarget.ToPage(3);
        var action = LinkTarget.ToAction(NamedAction.EndShow);
        var email = LinkTarget.ToEmail("a@example.com", "Hello");

        Assert.AreEqual((LinkTargetKind.Uri, "https://example.com/", "Tip"), (uri.Kind, uri.Uri, uri.ScreenTip));
        Assert.AreEqual((LinkTargetKind.Page, (int?)3, (NamedAction?)null), (page.Kind, page.PageIndex, page.Action));
        Assert.AreEqual((LinkTargetKind.NamedAction, (int?)null, (NamedAction?)NamedAction.EndShow), (action.Kind, action.PageIndex, action.Action));
        Assert.AreEqual((LinkTargetKind.Email, "a@example.com", "Hello", null), (email.Kind, email.EmailAddress, email.EmailSubject, email.Uri));
        Assert.AreEqual(LinkTarget.ToUri("https://example.com/", "Tip"), uri);
        Assert.AreEqual(LinkTarget.ToUri("https://example.com/", "Tip").GetHashCode(), uri.GetHashCode());
        Assert.IsTrue(uri != LinkTarget.ToUri("https://example.com/"));
        Assert.IsTrue(email != LinkTarget.ToEmail("a@example.com"));
        Assert.AreEqual("LinkTarget Page 3", page.ToString());
    }

    [TestMethod]
    public void WrongValues_AreRejected()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => LinkTarget.ToUri(string.Empty));
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => LinkTarget.ToEmail(null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => LinkTarget.ToPage(-1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => LinkTarget.ToAction((NamedAction)5));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new StructureTag(StructureRole.TD, rowSpan: 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new StructureTag(StructureRole.TD, columnSpan: 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new StructureTag(StructureRole.TH, headerScope: (TableHeaderScope)3));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new StructureTag(StructureRole.L, listNumbering: (ListNumbering)9));
    }

    [TestMethod]
    [Requirement("FR-DLS-085")]
    public void TheNewAttributes_AreFieldsOfTheEqualityOfATag()
    {
        var plain = new StructureTag(StructureRole.TH);

        Assert.AreNotEqual(plain, new StructureTag(StructureRole.TH, headerScope: TableHeaderScope.Row));
        Assert.AreNotEqual(plain, new StructureTag(StructureRole.TH, rowSpan: 1));
        Assert.AreNotEqual(plain, new StructureTag(StructureRole.TH, columnSpan: 1));
        Assert.AreNotEqual(plain, new StructureTag(StructureRole.TH, listNumbering: ListNumbering.None));
        Assert.AreEqual(new StructureTag(StructureRole.TH, rowSpan: 2), new StructureTag(StructureRole.TH, rowSpan: 2));
    }

    [TestMethod]
    [Requirement("FR-DLS-085")]
    [Requirement("FR-DLS-090")]
    public void EveryTarget_ReadsBackFromBothForms_InMinorVersion0()
    {
        DisplayList list = List(
            null,
            LinkTarget.ToUri("https://example.com/"),
            LinkTarget.ToPage(int.MaxValue),
            LinkTarget.ToAction(NamedAction.LastPage),
            LinkTarget.ToEmail("a@example.com", "Hi \"you\""),
            LinkTarget.ToEmail(string.Empty, string.Empty),
            LinkTarget.ToEmail("b@example.com"));
        byte[] file = Encode(list);
        string text = DisplayListTextWriter.ToText(list);

        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(6)));
        Assert.AreEqual(text, DisplayListTextWriter.ToText(PsdlReader.Read(file)));
        CollectionAssert.AreEqual(file, Encode(PsdlReader.Read(file)));
        Assert.IsNull(DisplayListComparer.FindFirstDifference(list, PsdlReader.Read(file)));
        Assert.AreEqual(text, DisplayListTextWriter.ToText(DisplayListTextReader.Read(text)));
        StringAssert.Contains(text, "link1 = Uri \"https://example.com/\"\nLink path1 link1\n");
        StringAssert.Contains(text, "link2 = Page 2147483647\n");
        StringAssert.Contains(text, "link3 = NamedAction LastPage\n");
        StringAssert.Contains(text, "link4 = Email \"a@example.com\" subject \"Hi \\\"you\\\"\"\n");
        StringAssert.Contains(text, "link6 = Email \"b@example.com\"\n");
    }

    [TestMethod]
    [Requirement("FR-DLS-086")]
    public void AScreenTipOrACellAttribute_MakesAFileOfMinorVersion2()
    {
        var cell = new StructureTag(StructureRole.TH, headerScope: TableHeaderScope.Both, rowSpan: 2, columnSpan: 3);
        var numbered = new StructureTag(StructureRole.L, readingOrder: 1, listNumbering: ListNumbering.LowerAlpha);
        foreach ((DisplayList list, string line) in new[]
        {
            (List(null, LinkTarget.ToPage(1, "Tip"), LinkTarget.ToPage(1, string.Empty)), "link1 = Page 1 tip \"Tip\"\n"),
            (List(cell, LinkTarget.ToPage(1)), "tag1 = Tag TH scope Both rowspan 2 colspan 3\n"),
            (List(numbered, LinkTarget.ToPage(1)), "tag1 = Tag L order 1 numbering LowerAlpha\n"),
        })
        {
            byte[] file = Encode(list);
            string text = DisplayListTextWriter.ToText(list);

            Assert.AreEqual(2, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(6)));
            StringAssert.Contains(text, line);
            Assert.AreEqual(text, DisplayListTextWriter.ToText(PsdlReader.Read(file)));
            Assert.IsNull(DisplayListComparer.FindFirstDifference(list, PsdlReader.Read(file)));
            CollectionAssert.AreEqual(file, Encode(PsdlReader.Read(file)));
            Assert.AreEqual(text, DisplayListTextWriter.ToText(DisplayListTextReader.Read(text)));

            // The same records in a file that says it is older do not exist there.
            file[6] = 1;
            _ = Assert.Throws<InvalidDataException>(() => PsdlReader.Read(file));
        }
    }

    private static DisplayList List(StructureTag? tag, params LinkTarget[] links)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId region = builder.AddPath(new PathBuilder().MoveTo(new PointF(1f, 1f)).LineTo(new PointF(9f, 1f)).LineTo(new PointF(9f, 9f)).Close().ToPath());
        if (tag is not null)
        {
            builder.BeginTag(builder.AddTag(tag));
        }

        foreach (LinkTarget link in links)
        {
            builder.Link(region, builder.AddLink(link));
        }

        if (tag is not null)
        {
            builder.EndTag();
        }

        return builder.Build();
    }

    private static byte[] Encode(DisplayList list)
    {
        var output = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, output);
        return output.WrittenSpan.ToArray();
    }
}
