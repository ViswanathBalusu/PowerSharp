// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Objects;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects.Ole;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-111")]
public sealed class CompObjStreamTests
{
    // [MS-OLEDS] 2.3.8: a 28-byte header, then length-prefixed strings.
    private static byte[] Stream(params byte[][] parts)
    {
        return [.. new byte[28], .. parts.SelectMany(static part => part)];
    }

    private static byte[] Ansi(string text)
    {
        return [.. BitConverter.GetBytes(text.Length + 1), .. Encoding.ASCII.GetBytes(text), 0];
    }

    private static byte[] Unicode(string text, int count)
    {
        return [.. BitConverter.GetBytes(count), .. Encoding.Unicode.GetBytes(text + "\0")];
    }

    private static CompObjStream? Read(byte[] data)
    {
        return CompObjStream.Read(new MemoryStream(data));
    }

    [TestMethod]
    [DataRow(2, DisplayName = "length in bytes")]
    [DataRow(1, DisplayName = "length in characters")]
    public void Read_UnicodeUserType_IsPreferred(int bytesPerCharacter)
    {
        byte[] data = Stream(Ansi("Old"), Ansi("Format"), Ansi("Word.Document.8"), [0xF4, 0x39, 0xB2, 0x71], Unicode("Néw", 4 * bytesPerCharacter));

        Assert.AreEqual(new CompObjStream("Néw", "Format", "Word.Document.8"), Read(data));
    }

    [TestMethod]
    public void Read_RegisteredFormatNumberAndNoUnicode_GivesTheAnsiValues()
    {
        byte[] data = Stream(Ansi("Object"), [0xFF, 0xFF, 0xFF, 0xFF, 3, 0, 0, 0], Ansi("Pkg"));

        Assert.AreEqual(new CompObjStream("Object", null, "Pkg"), Read(data));
    }

    [TestMethod]
    public void Read_DamagedLengths_GiveWhatStandsBefore()
    {
        Assert.IsNull(Read(new byte[10]));
        Assert.IsNull(Read(Stream([0xFF, 0xFF, 0xFF, 0x7F])));
        Assert.AreEqual(new CompObjStream("A", null, null), Read(Stream(Ansi("A"), [0x91, 1, 0, 0])));
        Assert.AreEqual(new CompObjStream("A", null, null), Read(Stream(Ansi("A"), BitConverter.GetBytes(0), Ansi(new string('x', 50)))));
    }
}
