// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-DLS-005")]
public sealed class PageInfoTests
{
    private static readonly PageKind[] s_kinds = [PageKind.Slide, PageKind.NotesPage, PageKind.HandoutPage, PageKind.ShapeThumbnail, PageKind.Other];
    private static readonly int[] s_kindValues = [0, 1, 2, 3, 4];

    [TestMethod]
    public void PageKind_HasTheFiveKindsWithStableValues()
    {
        Assert.AreEqual(typeof(int), Enum.GetUnderlyingType(typeof(PageKind)));
        CollectionAssert.AreEqual(s_kinds, Enum.GetValues<PageKind>());
        CollectionAssert.AreEqual(s_kindValues, Array.ConvertAll(Enum.GetValues<PageKind>(), k => (int)k));
    }

    [TestMethod]
    public void Constructor_StoresEveryField()
    {
        var info = new PageInfo(PageKind.NotesPage, 4, "Notes 5", "zh-Hant-TW", "notes:261");

        Assert.AreEqual(PageKind.NotesPage, info.Kind);
        Assert.AreEqual(4, info.Index);
        Assert.AreEqual("Notes 5", info.Label);
        Assert.AreEqual("zh-Hant-TW", info.Language);
        Assert.AreEqual("notes:261", info.SourceElementRef);
    }

    [TestMethod]
    public void Constructor_OptionalFieldsDefaultToNull()
    {
        var info = new PageInfo(PageKind.ShapeThumbnail, 0, string.Empty);

        Assert.AreEqual(string.Empty, info.Label);
        Assert.IsNull(info.Language);
        Assert.IsNull(info.SourceElementRef);
    }

    [TestMethod]
    public void Default_IsTheFirstSlideWithAnEmptyLabel()
    {
        PageInfo info = default;

        Assert.AreEqual(PageKind.Slide, info.Kind);
        Assert.AreEqual(0, info.Index);
        Assert.AreEqual(string.Empty, info.Label);
        Assert.IsNull(info.Language);
        Assert.IsNull(info.SourceElementRef);
        Assert.AreEqual(new PageInfo(PageKind.Slide, 0, string.Empty), info);
        Assert.AreEqual(new PageInfo(PageKind.Slide, 0, string.Empty).GetHashCode(), info.GetHashCode());
    }

    [TestMethod]
    public void Equality_ComparesEveryFieldOrdinally()
    {
        var info = new PageInfo(PageKind.Slide, 1, "Slide 2", "en-US", "slide:257");

        Assert.AreEqual(new PageInfo(PageKind.Slide, 1, "Slide 2", "en-US", "slide:257"), info);
        Assert.IsTrue(info == new PageInfo(PageKind.Slide, 1, "Slide 2", "en-US", "slide:257"));
        Assert.AreEqual(new PageInfo(PageKind.Slide, 1, "Slide 2", "en-US", "slide:257").GetHashCode(), info.GetHashCode());
        Assert.AreNotEqual(new PageInfo(PageKind.NotesPage, 1, "Slide 2", "en-US", "slide:257"), info);
        Assert.AreNotEqual(new PageInfo(PageKind.Slide, 2, "Slide 2", "en-US", "slide:257"), info);
        Assert.AreNotEqual(new PageInfo(PageKind.Slide, 1, "slide 2", "en-US", "slide:257"), info);
        Assert.AreNotEqual(new PageInfo(PageKind.Slide, 1, "Slide 2", "en-us", "slide:257"), info);
        Assert.AreNotEqual(new PageInfo(PageKind.Slide, 1, "Slide 2", null, "slide:257"), info);
        Assert.AreNotEqual(new PageInfo(PageKind.Slide, 1, "Slide 2", "en-US", "slide:258"), info);
        Assert.AreNotEqual(new PageInfo(PageKind.Slide, 1, "Slide 2", "en-US"), info);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(5)]
    [DataRow(int.MaxValue)]
    public void Constructor_UndefinedKind_Throws(int kind)
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PageInfo((PageKind)kind, 0, string.Empty));

        Assert.AreEqual("kind", error.ParamName);
    }

    [TestMethod]
    public void Constructor_NegativeIndex_Throws()
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PageInfo(PageKind.Slide, -1, string.Empty));

        Assert.AreEqual("index", error.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLabel_Throws()
    {
        ArgumentNullException error = Assert.ThrowsExactly<ArgumentNullException>(() => new PageInfo(PageKind.Slide, 0, null!));

        Assert.AreEqual("label", error.ParamName);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("en_US")]
    [DataRow("0409")]
    [DataRow(" en")]
    [DataRow("en--US")]
    public void Constructor_IllFormedLanguage_Throws(string language)
    {
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => new PageInfo(PageKind.Slide, 0, string.Empty, language));

        Assert.AreEqual("language", error.ParamName);
    }

    [TestMethod]
    [DataRow("en")]
    [DataRow("de-DE")]
    [DataRow("sr-Latn-RS")]
    [DataRow("x-private")]
    [DataRow("i-klingon")]
    public void Constructor_WellFormedLanguage_IsKeptAsGiven(string language)
    {
        Assert.AreEqual(language, new PageInfo(PageKind.Slide, 0, string.Empty, language).Language);
    }

    [TestMethod]
    public void Constructor_EmptySourceElementRef_Throws()
    {
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => new PageInfo(PageKind.Slide, 0, string.Empty, null, string.Empty));

        Assert.AreEqual("sourceElementRef", error.ParamName);
    }

    [TestMethod]
    public void ToString_ListsThePresentFieldsWithTheInvariantCulture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NegativeSign = "~";
            odd.NumberFormat.NumberGroupSeparator = "'";
            CultureInfo.CurrentCulture = odd;

            Assert.AreEqual("Slide 1234 \"Slide 1235\" lang=en-US ref=slide:257", new PageInfo(PageKind.Slide, 1234, "Slide 1235", "en-US", "slide:257").ToString());
            Assert.AreEqual("HandoutPage 0 \"\"", new PageInfo(PageKind.HandoutPage, 0, string.Empty).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
