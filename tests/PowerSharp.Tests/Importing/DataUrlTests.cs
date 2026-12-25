// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Importing;

/// <summary>Tests of the <c>data:</c> URL processor of the Fetch standard (T31.25.05, FR-IMP-401, FR-IMP-403).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DataUrlTests
{
    [TestMethod]
    [DataRow("data:,A%20b", "text/plain;charset=US-ASCII", "A b")]
    [DataRow("data:text/html;charset=utf-8,a#b", "text/html;charset=utf-8", "a")]
    [DataRow("data:;base64,YQ", "text/plain;charset=US-ASCII", "a")]
    [DataRow("data:image/png ; BASE64 ,Y%20Q%3D%3D", "image/png", "a")]
    [DataRow("data:x;base64;y,YQ==", null, "YQ==", DisplayName = "base64 is only a flag at the end")]
    [Requirement("FR-IMP-401")]
    public void DataUrls_FollowTheStandard(string url, string? type, string expected)
    {
        Assert.AreEqual(DataUrlStatus.Decoded, DataUrl.TryRead(url, 1000, out string mediaType, out byte[] content));
        Assert.AreEqual(expected, Encoding.Latin1.GetString(content));
        if (type is not null)
        {
            Assert.AreEqual(type, mediaType);
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-403")]
    [Requirement("TR-IMP-016")]
    public void Content_HasALimit()
    {
        string url = "data:;base64," + Convert.ToBase64String(new byte[1000]);
        Assert.AreEqual(DataUrlStatus.Decoded, DataUrl.TryRead(url, 1000, out _, out _));
        Assert.AreEqual(DataUrlStatus.TooLarge, DataUrl.TryRead(url, 999, out _, out _));
        Assert.AreEqual(DataUrlStatus.Malformed, DataUrl.TryRead("data:;base64,a", 999, out _, out _));
    }
}
