// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Rc4;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Ole;
using PowerSharp.Tests.Pictures;
using PowerSharp.Tests.Security.Rc4;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Tests of <see cref="PptEncryptionStage"/> (T22.20.06, FR-PPT-340): a written file with a password opens with it and not without it, and has no plaintext.</summary>
[TestClass]
public sealed class PptEncryptionStageTests
{
    private const string Password = "test-only";
    private const string Secret = "Nobody may read this";
    private const string Code = "Attribute VB_Name = \"Module1\"\r\nSub Hello()\r\nEnd Sub\r\n";

    [TestMethod]
    [DataRow(40)]
    [DataRow(128)]
    public void Write_WithAPassword_IsReadBackWithIt(int bits)
    {
        using Presentation presentation = CreateDeck();
        SetPassword(presentation, bits);

        byte[] file = Write(presentation, out string[] codes);

        WrittenRecord.AreEqual(codes, "PS3201");
        using Presentation read = Load(file, Password);
        OleObjectFrame before = presentation.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();
        OleObjectFrame after = read.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();
        Assert.AreEqual(Secret, after.AltText);
        CollectionAssert.AreEqual(ReadPicture(before), ReadPicture(after));
        CollectionAssert.AreEqual(ReadData(before), ReadData(after));
        Assert.AreEqual(Code, read.VbaProject!.Modules.Single().SourceCode);
    }

    [TestMethod]
    public void Load_WithAWrongPasswordOrWithoutOne_Throws()
    {
        using Presentation presentation = CreateDeck();
        SetPassword(presentation, 128);

        byte[] file = Write(presentation, out _);

        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => Load(file, "other"));
        _ = Assert.Throws<PowerSharpException>(() => Load(file, null));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Write_DocumentProperties_AreEncryptedWhenAskedFor(bool isEncrypted)
    {
        using Presentation presentation = CreateDeck();
        SetPassword(presentation, 128);
        presentation.Security.EncryptDocumentProperties = isEncrypted;

        byte[] file = Write(presentation, out _);

        using Presentation read = Load(file, Password);
        Assert.AreEqual("The title", read.Properties.Core.Title);
        using CompoundFile compound = Open(file);
        Assert.AreEqual(isEncrypted, compound.Root.GetStream(EncryptedSummaryStream.StreamName) is not null);
        Assert.AreEqual(!isEncrypted, compound.Root.GetStream(PptStreamSet.SummaryInformationName) is not null);
        Assert.IsNotNull(compound.Root.GetStream(PptStreamSet.DocumentSummaryInformationName));
        Assert.AreEqual(!isEncrypted, Contains(file, Encoding.Unicode.GetBytes("The title")) || Contains(file, Encoding.Latin1.GetBytes("The title")));
    }

    [TestMethod]
    public void Load_EncryptedDeckOfPowerPoint_HasThePicturesOfItsTwin()
    {
        PptRc4FixtureTests.Fixture[] fixtures = [.. PptRc4FixtureTests.Manifested()];
        using Presentation twin = Load(fixtures.Single(static fixture => fixture.Password is null).Bytes, null);
        string[] expected = Describe(twin);
        Assert.IsTrue(expected.Any(static line => line.StartsWith("image", StringComparison.Ordinal)));

        foreach (PptRc4FixtureTests.Fixture fixture in fixtures.Where(static fixture => fixture.Password is not null))
        {
            using Presentation read = Load(fixture.Bytes, fixture.Password);

            CollectionAssert.AreEqual(expected, Describe(read), fixture.File + "\n" + string.Join('\n', Describe(read)));
        }
    }

    [TestMethod]
    [Requirement("FR-SEC-008")]
    public void Load_EncryptedDeckOfPowerPoint_IsEncryptedAgainWhenItIsSaved()
    {
        PptRc4FixtureTests.Fixture[] fixtures = [.. PptRc4FixtureTests.Manifested()];
        foreach (PptRc4FixtureTests.Fixture fixture in fixtures)
        {
            using Presentation read = Load(fixture.Bytes, fixture.Password);
            Assert.AreEqual(fixture.Password is not null, read.Security.HasPassword, fixture.File);
            Assert.AreEqual(fixture.Password is null ? null : EncryptionKind.Rc4CryptoApi, read.Security.Encryption?.Kind, fixture.File);
            if (fixture.Password is null)
            {
                continue;
            }

            byte[] ppt = Write(read, out string[] codes);
            Assert.Contains("PS3201", codes);
            using var pptx = new MemoryStream();
            read.Save(pptx, DocumentFormat.Pptx);
            foreach (byte[] saved in (byte[][])[ppt, pptx.ToArray()])
            {
                _ = Assert.Throws<PowerSharpException>(() => Load(saved, null), fixture.File);
                using Presentation again = Load(saved, fixture.Password);
                Assert.AreEqual(read.Properties.Core.Title, again.Properties.Core.Title);
                Assert.IsTrue(again.Security.HasPassword);
                Assert.AreEqual(ReferenceEquals(saved, ppt) ? EncryptionKind.Rc4CryptoApi : EncryptionKind.Agile, again.Security.Encryption!.Kind);
            }

            read.Security.RemovePassword();
            using var plain = new MemoryStream();
            read.Save(plain, DocumentFormat.Pptx);
            using Presentation open = Load(plain.ToArray(), null);
            Assert.IsFalse(open.Security.HasPassword);
        }
    }

    [TestMethod]
    public void Write_WithAPassword_LeavesNoContentInPlaintext()
    {
        using Presentation presentation = CreateDeck();
        byte[] text = Encoding.Unicode.GetBytes(Secret);
        var uncompressed = new PptSaveOptions { CompressEmbeddedStorages = false };
        byte[] data = ReadPicture(presentation.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single())[^64..];
        byte[] plain = Write(presentation, out string[] codes, uncompressed);
        Assert.IsEmpty(codes);
        Assert.IsTrue(Contains(plain, text));
        Assert.IsTrue(Contains(plain, data));
        SetPassword(presentation, 128);

        byte[] file = Write(presentation, out _, uncompressed);

        Assert.IsFalse(Contains(file, text));
        Assert.IsFalse(Contains(file, data));
    }

    [TestMethod]
    public void Write_AfterThePasswordIsRemoved_IsNotEncrypted()
    {
        using Presentation presentation = CreateDeck();
        byte[] expected = Write(presentation, out _);
        SetPassword(presentation, 128);
        byte[] encrypted = Write(presentation, out _);
        presentation.Security.RemovePassword();

        byte[] actual = Write(presentation, out string[] codes);

        Assert.IsEmpty(codes);
        CollectionAssert.AreEqual(expected, actual);
        CollectionAssert.AreNotEqual(expected, encrypted);
    }

    private static string[] Describe(Presentation presentation)
    {
        return
        [
            "title " + presentation.Properties.Core.Title,
            .. presentation.Images.Select(static image => "image " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image.ReadAllBytes().Span))),
            .. presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).Select(static shape => shape.Kind + " " + shape.Name),
        ];
    }

    private static Presentation CreateDeck()
    {
        var presentation = Presentation.Create();
        presentation.Properties.Core.Title = "The title";
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        byte[] storage = ObjectRecords.Cfb(new Guid("00020820-0000-0000-C000-000000000046"), ("Workbook", [1, 2, 3, 4, 5, 6, 7, 8]));
        OleObjectFrame frame = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(storage, "book.xls"), PictureDeck.Box(914_400, 914_400, 1_828_800, 914_400));
        frame.AltText = Secret;
        presentation.EnsureVbaProject().Modules.AddStandardModule("Module1").SourceCode = Code;
        return presentation;
    }

    private static void SetPassword(Presentation presentation, int bits)
    {
        using var password = SecretValue.FromChars(Password.AsSpan());
        presentation.Security.SetPassword(password, new EncryptionSettings { Rc4KeyBits = bits });
    }

    private static byte[] Write(Presentation presentation, out string[] codes, PptSaveOptions? options = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        PptPackageParts parts = PptPresentationWriter.Write(presentation, options ?? new PptSaveOptions(), scope);
        using var output = new MemoryStream();
        PptPackageWriter.Write(parts, DocumentFormat.Ppt, PptPackageWriter.DefaultRootClassId, output, scope);
        codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
        return output.ToArray();
    }

    private static Presentation Load(byte[] file, string? password)
    {
        using SecretValue? secret = password is null ? null : SecretValue.FromChars(password.AsSpan());
        return Presentation.Load(new MemoryStream(file, writable: false), new LoadOptions { Password = secret });
    }

    private static CompoundFile Open(byte[] file)
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        return CompoundFile.Open(new MemoryStream(file, writable: false), scope);
    }

    private static byte[] ReadPicture(OleObjectFrame frame)
    {
        return frame.Presentation!.Images.FindForUse(frame.Preview!.Blip.Image!.Value)!.ReadAllBytes().ToArray();
    }

    private static byte[] ReadData(OleObjectFrame frame)
    {
        return ObjectRecords.ReadAll(frame.Presentation!.Blobs.Get(((EmbeddedOle)frame.Source).Data.Data).OpenRead());
    }

    private static bool Contains(byte[] file, byte[] part)
    {
        return file.AsSpan().IndexOf(part) >= 0;
    }
}
