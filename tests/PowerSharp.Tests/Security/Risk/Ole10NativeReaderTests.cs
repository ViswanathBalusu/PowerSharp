// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Security.Risk;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Risk;

/// <summary>Tests of <see cref="Ole10NativeReader"/> (T32.12.01, SR-SEC-014) on streams built byte by byte in the layout the reader documents as observed.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SEC-014")]
public sealed class Ole10NativeReaderTests
{
    private static byte[] Word(uint value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Wide(string text)
    {
        return [.. Word((uint)text.Length), .. Encoding.Unicode.GetBytes(text)];
    }

    // The body without the total size: marker, file name, source path, four unknown bytes, temporary path (length with terminator), data size, data, trailer.
    private static byte[] Body(string data, byte[]? trailer = null)
    {
        byte[] path = [.. Encoding.ASCII.GetBytes("C:\\Temp\\run.exe"), 0];
        return
        [
            2, 0,
            .. Encoding.ASCII.GetBytes("Label"), 0,
            (byte)'r', (byte)'u', (byte)'n', 0xE9, (byte)'.', (byte)'e', (byte)'x', (byte)'e', 0,
            0, 0, 3, 0,
            .. Word((uint)path.Length), .. path,
            .. Word((uint)data.Length), .. Encoding.ASCII.GetBytes(data),
            .. trailer ?? [],
        ];
    }

    private static byte[] Package(byte[] body)
    {
        return [.. Word((uint)body.Length), .. body];
    }

    private static Ole10NativePackage? Read(byte[] bytes)
    {
        return Ole10NativeReader.Read(new MemoryStream(bytes, writable: false));
    }

    [TestMethod]
    public void AnsiPackage_GivesNamesAndData()
    {
        Ole10NativePackage package = Read(Package(Body("MZ-data")))!;

        Assert.AreEqual("Label", package.Label);
        Assert.AreEqual("run\u00E9.exe", package.SourcePath);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 3, 0 }, package.UnknownBytes.ToArray());
        Assert.AreEqual("C:\\Temp\\run.exe", package.TemporaryPath);
        Assert.AreEqual(7L, package.DataLength);
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("MZ-data"), package.DataPrefix.ToArray());
        Assert.IsNull(package.UnicodeSourcePath);
    }

    [TestMethod]
    public void UnicodeTrailer_IsRead()
    {
        byte[] trailer = [.. Wide("C:\\Temp\\\u0394.exe"), .. Wide("\u0394 label"), .. Wide("\u0394.exe")];

        Ole10NativePackage package = Read(Package(Body("x", trailer)))!;

        Assert.AreEqual("C:\\Temp\\\u0394.exe", package.UnicodeTemporaryPath);
        Assert.AreEqual("\u0394 label", package.UnicodeLabel);
        Assert.AreEqual("\u0394.exe", package.UnicodeSourcePath);
    }

    [TestMethod]
    public void LargeData_KeepsOnlyAPrefix()
    {
        Ole10NativePackage package = Read(Package(Body(new string('a', 10_000))))!;

        Assert.AreEqual(10_000L, package.DataLength);
        Assert.AreEqual(4096, package.DataPrefix.Length);
    }

    [TestMethod]
    public void EveryTruncation_GivesNullAndNeverThrows()
    {
        byte[] body = Body("data");
        byte[] whole = Package(body);
        for (int length = 0; length < whole.Length; length++)
        {
            Assert.IsNull(Read(whole[..length]), "cut at " + length);
        }

        // A total size that agrees with the cut stream but not with the content.
        for (int length = 0; length < body.Length; length++)
        {
            Assert.IsNull(Read(Package(body[..length])), "body cut at " + length);
        }
    }

    [TestMethod]
    public void DamagedTrailer_IsIgnored()
    {
        byte[] trailer = [.. Wide("path"), .. Word(1000), 1, 2];

        Ole10NativePackage package = Read(Package(Body("x", trailer)))!;

        Assert.IsNull(package.UnicodeSourcePath);
        Assert.AreEqual("Label", package.Label);
    }

    [TestMethod]
    [DataRow(0xFFFFFFFFu)]
    [DataRow(0x80000000u)]
    [DataRow(40000u)]
    public void HugeLengths_AreRefused(uint length)
    {
        byte[] body = Body("data");
        int dataSize = body.Length - 4 - 4;
        Word(length).CopyTo(body.AsSpan(dataSize));
        Assert.IsNull(Read(Package(body)));
        Assert.IsNull(Read([.. Word(length), .. Body("data")]));
    }

    [TestMethod]
    public void UnterminatedOrTooLongName_IsRefused()
    {
        Assert.IsNull(Read(Package([2, 0, .. Encoding.ASCII.GetBytes(new string('a', 40_000)), 0])));
        Assert.IsNull(Read(Package([2, 0, (byte)'a', (byte)'b'])));
        Assert.IsNull(Read(Package([1, 0, 0])));
    }
}
