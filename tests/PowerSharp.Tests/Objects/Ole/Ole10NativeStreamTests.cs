// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Objects;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects.Ole;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-112")]
public sealed class Ole10NativeStreamTests
{
    // The layout of spec 15 section 6.6, written here field by field.
    internal static byte[] Package(string label, byte[] data, bool withUnicode)
    {
        static byte[] Z(string text)
        {
            return [.. Encoding.ASCII.GetBytes(text), 0];
        }

        static byte[] W(string text)
        {
            return [.. BitConverter.GetBytes(text.Length), .. Encoding.Unicode.GetBytes(text)];
        }

        byte[] body =
        [
            2, 0, .. Z(label), .. Z(@"C:\src\a.txt"), 0, 0, 3, 0, .. BitConverter.GetBytes(Z(@"C:\tmp\a.txt").Length), .. Z(@"C:\tmp\a.txt"),
            .. BitConverter.GetBytes(data.Length), .. data,
            .. withUnicode ? (byte[])[.. W(@"C:\tmp\ü.txt"), .. W("ü.txt"), .. W(@"C:\src\ü.txt")] : [],
        ];
        return [.. BitConverter.GetBytes(body.Length), .. body];
    }

    [TestMethod]
    public void Read_WithoutUnicode_GivesTheAnsiValuesAndTheData()
    {
        byte[] stream = Package("a.txt", [1, 2, 3], withUnicode: false);

        OlePackageInfo? info = Ole10NativeStream.Read(new MemoryStream(stream), out long offset);

        Assert.AreEqual(new OlePackageInfo("a.txt", @"C:\src\a.txt", @"C:\tmp\a.txt", 3), info);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, stream.AsSpan((int)offset, 3).ToArray());
    }

    [TestMethod]
    public void Read_WithUnicode_PrefersIt()
    {
        OlePackageInfo? info = Ole10NativeStream.Read(new MemoryStream(Package("?.txt", [], withUnicode: true)), out _);

        Assert.AreEqual(new OlePackageInfo("ü.txt", @"C:\src\ü.txt", @"C:\tmp\ü.txt", 0), info);
    }

    [TestMethod]
    public void Write_IsReadBack()
    {
        byte[] stream = Ole10NativeStream.Write("né€.bin", [9, 8]);

        OlePackageInfo? info = Ole10NativeStream.Read(new MemoryStream(stream), out long offset);

        Assert.AreEqual(new OlePackageInfo("né€.bin", "né€.bin", "né€.bin", 2), info);
        CollectionAssert.AreEqual(new byte[] { 9, 8 }, stream.AsSpan((int)offset, 2).ToArray());
        Assert.AreEqual(stream.Length - 4, BitConverter.ToInt32(stream));
    }
}
