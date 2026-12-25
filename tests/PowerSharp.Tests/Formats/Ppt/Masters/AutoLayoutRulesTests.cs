// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Tables;

namespace PowerSharp.Tests.Formats.Ppt.Masters;

/// <summary>
/// The bounds and the types of synthesized layouts (T22.04.03), against the layouts that PowerPoint 16.0 made from files without round-trip records.
/// The rectangles are (x, y, width, height) in master units, as measured.
/// </summary>
[TestClass]
public sealed class AutoLayoutRulesTests
{
    private const string Title = "396,230,4968,835";
    private const string Body = "396,1150,4968,2741";
    private const string Left = "396,1150,2436,2741";
    private const string Right = "2928,1150,2436,2741";
    private const string Upper = "396,1150,4968,1322";
    private const string Lower = "396,2568,4968,1323";
    private const string UpperLeft = "396,1150,2436,1322";
    private const string LowerLeft = "396,2568,2436,1323";
    private const string UpperRight = "2928,1150,2436,1322";
    private const string LowerRight = "2928,2568,2436,1323";

    [TestMethod]
    [DataRow((int)PptSlideGeometry.TitleSlide, "720,707,4320,1504 720,2269,4320,1043")]
    [DataRow((int)PptSlideGeometry.TitleBody, Title + " " + Body)]
    [DataRow((int)PptSlideGeometry.TitleOnly, Title)]
    [DataRow((int)PptSlideGeometry.TwoColumns, Title + " " + Left + " " + Right)]
    [DataRow((int)PptSlideGeometry.TwoRows, Title + " " + Upper + " " + Lower)]
    [DataRow((int)PptSlideGeometry.ColumnTwoRows, Title + " " + Left + " " + UpperRight + " " + LowerRight)]
    [DataRow((int)PptSlideGeometry.TwoRowsColumn, Title + " " + UpperLeft + " " + LowerLeft + " " + Right)]
    [DataRow((int)PptSlideGeometry.TwoColumnsRow, Title + " " + UpperLeft + " " + UpperRight + " " + Lower)]
    [DataRow((int)PptSlideGeometry.FourObjects, Title + " " + UpperLeft + " " + UpperRight + " " + LowerLeft + " " + LowerRight)]
    [DataRow((int)PptSlideGeometry.BigObject, "396,230,4968,3661")]
    [DataRow((int)PptSlideGeometry.Blank, "")]
    [DataRow((int)PptSlideGeometry.VerticalTitleBody, "4122,230,1242,3661 396,230,3630,3661")]
    [DataRow((int)PptSlideGeometry.VerticalTwoRows, "4122,230,1242,3661 396,230,3630,1782 396,2108,3630,1783")]
    public void Compute_StandardMaster_IsWithinOneUnitOfPowerPoint(int geometry, string expected)
    {
        AssertRects(expected, Compute((PptSlideGeometry)geometry, 5760, 4320, new MasterRect(396, 230, 5364, 1065), new MasterRect(396, 1150, 5364, 3891)));
    }

    [TestMethod]
    [DataRow((int)PptSlideGeometry.TitleSlide, "900,655,5400,1392 900,2101,5400,966")]
    [DataRow((int)PptSlideGeometry.TwoColumns, "400,160,6240,720 560,1040,2756,2408 3412,1040,2756,2408")]
    [DataRow((int)PptSlideGeometry.TwoRows, "400,160,6240,720 560,1040,5608,1156 560,2292,5608,1156")]
    [DataRow((int)PptSlideGeometry.BigObject, "400,160,6240,3288")]
    [DataRow((int)PptSlideGeometry.VerticalTitleBody, "5080,160,1560,3288 400,160,4584,3288")]
    [DataRow((int)PptSlideGeometry.VerticalTwoRows, "5080,160,1560,3288 400,160,4584,1596 400,1852,4584,1596")]
    public void Compute_WideSlideWithMovedMaster_IsWithinOneUnitOfPowerPoint(int geometry, string expected)
    {
        AssertRects(expected, Compute((PptSlideGeometry)geometry, 7200, 4000, new MasterRect(400, 160, 6640, 880), new MasterRect(560, 1040, 6168, 3448)));
    }

    [TestMethod]
    public void Compute_TitleNarrowerThanBody_UsesTheUnionForTheVerticalTitle()
    {
        MasterRect[] rects = Compute(PptSlideGeometry.VerticalTitleBody, 5760, 4320, new MasterRect(800, 230, 4000, 1065), new MasterRect(480, 1150, 5280, 3891));

        Assert.AreEqual(new MasterRect(4080, 230, 5280, 3891), rects[0]);
    }

    [TestMethod]
    public void Compute_DegenerateMaster_HasNoNegativeSize()
    {
        foreach (PptSlideGeometry geometry in Enum.GetValues<PptSlideGeometry>())
        {
            foreach (MasterRect rect in Compute(geometry, 1, 1, new MasterRect(5, 5, 5, 5), new MasterRect(10, 10, 20, 20)))
            {
                Assert.IsTrue(rect.Width >= 0 && rect.Height >= 0, geometry.ToString());
            }
        }
    }

    [TestMethod]
    public void Rows_EveryRow_HasOneRectanglePerPlaceholderAndIsFound()
    {
        var geometries = new HashSet<PptSlideGeometry> { PptSlideGeometry.MasterTitle };
        foreach (SlideLayoutRow row in SlideLayoutMap.Rows)
        {
            MasterRect[] rects = Compute(row.Geometry, 5760, 4320, new MasterRect(396, 230, 5364, 1065), new MasterRect(396, 1150, 5364, 3891));
            Assert.HasCount(row.Placeholders.Length, rects, row.Name);
            Assert.AreSame(row, SlideLayoutMap.Find((uint)row.Geometry, row.Placeholders), row.Name);

            // The left inverse of SR-PPT-020: a type goes back to a row of the same type.
            Assert.AreEqual(row.Type, SlideLayoutMap.Find(row.Type)!.Type, row.Name);
            _ = geometries.Add(row.Geometry);
        }

        Assert.HasCount(14, geometries);
    }

    [TestMethod]
    public void PlaceholderMap_EveryPlacementId_InvertsOnItsKindOfPage()
    {
        for (byte id = 1; id <= 0x1A; id++)
        {
            Assert.IsTrue(PlaceholderMap.TryGet(id, out PlaceholderType type, out PlaceholderOrientation orientation));
            PageKind page = id switch
            {
                <= 0x04 => PageKind.Master,
                <= 0x06 => PageKind.NotesMaster,
                0x0B or 0x0C => PageKind.NotesSlide,
                _ => PageKind.Slide,
            };
            Assert.IsTrue(PlaceholderMap.TryGetPlacementId(type, orientation, page, out byte back));
            Assert.AreEqual(id, back);
        }

        Assert.IsFalse(PlaceholderMap.TryGet(0, out _, out _));
        Assert.IsFalse(PlaceholderMap.TryGet(0x1B, out _, out _));
        Assert.IsFalse(PlaceholderMap.TryGet(0xFF, out _, out _));
    }

    private static MasterRect[] Compute(PptSlideGeometry geometry, long width, long height, MasterRect title, MasterRect body)
    {
        var rects = new MasterRect[AutoLayoutRules.MaxPlaceholders];
        return rects[..AutoLayoutRules.Compute(geometry, width, height, title, body, rects)];
    }

    private static void AssertRects(string expected, MasterRect[] actual)
    {
        string[] items = expected.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(items.Length, actual);
        for (int i = 0; i < items.Length; i++)
        {
            long[] e = [.. items[i].Split(',').Select(static v => long.Parse(v, System.Globalization.CultureInfo.InvariantCulture))];
            long[] a = [actual[i].Left, actual[i].Top, actual[i].Width, actual[i].Height];
            for (int k = 0; k < 4; k++)
            {
                Assert.IsLessThanOrEqualTo(1L, Math.Abs(e[k] - a[k]), $"rectangle {i}: expected {items[i]}, actual {string.Join(',', a)}");
            }
        }
    }
}
