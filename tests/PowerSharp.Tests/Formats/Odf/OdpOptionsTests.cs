// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of <see cref="OdpLoadOptions"/>, <see cref="OdpSaveOptions"/> and <see cref="OdfEncryptionOptions"/> and of the registration of the
/// ODF formats (T23.01.05, IR-ODP-001, IR-ODP-002, FR-ODP-024). The expected defaults and limits are the literals of spec 23 section 3.3.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ODP-001")]
public sealed class OdpOptionsTests
{
    [TestMethod]
    public void LoadOptionsDefaultsFollowTheSpecification()
    {
        var options = new OdpLoadOptions();

        Assert.IsTrue(options.UseRoundTripMarkers);
        Assert.IsTrue(options.ReadExtensions);
        Assert.AreEqual(UnitlessAngleMode.ByGenerator, options.UnitlessGradientAngles);
        Assert.IsTrue(options.ReportConversion);
        options.Validate();
    }

    [TestMethod]
    public void LoadOptionsRejectAnUndefinedAngleMode()
    {
        var options = new OdpLoadOptions { UnitlessGradientAngles = (UnitlessAngleMode)3 };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual("UnitlessGradientAngles", exception.ParamName);
    }

    [TestMethod]
    public void LoadOptionsWithCopiesLeaveTheOriginalUnchanged()
    {
        var original = new OdpLoadOptions();

        OdpLoadOptions copy = original with { ReadExtensions = false, UnitlessGradientAngles = UnitlessAngleMode.Degrees };

        Assert.IsTrue(original.ReadExtensions);
        Assert.IsFalse(copy.ReadExtensions);
        Assert.AreEqual(UnitlessAngleMode.Degrees, copy.UnitlessGradientAngles);
        Assert.AreNotEqual(original, copy);
        Assert.AreEqual(original, copy with { ReadExtensions = true, UnitlessGradientAngles = UnitlessAngleMode.ByGenerator });
    }

    [TestMethod]
    public void SaveOptionsDefaultsFollowTheSpecification()
    {
        var options = new OdpSaveOptions();

        Assert.AreEqual(OdfVersion.Odf13, options.Version);
        Assert.AreEqual((OdfExtensions)3, options.Extensions);
        Assert.IsTrue(options.Extensions.HasFlag(OdfExtensions.LibreOffice));
        Assert.IsTrue(options.Extensions.HasFlag(OdfExtensions.PowerSharpRoundTrip));
        Assert.IsFalse(options.Flat);
        Assert.IsFalse(options.Template);
        Assert.AreEqual(TableStyleOutput.TemplateAndDirect, options.TableStyles);
        Assert.IsTrue(options.WriteThumbnail);
        Assert.IsTrue(options.WriteObjectReplacements);
        Assert.IsTrue(options.WriteSvgRasterFallback);
        Assert.IsFalse(options.EmbedFonts);
        Assert.IsNotNull(options.Encryption);
        Assert.AreEqual(ConversionLossPolicy.ApproximateAndReport, options.LossPolicy);
        Assert.IsNull(options.ReportCollector);
        options.Validate();
    }

    [TestMethod]
    public void EncryptionDefaultsFollowTheSpecification()
    {
        var options = new OdfEncryptionOptions();

        Assert.AreEqual(OdfCipher.Aes256Cbc, options.Cipher);
        Assert.AreEqual(100_000, options.Pbkdf2Iterations);
        Assert.IsFalse(options.EncryptThumbnail);
        options.Validate();
    }

    [TestMethod]
    [DataRow(9_999, false)]
    [DataRow(10_000, true)]
    [DataRow(10_000_000, true)]
    [DataRow(10_000_001, false)]
    [DataRow(0, false)]
    [DataRow(-1, false)]
    public void EncryptionIterationsMustBeInTheSpecifiedRange(int iterations, bool valid)
    {
        var options = new OdfEncryptionOptions { Pbkdf2Iterations = iterations };

        if (valid)
        {
            options.Validate();
            return;
        }

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);
        Assert.AreEqual("Pbkdf2Iterations", exception.ParamName);
    }

    [TestMethod]
    public void EncryptionRejectsAnUndefinedCipher()
    {
        var options = new OdfEncryptionOptions { Cipher = (OdfCipher)2 };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual("Cipher", exception.ParamName);
    }

    [TestMethod]
    public void GcmNeedsOdf14()
    {
        var gcm = new OdfEncryptionOptions { Cipher = OdfCipher.Aes256Gcm };

        foreach (OdfVersion version in new[] { OdfVersion.Odf12, OdfVersion.Odf13 })
        {
            var rejected = new OdpSaveOptions { Version = version, Encryption = gcm };
            ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(rejected.Validate);
            Assert.AreEqual("Encryption", exception.ParamName);
        }

        new OdpSaveOptions { Version = OdfVersion.Odf14, Encryption = gcm }.Validate();
        new OdpSaveOptions { Version = OdfVersion.Odf12 }.Validate();
    }

    [TestMethod]
    public void FlatAndTemplateAreMutuallyExclusive()
    {
        new OdpSaveOptions { Flat = true }.Validate();
        new OdpSaveOptions { Template = true }.Validate();

        var both = new OdpSaveOptions { Flat = true, Template = true };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(both.Validate);
        Assert.AreEqual("Template", exception.ParamName);
    }

    [TestMethod]
    public void SaveOptionsReportTheInvalidProperty()
    {
        (OdpSaveOptions Options, string Property)[] cases =
        [
            (new OdpSaveOptions { Version = (OdfVersion)3 }, "Version"),
            (new OdpSaveOptions { Extensions = (OdfExtensions)4 }, "Extensions"),
            (new OdpSaveOptions { TableStyles = (TableStyleOutput)2 }, "TableStyles"),
            (new OdpSaveOptions { LossPolicy = (ConversionLossPolicy)3 }, "LossPolicy"),
            (new OdpSaveOptions { Encryption = null! }, "Encryption"),
            (new OdpSaveOptions { Encryption = new OdfEncryptionOptions { Pbkdf2Iterations = 5 } }, "Encryption"),
        ];

        foreach ((OdpSaveOptions options, string property) in cases)
        {
            ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);
            Assert.AreEqual(property, exception.ParamName);
        }
    }

    [TestMethod]
    public void SaveOptionsAcceptEveryLossPolicy()
    {
        foreach (ConversionLossPolicy policy in new[] { ConversionLossPolicy.ApproximateAndReport, ConversionLossPolicy.DropAndReport, ConversionLossPolicy.Fail })
        {
            new OdpSaveOptions { LossPolicy = policy }.Validate();
        }
    }

    [TestMethod]
    public void CopiesOfSaveOptionsShareTheReportCollector()
    {
        var collector = new ConversionReportCollector();
        var original = new OdpSaveOptions { ReportCollector = collector };

        OdpSaveOptions copy = original with { LossPolicy = ConversionLossPolicy.Fail };

        Assert.AreSame(collector, copy.ReportCollector);
        Assert.AreEqual(ConversionLossPolicy.ApproximateAndReport, original.LossPolicy);
        Assert.AreEqual(ConversionLossPolicy.Fail, copy.LossPolicy);
        copy.Validate();
    }

    [TestMethod]
    public void ExtensionsAcceptEveryCombinationOfTheFlags()
    {
        foreach (int value in new[] { 0, 1, 2, 3 })
        {
            new OdpSaveOptions { Extensions = (OdfExtensions)value }.Validate();
        }
    }

    [TestMethod]
    [DataRow(false, false, DocumentFormat.Odp)]
    [DataRow(false, true, DocumentFormat.Otp)]
    [DataRow(true, false, DocumentFormat.Fodp)]
    public void SaveOptionsNameTheFormatTheyWrite(bool flat, bool template, DocumentFormat expected)
    {
        var options = new OdpSaveOptions { Flat = flat, Template = template };

        Assert.AreEqual(expected, options.ToDocumentFormat());
    }

    [TestMethod]
    [Requirement("IR-ODP-002")]
    [DataRow("deck.odp", DocumentFormat.Odp)]
    [DataRow("DECK.ODP", DocumentFormat.Odp)]
    [DataRow("template.otp", DocumentFormat.Otp)]
    [DataRow("flat.fodp", DocumentFormat.Fodp)]
    [DataRow("C:\\work\\flat.FODP", DocumentFormat.Fodp)]
    public void TheExtensionsOfTheOdfFormatsAreMapped(string path, DocumentFormat expected)
    {
        Assert.AreEqual(expected, FormatTable.FromExtension(path));
    }

    [TestMethod]
    [Requirement("IR-ODP-002")]
    [Requirement("FR-ODP-024")]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    [DataRow(DocumentFormat.Fodp)]
    public void TheBuiltInTableServesTheOdfFormats(DocumentFormat format)
    {
        IPresentationReader reader = FormatTable.BuiltIn.GetReader(format);
        IPresentationWriter writer = FormatTable.BuiltIn.GetWriter(format);

        CollectionAssert.AreEquivalent(
            new[] { DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp },
            reader.Formats.ToArray());
        CollectionAssert.AreEquivalent(
            new[] { DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp },
            writer.Formats.ToArray());
    }
}
