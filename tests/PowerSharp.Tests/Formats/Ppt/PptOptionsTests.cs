// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Tests of <see cref="PptLoadOptions"/>, <see cref="PptSaveOptions"/> and <see cref="PptClassIds"/> and of the registration of the binary
/// formats in the built-in format table (T22.18.05, IR-PPT-001, IR-PPT-005, FR-PPT-005). The expected defaults, the enumeration values and the
/// class identifier are the literals of spec 22 section 3.3, not values read back from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-PPT-001")]
public sealed class PptOptionsTests
{
    private static readonly DocumentFormat[] s_family = [DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot];

    [TestMethod]
    public void LoadOptionsDefaultsFollowTheSpecification()
    {
        var options = new PptLoadOptions();

        Assert.IsTrue(options.UseRoundTripRecords);
        Assert.IsTrue(options.RecoverMissingCurrentUser);
        Assert.AreEqual(LegacyAnimationMode.PreferExtendedTiming, options.LegacyAnimation);
        Assert.AreEqual(PowerPoint95Handling.Reject, options.PowerPoint95);
        Assert.IsTrue(options.ReportConversion);
        options.Validate();
    }

    [TestMethod]
    public void TheEnumerationsHaveTheValuesOfTheSpecification()
    {
        Assert.AreEqual(0, (int)LegacyAnimationMode.PreferExtendedTiming);
        Assert.AreEqual(1, (int)LegacyAnimationMode.LegacyOnly);
        Assert.AreEqual(2, (int)LegacyAnimationMode.Ignore);
        Assert.AreEqual(0, (int)PowerPoint95Handling.Reject);
        Assert.AreEqual(1, (int)PowerPoint95Handling.ReadBestEffort);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(3)]
    [DataRow(int.MaxValue)]
    public void LoadOptionsRejectAnUndefinedLegacyAnimationMode(int value)
    {
        var options = new PptLoadOptions { LegacyAnimation = (LegacyAnimationMode)value };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual("LegacyAnimation", exception.ParamName);
        StringAssert.Contains(exception.Message, value.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(2)]
    public void LoadOptionsRejectAnUndefinedPowerPoint95Handling(int value)
    {
        var options = new PptLoadOptions { PowerPoint95 = (PowerPoint95Handling)value };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual("PowerPoint95", exception.ParamName);
    }

    [TestMethod]
    public void LoadOptionsAcceptEveryDefinedCombination()
    {
        foreach (LegacyAnimationMode mode in Enum.GetValues<LegacyAnimationMode>())
        {
            foreach (PowerPoint95Handling handling in Enum.GetValues<PowerPoint95Handling>())
            {
                new PptLoadOptions { LegacyAnimation = mode, PowerPoint95 = handling }.Validate();
            }
        }
    }

    [TestMethod]
    public void LoadOptionsWithCopiesLeaveTheOriginalUnchanged()
    {
        var original = new PptLoadOptions();

        PptLoadOptions copy = original with
        {
            UseRoundTripRecords = false,
            RecoverMissingCurrentUser = false,
            LegacyAnimation = LegacyAnimationMode.Ignore,
            PowerPoint95 = PowerPoint95Handling.ReadBestEffort,
            ReportConversion = false,
        };

        Assert.IsTrue(original.UseRoundTripRecords);
        Assert.IsTrue(original.RecoverMissingCurrentUser);
        Assert.AreEqual(LegacyAnimationMode.PreferExtendedTiming, original.LegacyAnimation);
        Assert.AreEqual(PowerPoint95Handling.Reject, original.PowerPoint95);
        Assert.IsTrue(original.ReportConversion);
        Assert.IsFalse(copy.UseRoundTripRecords);
        Assert.IsFalse(copy.RecoverMissingCurrentUser);
        Assert.AreEqual(LegacyAnimationMode.Ignore, copy.LegacyAnimation);
        Assert.AreEqual(PowerPoint95Handling.ReadBestEffort, copy.PowerPoint95);
        Assert.IsFalse(copy.ReportConversion);
        Assert.AreNotEqual(original, copy);
        Assert.AreEqual(
            original,
            copy with
            {
                UseRoundTripRecords = true,
                RecoverMissingCurrentUser = true,
                LegacyAnimation = LegacyAnimationMode.PreferExtendedTiming,
                PowerPoint95 = PowerPoint95Handling.Reject,
                ReportConversion = true,
            });
        copy.Validate();
    }

    [TestMethod]
    public void SaveOptionsDefaultsFollowTheSpecification()
    {
        var options = new PptSaveOptions();

        Assert.AreEqual(new Guid("{64818D10-4F9B-11CF-86EA-00AA00B929E8}"), options.RootStorageClassId);
        Assert.IsTrue(options.WriteRoundTripRecords);
        Assert.IsTrue(options.WriteLegacyAnimation);
        Assert.IsTrue(options.CompressMetafiles);
        Assert.IsTrue(options.CompressEmbeddedStorages);
        Assert.IsTrue(options.WriteThumbnail);
        Assert.IsFalse(options.EmbedFonts);
        Assert.IsFalse(options.PreserveDowngradedOoxml);
        options.Validate();
    }

    [TestMethod]
    [Requirement("FR-PPT-005")]
    public void TheClassIdOfAPresentationIsTheOneOfPowerPoint()
    {
        Assert.AreEqual(new Guid("64818d10-4f9b-11cf-86ea-00aa00b929e8"), PptClassIds.Presentation);
        Assert.AreEqual(PptClassIds.Presentation, PptPackageWriter.DefaultRootClassId);
        Assert.AreEqual(PptClassIds.Presentation, new PptSaveOptions().RootStorageClassId);
    }

    [TestMethod]
    [Requirement("FR-PPT-005")]
    public void SaveOptionsAcceptAnyRootClassIdIncludingNone()
    {
        new PptSaveOptions { RootStorageClassId = Guid.Empty }.Validate();
        new PptSaveOptions { RootStorageClassId = new Guid("00020906-0000-0000-C000-000000000046") }.Validate();
    }

    [TestMethod]
    public void SaveOptionsWithCopiesLeaveTheOriginalUnchanged()
    {
        var original = new PptSaveOptions();
        var other = new Guid("11111111-2222-3333-4444-555555555555");

        PptSaveOptions copy = original with
        {
            RootStorageClassId = other,
            WriteRoundTripRecords = false,
            WriteLegacyAnimation = false,
            CompressMetafiles = false,
            CompressEmbeddedStorages = false,
            WriteThumbnail = false,
            EmbedFonts = true,
            PreserveDowngradedOoxml = true,
        };

        Assert.AreEqual(PptClassIds.Presentation, original.RootStorageClassId);
        Assert.IsTrue(original.WriteRoundTripRecords);
        Assert.IsFalse(original.EmbedFonts);
        Assert.AreEqual(other, copy.RootStorageClassId);
        Assert.IsFalse(copy.WriteRoundTripRecords);
        Assert.IsFalse(copy.WriteLegacyAnimation);
        Assert.IsFalse(copy.CompressMetafiles);
        Assert.IsFalse(copy.CompressEmbeddedStorages);
        Assert.IsFalse(copy.WriteThumbnail);
        Assert.IsTrue(copy.EmbedFonts);
        Assert.IsTrue(copy.PreserveDowngradedOoxml);
        Assert.AreNotEqual(original, copy);
        Assert.AreEqual(
            original,
            copy with
            {
                RootStorageClassId = PptClassIds.Presentation,
                WriteRoundTripRecords = true,
                WriteLegacyAnimation = true,
                CompressMetafiles = true,
                CompressEmbeddedStorages = true,
                WriteThumbnail = true,
                EmbedFonts = false,
                PreserveDowngradedOoxml = false,
            });
        copy.Validate();
    }

    // ---- Registration in the built-in format table (IR-PPT-005) ----

    [TestMethod]
    [Requirement("IR-PPT-005")]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pps)]
    [DataRow(DocumentFormat.Pot)]
    public void TheBuiltInTableServesTheBinaryFormatsWithOneReaderAndWriter(DocumentFormat format)
    {
        IPresentationReader reader = FormatTable.BuiltIn.GetReader(format);
        IPresentationWriter writer = FormatTable.BuiltIn.GetWriter(format);

        CollectionAssert.AreEquivalent(s_family, reader.Formats.ToArray());
        CollectionAssert.AreEquivalent(s_family, writer.Formats.ToArray());
        Assert.AreSame((object)reader, writer);
        Assert.AreSame(FormatTable.BuiltIn.GetReader(DocumentFormat.Ppt), reader);
    }

    [TestMethod]
    [Requirement("IR-PPT-005")]
    public void TheBinaryReaderServesNeitherPowerPoint95NorTheOtherFamilies()
    {
        Assert.ThrowsExactly<UnsupportedFormatException>(() => FormatTable.BuiltIn.GetReader(DocumentFormat.Ppt95));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => FormatTable.BuiltIn.GetWriter(DocumentFormat.Ppt95));

        IPresentationReader ppt = FormatTable.BuiltIn.GetReader(DocumentFormat.Ppt);
        foreach (DocumentFormat other in new[] { DocumentFormat.Pptx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml, DocumentFormat.Odp, DocumentFormat.Fodp })
        {
            Assert.AreNotSame(ppt, FormatTable.BuiltIn.GetReader(other), other.ToString());
            Assert.AreNotSame((object)ppt, FormatTable.BuiltIn.GetWriter(other), other.ToString());
        }
    }

    [TestMethod]
    [Requirement("IR-PPT-005")]
    [DataRow("deck.ppt", DocumentFormat.Ppt)]
    [DataRow("DECK.PPT", DocumentFormat.Ppt)]
    [DataRow("show.pps", DocumentFormat.Pps)]
    [DataRow("Show.PpS", DocumentFormat.Pps)]
    [DataRow("template.pot", DocumentFormat.Pot)]
    [DataRow("C:\\work\\template.POT", DocumentFormat.Pot)]
    [DataRow("dir.pptx/old.ppt", DocumentFormat.Ppt)]
    public void TheExtensionsOfTheBinaryFormatsAreMappedToTheRegisteredReader(string path, DocumentFormat expected)
    {
        DocumentFormat format = FormatTable.FromExtension(path);

        Assert.AreEqual(expected, format);
        CollectionAssert.AreEquivalent(s_family, FormatTable.BuiltIn.GetReader(format).Formats.ToArray());
        CollectionAssert.AreEquivalent(s_family, FormatTable.BuiltIn.GetWriter(format).Formats.ToArray());
    }

    [TestMethod]
    [Requirement("IR-PPT-005")]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pps)]
    [DataRow(DocumentFormat.Pot)]
    public void TheEntryPointsReadTheFormatAndReportThatTheWriterHasNotLanded(DocumentFormat format)
    {
        using var input = new MemoryStream(new Slides.PptDeck().ToFile());
        using (var loaded = Presentation.Load(input, new LoadOptions { Format = format }))
        {
            Assert.AreEqual(format, loaded.SourceFormat);
        }

        using var damaged = new MemoryStream([0x00]);
        Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(damaged, new LoadOptions { Format = format }));

        using var presentation = Presentation.Create();
        using var output = new MemoryStream();
        FeatureNotSupportedException write = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(output, format));
        StringAssert.Contains(write.Message, format.ToString(), StringComparison.Ordinal);
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    [Requirement("IR-PPT-005")]
    public async Task TheAsynchronousEntryPointsBehaveLikeTheOthersAndHonourCancellation()
    {
        IPresentationReader reader = FormatTable.BuiltIn.GetReader(DocumentFormat.Pps);
        IPresentationWriter writer = FormatTable.BuiltIn.GetWriter(DocumentFormat.Pps);
        using var input = new MemoryStream([0x00]);
        using var output = new MemoryStream();
        using var presentation = Presentation.Create();

        await Assert.ThrowsExactlyAsync<CorruptDocumentException>(
            async () => await reader.ReadAsync(input, DocumentFormat.Pps, new LoadOptions(), CancellationToken.None));
        await Assert.ThrowsExactlyAsync<FeatureNotSupportedException>(
            async () => await writer.WriteAsync(presentation, output, DocumentFormat.Pps, new SaveOptions(), CancellationToken.None));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            async () => await reader.ReadAsync(input, DocumentFormat.Pps, new LoadOptions(), cancelled.Token));
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            async () => await writer.WriteAsync(presentation, output, DocumentFormat.Pps, new SaveOptions(), cancelled.Token));
    }

    [TestMethod]
    [Requirement("IR-PPT-005")]
    public void TheBinaryReaderAndWriterRejectAFormatOfAnotherFamily()
    {
        IPresentationReader reader = FormatTable.BuiltIn.GetReader(DocumentFormat.Ppt);
        IPresentationWriter writer = FormatTable.BuiltIn.GetWriter(DocumentFormat.Ppt);
        using var input = new MemoryStream([0x00]);
        using var output = new MemoryStream();
        using var presentation = Presentation.Create();

        ArgumentException read = Assert.ThrowsExactly<ArgumentException>(() => reader.Read(input, DocumentFormat.Pptx, new LoadOptions()));
        ArgumentException write = Assert.ThrowsExactly<ArgumentException>(() => writer.Write(presentation, output, DocumentFormat.Odp, new SaveOptions()));

        Assert.AreEqual("format", read.ParamName);
        Assert.AreEqual("format", write.ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => reader.Read(input, DocumentFormat.Unknown, new LoadOptions()));
        Assert.ThrowsExactly<ArgumentException>(() => reader.Read(input, DocumentFormat.Ppt95, new LoadOptions()));
    }

    [TestMethod]
    [Requirement("IR-PPT-005")]
    public void TheBinaryReaderAndWriterRejectMissingArguments()
    {
        IPresentationReader reader = FormatTable.BuiltIn.GetReader(DocumentFormat.Ppt);
        IPresentationWriter writer = FormatTable.BuiltIn.GetWriter(DocumentFormat.Ppt);
        using var stream = new MemoryStream();
        using var presentation = Presentation.Create();

        Assert.ThrowsExactly<ArgumentNullException>(() => reader.Read(null!, DocumentFormat.Ppt, new LoadOptions()));
        Assert.ThrowsExactly<ArgumentNullException>(() => reader.Read(stream, DocumentFormat.Ppt, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => writer.Write(null!, stream, DocumentFormat.Ppt, new SaveOptions()));
        Assert.ThrowsExactly<ArgumentNullException>(() => writer.Write(presentation, null!, DocumentFormat.Ppt, new SaveOptions()));
        Assert.ThrowsExactly<ArgumentNullException>(() => writer.Write(presentation, stream, DocumentFormat.Ppt, null!));
    }
}
