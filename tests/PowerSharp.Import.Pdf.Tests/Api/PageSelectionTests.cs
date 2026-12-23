// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Api;

/// <summary>Tests of <see cref="PageSelection"/> and <see cref="PdfImportOptions.Validate"/> (T31.19.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-271")]
public sealed class PageSelectionTests
{
    private static IReadOnlyList<int> Resolve(PageSelection selection, int count, int most = 100)
    {
        var context = new PdfOpenContext(new PdfImportLimits { MaxPages = most });
        return selection.Resolve(count, context.Guard, context.Limits[PdfLimitKind.MaxPages]);
    }

    [TestMethod]
    [DataRow("1-3,5,9-", "1 2 3 5 9 10", "1-3,5,9-")]
    [DataRow("4,2,4,1-2", "4 2 4 1 2", "4,2,4,1-2")]
    [DataRow(" 3 , 2 - 2 , 10 - ", "3 2 10", "3,2,10-")]
    [DataRow("1-", "1 2 3 4 5 6 7 8 9 10", "1-")]
    public void Parse_KeepsTheOrderAndRepeatedPages(string text, string pages, string canonical)
    {
        var selection = PageSelection.Parse(text);
        Assert.AreEqual(pages, string.Join(' ', Resolve(selection, 10).Select(static index => index + 1)));
        Assert.AreEqual(canonical, selection.ToString());
        Assert.AreEqual(selection, PageSelection.Parse(canonical));
        Assert.AreEqual(selection.GetHashCode(), PageSelection.Parse(canonical).GetHashCode());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("1,,2")]
    [DataRow("1,")]
    [DataRow("0")]
    [DataRow("0-3")]
    [DataRow("-1")]
    [DataRow("-")]
    [DataRow("3--4")]
    [DataRow("3-2")]
    [DataRow("1-2-3")]
    [DataRow("+1")]
    [DataRow("1.5")]
    [DataRow("a")]
    [DataRow("99999999999")]
    [DataRow("1;2")]
    public void Parse_RejectsMalformedItems(string text)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => PageSelection.Parse(text));
    }

    [TestMethod]
    public void Parse_RejectsNull()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => PageSelection.Parse(null!));
    }

    [TestMethod]
    [DataRow("11")]
    [DataRow("1-11")]
    [DataRow("11-")]
    [DataRow("1-2147483647")]
    public void Resolve_RejectsPagesBeyondTheEnd(string text)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => Resolve(PageSelection.Parse(text), 10));
    }

    [TestMethod]
    public void Resolve_IsBounded()
    {
        Assert.HasCount(20, Resolve(PageSelection.Parse("1-,1-"), 10, 20));
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(static () => Resolve(PageSelection.Parse("1-,1-"), 10, 19));
        Assert.AreEqual("PdfImportLimits.MaxPages", exception.LimitId.Name);
    }

    [TestMethod]
    public void All_IsEveryPage()
    {
        Assert.HasCount(3, Resolve(PageSelection.All, 3));
        Assert.IsEmpty(Resolve(PageSelection.All, 0));
        Assert.IsTrue(PageSelection.All == PageSelection.Parse("1-"));
        Assert.IsTrue(PageSelection.All != PageSelection.Parse("1"));
    }

    [TestMethod]
    public void TheDefaultOptions_AreValid()
    {
        PdfImportOptions.Default.Validate();
        using var password = PowerSharp.Security.SecretValue.FromChars("secret");
        string text = new PdfImportOptions { Password = password }.ToString();
        Assert.DoesNotContain("secret", text);
        Assert.Contains("***", text);
    }

    [TestMethod]
    public void Validate_RejectsValuesThatAnOptionCannotHave()
    {
        PdfImportOptions[] invalid =
        [
            new() { Mode = (PdfImportMode)9 },
            new() { Pages = null! },
            new() { InsertAt = -1 },
            new() { Fit = (PageFit)9 },
            new() { PageBox = (PdfPageBox)9 },
            new() { Annotations = (PdfAnnotationPolicy)9 },
            new() { Permissions = (PdfPermissionPolicy)9 },
            new() { MaxShapesPerSlide = 0 },
            new() { Picture = null! },
            new() { Picture = new PagePictureOptions(0) },
            new() { Picture = new PagePictureOptions(2401) },
            new() { Picture = new PagePictureOptions(Format: (PagePictureFormat)9) },
            new() { Picture = new PagePictureOptions(JpegQuality: 0) },
            new() { Picture = new PagePictureOptions(JpegQuality: 101) },
            new() { Picture = new PagePictureOptions(MaxPixels: 0) },
            new() { Fonts = null! },
            new() { Limits = null! },
            new() { Diagnostics = null! },
        ];
        for (int i = 0; i < invalid.Length; i++)
        {
            _ = Assert.Throws<ArgumentException>(invalid[i].Validate, $"The options {i}.");
        }
    }
}
