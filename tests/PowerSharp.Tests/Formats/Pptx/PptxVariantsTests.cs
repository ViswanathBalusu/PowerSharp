// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the six main-part content types of the PPTX family (<see cref="PptxVariants"/>, spec 21 section 5.1, T21.01.01). The expected
/// content types are typed from the table of section 5.1.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-021")]
[Requirement("SR-PPTX-002")]
[Requirement("FR-PPTX-160")]
public sealed class PptxVariantsTests
{
    private static readonly (DocumentFormat Format, string ContentType, PptxVariantRole Role, bool Macros)[] s_table =
    [
        (DocumentFormat.Pptx, "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", PptxVariantRole.Presentation, false),
        (DocumentFormat.Pptm, "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml", PptxVariantRole.Presentation, true),
        (DocumentFormat.Ppsx, "application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml", PptxVariantRole.SlideShow, false),
        (DocumentFormat.Ppsm, "application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml", PptxVariantRole.SlideShow, true),
        (DocumentFormat.Potx, "application/vnd.openxmlformats-officedocument.presentationml.template.main+xml", PptxVariantRole.Template, false),
        (DocumentFormat.Potm, "application/vnd.ms-powerpoint.template.macroEnabled.main+xml", PptxVariantRole.Template, true),
    ];

    [TestMethod]
    public void All_HoldsTheSixVariantsOfSection51InOrder()
    {
        Assert.AreEqual(s_table.Length, PptxVariants.All.Length);
        for (int i = 0; i < s_table.Length; i++)
        {
            Assert.AreEqual(s_table[i].Format, PptxVariants.All[i].Format);
            Assert.AreEqual(s_table[i].ContentType, PptxVariants.All[i].MainContentType);
            Assert.AreEqual(s_table[i].Role, PptxVariants.All[i].Role);
            Assert.AreEqual(s_table[i].Macros, PptxVariants.All[i].IsMacroEnabled);
            Assert.AreEqual(s_table[i].ContentType, PptxVariants.MainContentTypes[i]);
        }
    }

    [TestMethod]
    public void TryGetByFormat_FindsTheSixVariantsOnly()
    {
        foreach ((DocumentFormat format, string contentType, _, _) in s_table)
        {
            Assert.IsTrue(PptxVariants.TryGetByFormat(format, out PptxVariant? variant), format.ToString());
            Assert.AreEqual(contentType, variant.MainContentType);
        }

        // Flat OPC holds any variant and has no content type of its own.
        Assert.IsFalse(PptxVariants.TryGetByFormat(DocumentFormat.PptxFlatXml, out PptxVariant? flat));
        Assert.IsNull(flat);
        Assert.IsFalse(PptxVariants.TryGetByFormat(DocumentFormat.Ppt, out _));
        Assert.IsFalse(PptxVariants.TryGetByFormat(DocumentFormat.Odp, out _));
        Assert.IsFalse(PptxVariants.TryGetByFormat(DocumentFormat.Unknown, out _));
    }

    [TestMethod]
    public void TryGetByContentType_FindsEveryVariantIgnoringCaseParametersAndSpaces()
    {
        foreach ((DocumentFormat format, string contentType, _, _) in s_table)
        {
            string[] spellings = [contentType, contentType.ToUpperInvariant(), contentType + "; charset=utf-8", " \t" + contentType + " ;x=y"];
            foreach (string spelling in spellings)
            {
                Assert.IsTrue(PptxVariants.TryGetByContentType(spelling, out PptxVariant? variant), spelling);
                Assert.AreEqual(format, variant.Format, spelling);
            }
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(";")]
    [DataRow("application/vnd.openxmlformats-officedocument.presentationml.slide+xml")]
    [DataRow("application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml")]
    [DataRow("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")]
    [DataRow("application/vnd.openxmlformats-officedocument.presentationml.presentation")]
    public void TryGetByContentType_ReportsNoVariantForOtherContentTypes(string contentType)
    {
        Assert.IsFalse(PptxVariants.TryGetByContentType(contentType, out PptxVariant? variant));
        Assert.IsNull(variant);
    }

    [TestMethod]
    public void IsPptxFamily_CoversTheSixVariantsAndFlatXml()
    {
        foreach (DocumentFormat format in Enum.GetValues<DocumentFormat>())
        {
            bool expected = format is DocumentFormat.Pptx or DocumentFormat.Pptm or DocumentFormat.Ppsx or DocumentFormat.Ppsm
                or DocumentFormat.Potx or DocumentFormat.Potm or DocumentFormat.PptxFlatXml;
            Assert.AreEqual(expected, PptxVariants.IsPptxFamily(format), format.ToString());
        }
    }

    [TestMethod]
    public void PresentationRow_ListsTheSixMainContentTypes()
    {
        CollectionAssert.AreEqual(
            s_table.Select(static entry => entry.ContentType).ToArray(),
            PptxPartTable.Get(PartKind.Presentation).ContentTypes.ToArray());
        foreach ((DocumentFormat format, string contentType, _, _) in s_table)
        {
            Assert.IsTrue(PptxPartTable.TryGetByContentType(contentType, out PptxPartRow? row), format.ToString());
            Assert.AreEqual(PartKind.Presentation, row.Kind);
        }
    }

    [TestMethod]
    [DataRow("application/xml", "application/xml")]
    [DataRow(" Application/XML ; charset=utf-8", "Application/XML")]
    [DataRow("\timage/png\t", "image/png")]
    [DataRow(";x", "")]
    [DataRow("", "")]
    [DataRow("   ", "")]
    public void MediaTypeOf_CutsParametersAndSpaces(string contentType, string expected)
    {
        Assert.AreEqual(expected, PptxVariants.MediaTypeOf(contentType).ToString());
    }
}
