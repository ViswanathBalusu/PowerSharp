// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// <see cref="PackageWriteOptions"/> (T06.09.06, FR-PKG-480, FR-PKG-481): the members and their defaults of the spec 06 section 3.3 listing,
/// the rejection of levels outside 0 to 9 and of timestamps outside the DOS range, and the mapping to the ZIP writer, checked on archives
/// that <see cref="ZipArchive"/> reads back.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-480")]
[Requirement("FR-PKG-481")]
public sealed class PackageWriteOptionsTests
{
    private static readonly string[] s_conformanceNames = ["Transitional", "Strict"];

    private static byte[] CompressibleContent()
    {
        var builder = new StringBuilder();
        for (int i = 0; i < 400; i++)
        {
            builder.Append("<a:p>slide text</a:p>");
        }

        return Encoding.ASCII.GetBytes(builder.ToString());
    }

    private static byte[] WriteArchive(PackageWriteOptions options, string name, byte[] content)
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();
        using (var writer = new DeterministicZipWriter(output, options.ToZipWriteOptions(), scope))
        {
            using (Stream entry = writer.CreateEntry(name))
            {
                entry.Write(content);
            }

            writer.Finish();
        }

        return output.ToArray();
    }

    [TestMethod]
    public void Defaults_FollowTheSpecificationListing()
    {
        var options = new PackageWriteOptions();

        Assert.AreEqual(6, options.CompressionLevel);
        Assert.AreEqual(Zip64Mode.IfNecessary, options.Zip64);
        Assert.AreEqual(ZipWriteMode.Buffered, options.WriteMode);
        Assert.AreEqual(IncompressibleContentPolicy.Store, options.IncompressibleContent);
        Assert.AreEqual(new DateTime(1980, 1, 1), options.EntryTimestamp);
        Assert.IsTrue(options.CopyUnchangedPartsVerbatim);
        Assert.IsFalse(options.ForceRecompress);
        Assert.AreEqual(ConformanceClass.Transitional, options.Conformance);
        options.Validate();
    }

    [TestMethod]
    public void Conformance_HasTheTwoClassesOfTheSpecification()
    {
        CollectionAssert.AreEqual(s_conformanceNames, Enum.GetNames<ConformanceClass>());
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(9)]
    public void Validate_LevelInRange_IsAccepted(int level)
    {
        new PackageWriteOptions { CompressionLevel = level }.Validate();
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(10)]
    [DataRow(int.MinValue)]
    [DataRow(int.MaxValue)]
    public void Validate_LevelOutOfRange_IsRejectedWithTheProperty(int level)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new PackageWriteOptions { CompressionLevel = level }.Validate());

        Assert.AreEqual("CompressionLevel", exception.ParamName);
    }

    [TestMethod]
    public void Validate_TimestampsAtTheEdgesOfTheDosRange_AreAccepted()
    {
        new PackageWriteOptions { EntryTimestamp = new DateTime(1980, 1, 1, 0, 0, 0) }.Validate();
        new PackageWriteOptions { EntryTimestamp = new DateTime(2107, 12, 31, 23, 59, 58) }.Validate();
        new PackageWriteOptions { EntryTimestamp = new DateTime(2107, 12, 31, 23, 59, 59) }.Validate();
    }

    [TestMethod]
    public void Validate_TimestampsOutsideTheDosRange_AreRejectedWithTheProperty()
    {
        DateTime[] outside =
        [
            new(1979, 12, 31, 23, 59, 59),
            new(1970, 1, 1),
            DateTime.MinValue,
            new(2108, 1, 1, 0, 0, 0),
            DateTime.MaxValue,
        ];

        foreach (DateTime timestamp in outside)
        {
            ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new PackageWriteOptions { EntryTimestamp = timestamp }.Validate());

            Assert.AreEqual("EntryTimestamp", exception.ParamName, timestamp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Validate_UndefinedEnumerationMembers_AreRejectedWithTheProperty()
    {
        Assert.AreEqual("Zip64", Assert.ThrowsExactly<ArgumentException>(() => new PackageWriteOptions { Zip64 = (Zip64Mode)9 }.Validate()).ParamName);
        Assert.AreEqual("WriteMode", Assert.ThrowsExactly<ArgumentException>(() => new PackageWriteOptions { WriteMode = (ZipWriteMode)9 }.Validate()).ParamName);
        Assert.AreEqual("IncompressibleContent", Assert.ThrowsExactly<ArgumentException>(() => new PackageWriteOptions { IncompressibleContent = (IncompressibleContentPolicy)9 }.Validate()).ParamName);
        Assert.AreEqual("Conformance", Assert.ThrowsExactly<ArgumentException>(() => new PackageWriteOptions { Conformance = (ConformanceClass)9 }.Validate()).ParamName);
    }

    [TestMethod]
    public void ToZipWriteOptions_Defaults_EqualTheZipDefaults()
    {
        Assert.AreEqual(ZipWriteOptions.Default, new PackageWriteOptions().ToZipWriteOptions());
    }

    [TestMethod]
    public void ToZipWriteOptions_MapsEveryZipMemberOneToOne()
    {
        var options = new PackageWriteOptions
        {
            CompressionLevel = 9,
            Zip64 = Zip64Mode.Always,
            WriteMode = ZipWriteMode.Streaming,
            IncompressibleContent = IncompressibleContentPolicy.Compress,
            EntryTimestamp = new DateTime(2024, 6, 15, 13, 45, 30),
        };

        var zip = options.ToZipWriteOptions();

        Assert.AreEqual(9, zip.CompressionLevel);
        Assert.AreEqual(Zip64Mode.Always, zip.Zip64);
        Assert.AreEqual(ZipWriteMode.Streaming, zip.Mode);
        Assert.AreEqual(IncompressibleContentPolicy.Compress, zip.IncompressibleContent);
        Assert.AreEqual(new DateTime(2024, 6, 15, 13, 45, 30), zip.EntryTimestamp);
        Assert.AreSame(BlobStoreOptions.Default, zip.TemporaryStorage);
        zip.Validate();
    }

    [TestMethod]
    public void ToZipWriteOptions_InvalidOptions_Throw()
    {
        Assert.AreEqual("CompressionLevel", Assert.ThrowsExactly<ArgumentException>(() => new PackageWriteOptions { CompressionLevel = 10 }.ToZipWriteOptions()).ParamName);
    }

    [TestMethod]
    public void ShouldCopyUnchangedPartsVerbatim_ForceRecompressOverridesTheCopy()
    {
        Assert.IsTrue(new PackageWriteOptions().ShouldCopyUnchangedPartsVerbatim);
        Assert.IsFalse(new PackageWriteOptions { CopyUnchangedPartsVerbatim = false }.ShouldCopyUnchangedPartsVerbatim);
        Assert.IsFalse(new PackageWriteOptions { ForceRecompress = true }.ShouldCopyUnchangedPartsVerbatim);
        Assert.IsFalse(new PackageWriteOptions { CopyUnchangedPartsVerbatim = false, ForceRecompress = true }.ShouldCopyUnchangedPartsVerbatim);
    }

    [TestMethod]
    public void Records_CompareByValue()
    {
        Assert.AreEqual(new PackageWriteOptions(), new PackageWriteOptions());
        Assert.AreNotEqual(new PackageWriteOptions(), new PackageWriteOptions { Conformance = ConformanceClass.Strict });
        Assert.AreNotEqual(new PackageWriteOptions(), new PackageWriteOptions { ForceRecompress = true });
    }

    [TestMethod]
    public void MappedOptions_LevelZeroWritesStoredEntries_AndLevelNineDeflates()
    {
        byte[] content = CompressibleContent();

        using var stored = new ZipArchive(new MemoryStream(WriteArchive(new PackageWriteOptions { CompressionLevel = 0 }, "ppt/slides/slide1.xml", content)));
        using var deflated = new ZipArchive(new MemoryStream(WriteArchive(new PackageWriteOptions { CompressionLevel = 9 }, "ppt/slides/slide1.xml", content)));

        ZipArchiveEntry storedEntry = stored.Entries.Single();
        ZipArchiveEntry deflatedEntry = deflated.Entries.Single();
        Assert.AreEqual(content.Length, storedEntry.Length);
        Assert.AreEqual(content.Length, storedEntry.CompressedLength, "Level 0 stores the bytes.");
        Assert.AreEqual(content.Length, deflatedEntry.Length);
        Assert.IsLessThan(content.Length / 4, deflatedEntry.CompressedLength, "Level 9 deflates repetitive XML well below a quarter of its size.");
    }

    [TestMethod]
    public void MappedOptions_EntryTimestamp_IsWrittenToEveryEntry()
    {
        var options = new PackageWriteOptions { EntryTimestamp = new DateTime(2031, 3, 9, 17, 22, 40) };

        using var archive = new ZipArchive(new MemoryStream(WriteArchive(options, "a.xml", [1, 2, 3])));

        Assert.AreEqual(new DateTime(2031, 3, 9, 17, 22, 40), archive.Entries.Single().LastWriteTime.DateTime);
    }

    [TestMethod]
    public void MappedOptions_StreamingMode_SetsTheDataDescriptorBit()
    {
        byte[] buffered = WriteArchive(new PackageWriteOptions(), "a.xml", [1, 2, 3]);
        byte[] streaming = WriteArchive(new PackageWriteOptions { WriteMode = ZipWriteMode.Streaming }, "a.xml", [1, 2, 3]);

        // General-purpose flags sit at offset 6 of the first local header; bit 3 announces a data descriptor (APPNOTE 4.4.4).
        Assert.AreEqual(0, buffered[6] & 0x08);
        Assert.AreEqual(0x08, streaming[6] & 0x08);
    }

    [TestMethod]
    public void MappedOptions_Zip64Always_WritesTheZip64EndRecord()
    {
        byte[] archive = WriteArchive(new PackageWriteOptions { Zip64 = Zip64Mode.Always }, "a.xml", [1, 2, 3]);
        byte[] ifNecessary = WriteArchive(new PackageWriteOptions(), "a.xml", [1, 2, 3]);

        // The Zip64 end of central directory record signature is 50 4B 06 06 (APPNOTE 4.3.14).
        byte[] signature = [0x50, 0x4B, 0x06, 0x06];
        Assert.IsTrue(archive.AsSpan().IndexOf(signature) >= 0);
        Assert.IsTrue(ifNecessary.AsSpan().IndexOf(signature) < 0);
    }
}
