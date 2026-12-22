// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Compression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Security;

namespace PowerSharp.Export.Pdf.Tests.Options;

/// <summary>T27.03.01: the defaults, the ranges and the redaction of the option records.</summary>
[TestClass]
public sealed class PdfExportOptionsTests
{
    [TestMethod]
    public void Defaults_AreThoseOfTheSpec()
    {
        var options = new PdfExportOptions();
        options.Validate();

        Assert.AreEqual(PdfVersion.Pdf17, options.Compliance.Version);
        Assert.AreEqual(ExportPageSelection.All, options.Pages);
        Assert.AreEqual(SlidePageLayout.Default, options.Layout);
        Assert.IsNull(options.SlideFrame);
        Assert.IsFalse(options.PagePerBuildStep);
        Assert.IsNull(options.Encryption);
        Assert.IsNull(options.Extension);

        Assert.AreEqual(PdfFontEmbedding.Subset, options.Fonts.Embedding);
        Assert.IsTrue(options.Fonts.EmbedCommonFontsForAscii);
        Assert.IsEmpty(options.Fonts.AdditionalCommonFamilies);
        Assert.AreEqual(RestrictedFontHandling.Outline, options.Fonts.Restricted);
        Assert.AreEqual(SyntheticStyleRendering.TextOperators, options.Fonts.SyntheticStyles);
        Assert.IsTrue(options.Fonts.ColorGlyphs);

        Assert.AreEqual(95, options.Images.JpegQuality);
        Assert.AreEqual(300f, options.Images.SufficientResolution);
        Assert.AreEqual(PdfImageCompression.Auto, options.Images.Compression);
        Assert.IsTrue(options.Images.PassThroughJpeg);
        Assert.IsNull(options.Images.TransparentColor);
        Assert.IsFalse(options.Images.MetafilesAsPng);
        Assert.AreEqual(300f, options.Images.MetafileRasterDpi);
        Assert.AreEqual(300f, options.Images.RasterIslandDpi);
        Assert.IsTrue(options.Images.InvisibleTextOverIslands);

        Assert.AreEqual(PdfStreamCompression.Flate, options.Compression.ContentStreams);
        Assert.AreEqual(CompressionLevel.Optimal, options.Compression.Level);
        Assert.IsTrue(options.Compression.ObjectStreams);
        Assert.AreEqual(100, options.Compression.MaxObjectsPerObjectStream);

        Assert.AreEqual(PdfOutlineMode.SectionsAndSlides, options.Navigation.Outlines);
        Assert.AreEqual("Slide {0}", options.Navigation.OutlineFallbackTitle);
        Assert.IsTrue(options.Navigation.OutlineOpen);
        Assert.IsTrue(options.Navigation.PageLabels);
        Assert.IsTrue(options.Navigation.Links);
        Assert.IsFalse(options.Navigation.NamedDestinations);
        Assert.AreEqual(PdfPageMode.Auto, options.Navigation.PageMode);
        Assert.IsTrue(options.Navigation.DisplayDocTitle);
        Assert.IsFalse(options.Navigation.PageTransitions);
        Assert.IsFalse(options.Navigation.CommentsAsAnnotations);

        Assert.AreEqual(new PdfMetadataOptions { WriteXmp = true }, options.Metadata);
        Assert.IsNull(options.Metadata.Title);
        Assert.IsFalse(options.Metadata.IncludeCustomProperties);
        Assert.AreEqual(
            new PdfAccessibilityOptions { Tagged = true, ActualTextForRtl = true, TagNotesAsAside = true, MathMLForFormulas = true, LayoutAttributes = true },
            options.Accessibility);
        Assert.AreEqual(new PdfAttachmentOptions { EmbedOleData = false, FileAttachmentAnnotations = false }, options.Attachments);

        var encryption = new PdfEncryptionOptions();
        Assert.IsNull(encryption.UserPassword);
        Assert.IsNull(encryption.OwnerPassword);
        Assert.AreEqual(PdfEncryptionAlgorithm.Aes256, encryption.Algorithm);
        Assert.AreEqual(PdfPermissions.All, encryption.Permissions);
        Assert.IsTrue(encryption.EncryptMetadata);
        Assert.IsNull(encryption.Random);
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(1, true)]
    [DataRow(100, true)]
    [DataRow(101, false)]
    public void JpegQuality_Is1To100(int value, bool valid)
    {
        Check(new PdfExportOptions { Images = new PdfImageOptions { JpegQuality = value } }, valid, "JpegQuality");
    }

    [TestMethod]
    [DataRow(35.9f, false)]
    [DataRow(36f, true)]
    [DataRow(2400f, true)]
    [DataRow(2400.5f, false)]
    [DataRow(float.NaN, false)]
    public void SufficientResolution_Is36To2400(float value, bool valid)
    {
        Check(new PdfExportOptions { Images = new PdfImageOptions { SufficientResolution = value } }, valid, "SufficientResolution");
    }

    [TestMethod]
    public void SufficientResolution_CanBeNull()
    {
        Check(new PdfExportOptions { Images = new PdfImageOptions { SufficientResolution = null } }, true, "SufficientResolution");
    }

    [TestMethod]
    [DataRow(71.9f, false)]
    [DataRow(72f, true)]
    [DataRow(1200f, true)]
    [DataRow(1200.5f, false)]
    [DataRow(float.NaN, false)]
    public void RasterResolutions_Are72To1200(float value, bool valid)
    {
        Check(new PdfExportOptions { Images = new PdfImageOptions { MetafileRasterDpi = value } }, valid, "MetafileRasterDpi");
        Check(new PdfExportOptions { Images = new PdfImageOptions { RasterIslandDpi = value } }, valid, "RasterIslandDpi");
    }

    [TestMethod]
    [DataRow(-1, false)]
    [DataRow(0, true)]
    [DataRow(64, true)]
    [DataRow(65, false)]
    public void Tolerance_Is0To64(int value, bool valid)
    {
        Check(new PdfExportOptions { Images = new PdfImageOptions { TransparentColor = new ColorKeyMask(new ColorF(1f, 1f, 1f, 1f), value) } }, valid, "Tolerance");
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(1, true)]
    [DataRow(1000, true)]
    [DataRow(1001, false)]
    public void MaxObjectsPerObjectStream_Is1To1000(int value, bool valid)
    {
        Check(new PdfExportOptions { Compression = new PdfCompressionOptions { MaxObjectsPerObjectStream = value } }, valid, "MaxObjectsPerObjectStream");
    }

    [TestMethod]
    public void UndefinedValues_AreRefusedByName()
    {
        Check(new PdfExportOptions { Compliance = new PdfCompliance((PdfVersion)99) }, false, "Version");
        Check(new PdfExportOptions { Fonts = new PdfFontOptions { Embedding = (PdfFontEmbedding)9 } }, false, "Embedding");
        Check(new PdfExportOptions { Fonts = new PdfFontOptions { AdditionalCommonFamilies = ["Aptos", " "] } }, false, "AdditionalCommonFamilies");
        Check(new PdfExportOptions { Images = new PdfImageOptions { Compression = (PdfImageCompression)9 } }, false, "Compression");
        Check(new PdfExportOptions { Compression = new PdfCompressionOptions { Level = (CompressionLevel)9 } }, false, "Level");
        Check(new PdfExportOptions { Navigation = new PdfNavigationOptions { PageMode = (PdfPageMode)9 } }, false, "PageMode");
        Check(new PdfExportOptions { Navigation = new PdfNavigationOptions { OutlineFallbackTitle = null! } }, false, "OutlineFallbackTitle");
        Check(new PdfExportOptions { Encryption = new PdfEncryptionOptions { Algorithm = (PdfEncryptionAlgorithm)9 } }, false, "Algorithm");
        Check(new PdfExportOptions { Metadata = new PdfMetadataOptions { Language = "not a tag" } }, false, "Language");
        Check(new PdfExportOptions { Images = null! }, false, "Images");
        Check(new PdfExportOptions { Rendering = new RenderOptions { PageLayout = new HandoutPageLayout() } }, false, "PageLayout");
    }

    [TestMethod]
    public void ToString_NeverShowsPasswords()
    {
        using var user = SecretValue.FromChars("open-sesame");
        using var owner = SecretValue.FromChars("owner-secret");
        var encryption = new PdfEncryptionOptions { UserPassword = user, OwnerPassword = owner, Random = static bytes => bytes.Clear() };
        string own = encryption.ToString();
        string outer = new PdfExportOptions { Encryption = encryption }.ToString();

        Assert.AreEqual(
            "PdfEncryptionOptions { UserPassword = ***, OwnerPassword = ***, Algorithm = Aes256, Permissions = " + PdfPermissions.All + ", EncryptMetadata = True, Random = custom }",
            own);
        Assert.Contains("UserPassword = ***", outer);
        Assert.DoesNotContain("sesame", outer);
        Assert.DoesNotContain("secret", outer);

        // The text is the same without a password, so it does not say whether there is one.
        Assert.AreEqual(own, (encryption with { UserPassword = null, OwnerPassword = null }).ToString());
    }

    private static void Check(PdfExportOptions options, bool valid, string property)
    {
        if (valid)
        {
            options.Validate();
        }
        else
        {
            ArgumentException exception = Assert.Throws<ArgumentException>(options.Validate);
            Assert.AreEqual(property, exception.ParamName);
        }
    }
}
