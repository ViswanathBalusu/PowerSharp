// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt;

namespace PowerSharp.Tests.OutOfScope;

/// <summary>
/// Tests of the behaviour of the out-of-scope formats at the format layer (T37.01.03, FR-CMP-002, FR-CMP-003, FR-CMP-011): there is no SWF member
/// and no PowerPoint 95 writer, saving to <c>.swf</c> and as PowerPoint 95 fails with <see cref="UnsupportedFormatException"/> and the alternatives of
/// the register, and a PowerPoint 95 file fails to load the same way. The expected texts are the register's wording written out here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CMP-002")]
[Requirement("FR-CMP-003")]
[Requirement("FR-CMP-011")]
public sealed class FormatBehaviourTests
{
    private const string SwfAlternatives = "Alternatives: HTML5 export with animations and transitions; animated GIF and frame sequences; PDF.";

    private const string Ppt95Alternatives = "Alternatives: PPT 97\u20132003; PPTX.";

    // ---- the formats ----

    [TestMethod]
    public void DocumentFormat_HasNoSwfMember()
    {
        string[] names = Enum.GetNames<DocumentFormat>();

        Assert.IsFalse(names.Any(static name => name.Contains("Swf", StringComparison.OrdinalIgnoreCase) || name.Contains("Flash", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public void BuiltIn_NoWriterListsPowerPoint95OrAnyFormatOfAnotherName()
    {
        foreach (IPresentationWriter writer in FormatTable.BuiltIn.Writers)
        {
            CollectionAssert.DoesNotContain(writer.Formats.ToArray(), DocumentFormat.Ppt95);
            CollectionAssert.DoesNotContain(writer.Formats.ToArray(), DocumentFormat.Unknown);
        }
    }

    [TestMethod]
    public void BuiltIn_NoReaderListsPowerPoint95()
    {
        foreach (IPresentationReader reader in FormatTable.BuiltIn.Readers)
        {
            CollectionAssert.DoesNotContain(reader.Formats.ToArray(), DocumentFormat.Ppt95);
        }
    }

    [TestMethod]
    [DataRow(".swf")]
    [DataRow(".SWF")]
    [DataRow("deck.swf")]
    public void FromExtension_Swf_IsUnknown(string path)
    {
        Assert.AreEqual(DocumentFormat.Unknown, FormatTable.FromExtension(path));
    }

    // ---- saving ----

    [TestMethod]
    public void Save_SwfFile_ThrowsUnsupportedFormatWithPsa3701AndTheAlternatives()
    {
        using var directory = new TestTempDirectory();
        string path = directory.GetPath("deck.swf");
        using var presentation = Presentation.Create();

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(path));

        Assert.AreEqual("PSA3701", thrown.Code.ToString());
        StringAssert.StartsWith(thrown.Message, "Cannot save 'deck.swf': SWF export is out of scope");
        StringAssert.EndsWith(thrown.Message, SwfAlternatives);
        Assert.IsFalse(File.Exists(path));
        Assert.AreEqual(0, Directory.GetFileSystemEntries(directory.Path).Length, "no temporary file is left behind");
    }

    [TestMethod]
    public void Save_SwfFileNextToAnExistingFile_LeavesItUnchanged()
    {
        using var directory = new TestTempDirectory();
        string existing = directory.WriteAllText("deck.swf", "old");
        using var presentation = Presentation.Create();

        Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(existing));

        Assert.AreEqual("old", File.ReadAllText(existing));
    }

    [TestMethod]
    public void Save_PowerPoint95ToAStream_ThrowsUnsupportedFormatWithTheAlternatives()
    {
        using var presentation = Presentation.Create();
        using var stream = new MemoryStream();

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(stream, DocumentFormat.Ppt95));

        Assert.AreEqual("PSA2102", thrown.Code.ToString());
        StringAssert.Contains(thrown.Message, "PowerPoint 95 write is out of scope");
        StringAssert.EndsWith(thrown.Message, Ppt95Alternatives);
        Assert.AreEqual(0L, stream.Length);
    }

    [TestMethod]
    public async Task SaveAsync_PowerPoint95_ThrowsUnsupportedFormatWithTheAlternatives()
    {
        using var presentation = Presentation.Create();
        using var stream = new MemoryStream();

        UnsupportedFormatException thrown = await Assert.ThrowsExactlyAsync<UnsupportedFormatException>(
            async () => await presentation.SaveAsync(stream, DocumentFormat.Ppt95));

        StringAssert.EndsWith(thrown.Message, Ppt95Alternatives);
    }

    // ---- loading ----

    [TestMethod]
    public void Load_PowerPoint95Format_ThrowsUnsupportedFormatWithTheAlternatives()
    {
        using var stream = new MemoryStream([1, 2, 3]);

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => Presentation.Load(stream, new LoadOptions { Format = DocumentFormat.Ppt95 }));

        Assert.AreEqual("PSA3102", thrown.Code.ToString());
        StringAssert.Contains(thrown.Message, "PowerPoint 95 files are out of scope");
        StringAssert.EndsWith(thrown.Message, Ppt95Alternatives);
    }

    [TestMethod]
    public async Task LoadAsync_PowerPoint95Format_ThrowsUnsupportedFormatWithTheAlternatives()
    {
        using var stream = new MemoryStream([1, 2, 3]);

        UnsupportedFormatException thrown = await Assert.ThrowsExactlyAsync<UnsupportedFormatException>(
            async () => await Presentation.LoadAsync(stream, new LoadOptions { Format = DocumentFormat.Ppt95 }));

        StringAssert.EndsWith(thrown.Message, Ppt95Alternatives);
    }

    [TestMethod]
    public void PptReaderOpen_PowerPoint95File_FailsWithPS2218AndTheAlternatives()
    {
        byte[] file = SyntheticPpt.Cfb(SyntheticPpt.PowerPoint95Stream(100), currentUser: null);
        using var stream = new MemoryStream(file);
        using OperationScope scope = SyntheticPpt.Scope(out CollectingDiagnosticsSink sink);

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => PptReader.Open(stream, "old.ppt", new PptLoadOptions(), scope));

        Assert.AreEqual("PS2218", thrown.Code.Value);
        StringAssert.Contains(thrown.Message, "The presentation was saved by PowerPoint 95.");
        StringAssert.EndsWith(thrown.Message, ". " + Ppt95Alternatives);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(thrown.Message, sink.Diagnostics[0].Message);
    }

    [TestMethod]
    public void PptReaderOpen_PowerPoint95FileWithReadBestEffort_StillNamesTheAlternatives()
    {
        byte[] file = SyntheticPpt.Cfb(SyntheticPpt.PowerPoint95Stream(100), currentUser: null);
        using var stream = new MemoryStream(file);
        using OperationScope scope = SyntheticPpt.Scope(out _);

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => PptReader.Open(stream, "old.ppt", new PptLoadOptions { PowerPoint95 = PowerPoint95Handling.ReadBestEffort }, scope));

        Assert.AreEqual("PS2218", thrown.Code.Value);
        StringAssert.Contains(thrown.Message, "best-effort read of PowerPoint 95 is not implemented");
        StringAssert.EndsWith(thrown.Message, Ppt95Alternatives);
    }

    [TestMethod]
    public void PptReaderOpen_PowerPoint4File_KeepsItsOwnMessageWithoutRegisterAlternatives()
    {
        byte[] file = SyntheticPpt.Cfb(new byte[300], currentUser: null);
        using var stream = new MemoryStream(file);
        using OperationScope scope = SyntheticPpt.Scope(out _);

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => PptReader.Open(stream, null, new PptLoadOptions(), scope));

        StringAssert.Contains(thrown.Message, "PowerPoint 4.0 or older");
        Assert.DoesNotContain("Alternatives", thrown.Message);
    }

    [TestMethod]
    public void Inspect_PowerPoint95File_ReportsTheFormatWithoutThrowing()
    {
        byte[] file = SyntheticPpt.Cfb(SyntheticPpt.PowerPoint95Stream(100), currentUser: null);
        using var stream = new MemoryStream(file);

        PresentationInfo info = Presentation.Inspect(stream);

        Assert.AreEqual(DocumentFormat.Ppt95, info.Format);
    }
}
