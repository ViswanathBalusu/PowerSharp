// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Security;

/// <summary>
/// Tests of the MD5 wrapper of the legacy encryption revisions (T27.18.01): the platform digest and the managed fallback give the
/// RFC 1321 appendix A.5 digests, a message can be fed in pieces, and the digest starts again after each result.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SecurityMd5Tests
{
    [TestMethod]
    [DataRow(false, "", "D41D8CD98F00B204E9800998ECF8427E")]
    [DataRow(false, "abc", "900150983CD24FB0D6963F7D28E17F72")]
    [DataRow(false, "message digest", "F96B697D7CB7938D525A2F31AAF161D0")]
    [DataRow(true, "", "D41D8CD98F00B204E9800998ECF8427E")]
    [DataRow(true, "abc", "900150983CD24FB0D6963F7D28E17F72")]
    [DataRow(true, "message digest", "F96B697D7CB7938D525A2F31AAF161D0")]
    public void Digest_matches_rfc_1321(bool forceManaged, string message, string expected)
    {
        using SecurityMd5 md5 = new(forceManaged);
        byte[] digest = new byte[SecurityMd5.HashSize];

        md5.Append(Encoding.ASCII.GetBytes(message));
        md5.GetHashAndReset(digest);

        Assert.IsTrue(md5.UsesManagedMd5 || !forceManaged);
        Assert.AreEqual(expected, Convert.ToHexString(digest));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_digest_starts_again_after_each_result_and_takes_a_message_in_pieces(bool forceManaged)
    {
        using SecurityMd5 md5 = new(forceManaged);
        byte[] first = new byte[16];
        byte[] second = new byte[16];

        md5.Append("a"u8);
        md5.Append("b"u8);
        md5.Append("c"u8);
        md5.GetHashAndReset(first);
        md5.Append("abc"u8);
        md5.GetHashAndReset(second);

        Assert.AreEqual("900150983CD24FB0D6963F7D28E17F72", Convert.ToHexString(first));
        CollectionAssert.AreEqual(first, second);
        Assert.ThrowsExactly<ArgumentException>(() => md5.GetHashAndReset(new byte[15]));
    }
}
