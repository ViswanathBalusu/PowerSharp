// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="PageSlideFactory"/> (T31.19.02): positions, the blank layout, and the size of slides.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-270")]
[Requirement("FR-IMP-272")]
public sealed class SlideFactoryTests
{
    [TestMethod]
    [DataRow(null, "A B 1 2")]
    [DataRow(0, "1 2 A B")]
    [DataRow(1, "A 1 2 B")]
    [DataRow(2, "A B 1 2")]
    public void Slides_AreInsertedInTheirOrder(int? position, string expected)
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts[0];
        Dictionary<Slide, string> names = new(ReferenceEqualityComparer.Instance) { [presentation.Slides.Add(layout)] = "A", [presentation.Slides.Add(layout)] = "B" };
        IReadOnlyList<Slide> added = PageSlideFactory.Add(presentation, new PdfImportOptions { InsertAt = position }, 2);
        names.Add(added[0], "1");
        names.Add(added[1], "2");
        Assert.AreEqual(expected, string.Join(' ', presentation.Slides.Select(slide => names[slide])));
        Assert.AreEqual(SlideLayoutType.Blank, added[0].Layout!.LayoutType);
        Assert.IsEmpty(added[0].Shapes.Shapes);
    }

    [TestMethod]
    public void AMissingBlankLayout_IsCreatedOnceWithoutPlaceholders()
    {
        using var presentation = Presentation.Create();
        LayoutCollection layouts = presentation.Masters[0].Layouts;
        layouts.Remove(layouts.FindByType(SlideLayoutType.Blank)!);
        int count = layouts.Count;

        IReadOnlyList<Slide> first = PageSlideFactory.Add(presentation, PdfImportOptions.Default, 1);
        IReadOnlyList<Slide> second = PageSlideFactory.Add(presentation, PdfImportOptions.Default, 1);
        Assert.HasCount(count + 1, layouts);
        Assert.AreSame(first[0].Layout, second[0].Layout);
        Assert.AreEqual(SlideLayoutType.Blank, first[0].Layout!.LayoutType);
        Assert.IsEmpty(first[0].Layout!.Shapes.Shapes);
        Assert.IsEmpty(first[0].Shapes.Shapes);
    }

    [TestMethod]
    public void AChosenLayout_IsUsed()
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts.FindByType(SlideLayoutType.TitleOnly)!;
        Assert.AreSame(layout, PageSlideFactory.Add(presentation, new PdfImportOptions { Layout = layout }, 1)[0].Layout);
    }

    [TestMethod]
    public void NoPages_ChangeNothing()
    {
        using var presentation = Presentation.Create();
        long version = presentation.Version;
        Assert.IsEmpty(PageSlideFactory.Add(presentation, PdfImportOptions.Default, 0));
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Check_RejectsAWrongPositionAndAForeignLayout()
    {
        using var presentation = Presentation.Create();
        using var other = Presentation.Create();
        PageSlideFactory.Check(presentation, new PdfImportOptions { InsertAt = 0, Layout = presentation.Masters[0].Layouts[0] });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PageSlideFactory.Check(presentation, new PdfImportOptions { InsertAt = 1 }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => PageSlideFactory.Check(presentation, new PdfImportOptions { Layout = other.Masters[0].Layouts[0] }));
    }

    // 914,400 EMU are 72 points and 51,206,400 EMU are 4,032 points.
    [TestMethod]
    [DataRow(612, 792, 1, 0, 7_772_400, 10_058_400)]
    [DataRow(612, 792, 1, 90, 10_058_400, 7_772_400)]
    [DataRow(200, 100, 2, 0, 5_080_000, 2_540_000)]
    [DataRow(144, 36, 1, 0, 3_657_600, 914_400)]
    [DataRow(8064, 4032, 1, 0, 51_206_400, 25_603_200)]
    [DataRow(4032, 72, 1, 0, 51_206_400, 914_400)]
    [DataRow(8064, 72, 1, 0, 51_206_400, 914_400)]
    public void TheSize_IsThatOfThePageWithinTheRange(double width, double height, double unit, int rotation, long slideWidth, long slideHeight)
    {
        SlideSize size = PageSlideFactory.GetSize(new PageGeometry(new PdfRectangle(10, 20, 10 + width, 20 + height), unit, rotation));
        Assert.AreEqual((slideWidth, slideHeight), (size.Width.Emu, size.Height.Emu));
    }
}
