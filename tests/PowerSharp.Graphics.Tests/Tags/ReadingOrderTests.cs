// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Tags;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-104")]
public sealed class ReadingOrderTests
{
    private static readonly int[] s_allEight = [0, 1, 2, 3, 4, 5, 6, 7];
    private static readonly int[] s_mixedEight = [4, 7, 2, 5, 0, 1, 3, 6];
    private static readonly int[] s_displayList = [1, 0, 2];

    private static StructureTag Tag(int? order, StructureRole role = StructureRole.P)
    {
        return new StructureTag(role, readingOrder: order);
    }

    private static StructureTag[] Siblings(params int?[] orders)
    {
        var tags = new StructureTag[orders.Length];
        for (int i = 0; i < orders.Length; i++)
        {
            tags[i] = Tag(orders[i]);
        }

        return tags;
    }

    private static void AssertOrder(int[] expected, params int?[] orders)
    {
        ImmutableArray<int> actual = StructureTag.OrderSiblings(Siblings(orders));

        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // ------------------------------------------------------------------ the roles

    [TestMethod]
    public void LinkAndAnnotFollowNoteWithTheValuesOfTheBinaryFormat()
    {
        // docs/formats/psdl.md reserves 23 and 24 for the two roles.
        Assert.AreEqual(23, (int)StructureRole.Link);
        Assert.AreEqual(24, (int)StructureRole.Annot);
        Assert.AreEqual("Link", ((StructureRole)23).ToString());
        Assert.AreEqual("Annot", ((StructureRole)24).ToString());
        Assert.AreEqual(StructureRole.Link, new StructureTag(StructureRole.Link).Role);
        Assert.AreEqual(StructureRole.Annot, new StructureTag(StructureRole.Annot).Role);
        Assert.AreEqual(25, Enum.GetValues<StructureRole>().Length);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StructureTag((StructureRole)25));
    }

    [TestMethod]
    public void ALinkAndAnAnnotationTagGoThroughTheBuilderLikeAnyOtherTag()
    {
        var link = new StructureTag(StructureRole.Link, alternateText: "Project site", language: "en", boundingBox: new RectangleF(10f, 20f, 100f, 12f), readingOrder: 4);
        var annot = new StructureTag(StructureRole.Annot, title: "Comment", readingOrder: 0);
        var builder = new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.Slide, 0, "Slide 1"));

        TagId linkId = builder.AddTag(link);
        TagId annotId = builder.AddTag(annot);
        using (builder.Tag(linkId))
        {
        }

        using (builder.Tag(annotId))
        {
        }

        DisplayList list = builder.Build();

        Assert.AreSame(link, list.Resources[linkId]);
        Assert.AreSame(annot, list.Resources[annotId]);
        Assert.AreEqual(4, ((StructureTag)list.Resources[linkId]).ReadingOrder);
        DisplayListAssert.HasOpcodes(list, Opcode.BeginTag, Opcode.EndTag, Opcode.BeginTag, Opcode.EndTag);
    }

    // ------------------------------------------------------------------ the index of one tag

    [TestMethod]
    public void TheIndexIsOptionalAndZeroIsAValue()
    {
        Assert.IsNull(new StructureTag(StructureRole.P).ReadingOrder);
        Assert.AreEqual(0, new StructureTag(StructureRole.P, readingOrder: 0).ReadingOrder);
        Assert.AreEqual(int.MaxValue, new StructureTag(StructureRole.P, readingOrder: int.MaxValue).ReadingOrder);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void ANegativeIndexIsRejected(int order)
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StructureTag(StructureRole.P, readingOrder: order));

        Assert.AreEqual("readingOrder", exception.ParamName);
        Assert.AreEqual(order, exception.ActualValue);
    }

    [TestMethod]
    public void TheIndexIsPartOfTheValueOfTheTag()
    {
        StructureTag three = Tag(3, StructureRole.Link);

        Assert.AreEqual(three, Tag(3, StructureRole.Link));
        Assert.AreEqual(three.GetHashCode(), Tag(3, StructureRole.Link).GetHashCode());
        Assert.AreNotEqual(three, Tag(4, StructureRole.Link));
        Assert.AreNotEqual(three, Tag(null, StructureRole.Link));
        Assert.AreNotEqual(Tag(0), Tag(null), "Index 0 is not the same as no index.");
    }

    [TestMethod]
    public void ToStringShowsTheIndexOnlyWhenThereIsOne()
    {
        var math = AssociatedContent.Create("text/plain", [1]);

        Assert.AreEqual("StructureTag Link, order 3", Tag(3, StructureRole.Link).ToString());
        Assert.AreEqual("StructureTag Annot, order 0", Tag(0, StructureRole.Annot).ToString());
        Assert.AreEqual("StructureTag Annot", Tag(null, StructureRole.Annot).ToString());
        Assert.AreEqual("StructureTag Formula, order 7, 1 associated content", new StructureTag(StructureRole.Formula, associatedContent: [math], readingOrder: 7).ToString());
    }

    // ------------------------------------------------------------------ the order of siblings

    [TestMethod]
    public void WithoutIndicesTheOrderIsTheDrawingOrder()
    {
        AssertOrder([0, 1, 2, 3], null, null, null, null);
        AssertOrder([]);
        AssertOrder([0], (int?)null);
        AssertOrder([0], 5);
    }

    [TestMethod]
    public void SiblingsDrawnOutOfReadingOrderAreSortedByIndex()
    {
        // Drawing order: A(2) B(0) C(1)  ->  reading order: B, C, A.
        AssertOrder([1, 2, 0], 2, 0, 1);

        // Reversed.
        AssertOrder([3, 2, 1, 0], 3, 2, 1, 0);

        // Already in order.
        AssertOrder([0, 1, 2], 0, 1, 2);
    }

    [TestMethod]
    public void IndicesNeedNotBeConsecutive()
    {
        // Positions: 0 -> 10, 1 -> 3, 2 -> 7, 3 -> 1000000.
        AssertOrder([1, 2, 0, 3], 10, 3, 7, 1_000_000);
        AssertOrder([1, 0], int.MaxValue, 0);
    }

    [TestMethod]
    public void SiblingsWithoutAnIndexFollowTheIndexedOnesInDrawingOrder()
    {
        // Positions: 0 -> 10, 1 -> none, 2 -> 3, 3 -> none, 4 -> 7: indexed 2 (3), 4 (7), 0 (10); then 1 and 3.
        AssertOrder([2, 4, 0, 1, 3], 10, null, 3, null, 7);

        // A single indexed sibling moves in front of the others.
        AssertOrder([2, 0, 1, 3], null, null, 0, null);
    }

    [TestMethod]
    public void TheResultNamesEveryPositionExactlyOnce()
    {
        int?[] orders = [9, null, 4, null, 0, 6, null, 2];

        int[] result = StructureTag.OrderSiblings(Siblings(orders)).ToArray();
        int[] sorted = (int[])result.Clone();
        Array.Sort(sorted);

        CollectionAssert.AreEqual(s_allEight, sorted);
        CollectionAssert.AreEqual(s_mixedEight, result);
    }

    [TestMethod]
    public void TheSiblingsAreNotChanged()
    {
        StructureTag[] siblings = Siblings(2, 0, 1);
        var copy = (StructureTag[])siblings.Clone();

        _ = StructureTag.OrderSiblings(siblings);

        CollectionAssert.AreEqual(copy, siblings);
    }

    // ------------------------------------------------------------------ duplicates

    [TestMethod]
    public void ADuplicateIndexIsRejectedAndNamesTheSiblings()
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => StructureTag.OrderSiblings(Siblings(5, 1, 5)));

        Assert.AreEqual("siblings", exception.ParamName);
        StringAssert.Contains(exception.Message, "positions 0 and 2");
        StringAssert.Contains(exception.Message, "reading-order index 5");
    }

    [TestMethod]
    public void ADuplicateIsFoundWhereverTheEqualIndicesAreDrawn()
    {
        Assert.ThrowsExactly<ArgumentException>(() => StructureTag.RequireUniqueReadingOrder(Siblings(0, 0)));
        Assert.ThrowsExactly<ArgumentException>(() => StructureTag.RequireUniqueReadingOrder(Siblings(1, null, 2, null, 1)));
        Assert.ThrowsExactly<ArgumentException>(() => StructureTag.RequireUniqueReadingOrder(Siblings(int.MaxValue, 3, int.MaxValue)));
    }

    [TestMethod]
    public void SiblingsWithoutAnIndexAreNotDuplicatesOfEachOther()
    {
        StructureTag.RequireUniqueReadingOrder(Siblings(null, null, null));
        StructureTag.RequireUniqueReadingOrder(Siblings(null, 0, null, 1));
        StructureTag.RequireUniqueReadingOrder(ReadOnlySpan<StructureTag>.Empty);
    }

    [TestMethod]
    public void ANullSiblingIsRejected()
    {
        StructureTag[] siblings = [Tag(1), null!, Tag(2)];

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => StructureTag.OrderSiblings(siblings));

        Assert.AreEqual("siblings", exception.ParamName);
        StringAssert.Contains(exception.Message, "position 1");
    }

    // ------------------------------------------------------------------ from a display list

    [TestMethod]
    public void TheTagsOfTheSiblingsOfADisplayListAreOrderedByTheirIndex()
    {
        var builder = new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.Slide, 0, "Slide 1"));
        TagId section = builder.AddTag(new StructureTag(StructureRole.Sect));
        TagId first = builder.AddTag(new StructureTag(StructureRole.P, alternateText: "drawn first", readingOrder: 2));
        TagId second = builder.AddTag(new StructureTag(StructureRole.Link, alternateText: "drawn second", readingOrder: 0));
        TagId third = builder.AddTag(new StructureTag(StructureRole.Annot, alternateText: "drawn third"));
        using (builder.Tag(section))
        {
            foreach (TagId id in new[] { first, second, third })
            {
                using (builder.Tag(id))
                {
                }
            }
        }

        DisplayList list = builder.Build();
        var siblings = new StructureTag[3];
        int count = 0;
        for (int i = 0; i < list.Commands.Length; i++)
        {
            if (list.Commands[i].Opcode == Opcode.BeginTag && count < 4)
            {
                if (count > 0)
                {
                    siblings[count - 1] = (StructureTag)list.Resources[list.Commands[i].AsBeginTag().Tag];
                }

                count++;
            }
        }

        ImmutableArray<int> order = StructureTag.OrderSiblings(siblings);

        CollectionAssert.AreEqual(s_displayList, order.ToArray());
        Assert.AreEqual("drawn second", siblings[order[0]].AlternateText);
        Assert.AreEqual("drawn first", siblings[order[1]].AlternateText);
        Assert.AreEqual("drawn third", siblings[order[2]].AlternateText);
    }
}
