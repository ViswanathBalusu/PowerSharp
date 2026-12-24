// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Pictures;

namespace PowerSharp.Tests.Formats.Ppt.Pictures;

/// <summary>Tests of <see cref="Md4"/> against RFC 1320 (T22.20.03, FR-PPT-325).</summary>
[TestClass]
public sealed class Md4Tests
{
    /// <summary>The test suite of RFC 1320, appendix A.5.</summary>
    /// <param name="text">The message.</param>
    /// <param name="digest">Its digest.</param>
    [TestMethod]
    [DataRow("", "31d6cfe0d16ae931b73c59d7e0c089c0")]
    [DataRow("a", "bde52cb31de33e46245e05fbdbd6fb24")]
    [DataRow("abc", "a448017aaf21d8525fc10ae87aa6729d")]
    [DataRow("message digest", "d9130a8164549fe818874806e1c7014b")]
    [DataRow("abcdefghijklmnopqrstuvwxyz", "d79e1c308aa5bbcdeea8ed63df412da9")]
    [DataRow("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", "043f8582f241db351ce627e153e7f0e4")]
    [DataRow("12345678901234567890123456789012345678901234567890123456789012345678901234567890", "e33b4ddc9c38f2199c3e7b164fcc0536")]
    public void ComputeContentId_VectorsOfRfc1320_Match(string text, string digest)
    {
        byte[] message = Encoding.ASCII.GetBytes(text);

        Assert.AreEqual(digest, Convert.ToHexStringLower(Md4.ComputeContentId(message)));
        Assert.AreEqual(digest, Convert.ToHexStringLower(Md4.ComputeContentId(new MemoryStream(message))));
    }

    /// <summary>A stream has the digest of its bytes, whatever its length is and however few bytes a read gives.</summary>
    /// <param name="length">The length, around the sizes of a block and of the buffer.</param>
    [TestMethod]
    [DataRow(55)]
    [DataRow(56)]
    [DataRow(63)]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(119)]
    [DataRow(120)]
    [DataRow(65_535)]
    [DataRow(65_536)]
    [DataRow(65_537)]
    [DataRow(200_001)]
    public void ComputeContentId_Stream_EqualsTheSpan(int length)
    {
        byte[] content = new byte[length];
        for (int i = 0; i < length; i++)
        {
            content[i] = (byte)(i * 31 % 251);
        }

        CollectionAssert.AreEqual(Md4.ComputeContentId(content), Md4.ComputeContentId(new SlowStream(content)));
    }

    private sealed class SlowStream(byte[] content) : MemoryStream(content, writable: false)
    {
        public override int Read(Span<byte> buffer)
        {
            return base.Read(buffer[..Math.Min(buffer.Length, 1000)]);
        }
    }
}
