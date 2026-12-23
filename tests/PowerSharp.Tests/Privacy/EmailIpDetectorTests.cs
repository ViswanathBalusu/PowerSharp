// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Privacy;
using PowerSharp.Privacy.Detectors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Privacy;

/// <summary>E-mail and IP addresses (T40.13.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-083")]
public sealed class EmailIpDetectorTests
{
    [TestMethod]
    [DataRow("Write to jane.doe@example.com.", "jane.doe@example.com")]
    [DataRow("(jane+tag@mail.example.co.uk)", "jane+tag@mail.example.co.uk")]
    [DataRow("'o'brien@example.org'", "o'brien@example.org")]
    [DataRow("<a@example.net>;b@example.net", "a@example.net|b@example.net")]
    [DataRow("mailto:jane@example.com?subject=x", "jane@example.com")]
    [DataRow("m\u00FCller@b\u00FCcher.example", "m\u00FCller@b\u00FCcher.example")]
    [DataRow("x@xn--bcher-kva.example!", "x@xn--bcher-kva.example")]
    [DataRow("\U0001F600 jane@example.com-", "jane@example.com")]
    [DataRow("jane@[192.0.2.1] and jane@[IPv6:2001:db8::1]", "jane@[192.0.2.1]|jane@[IPv6:2001:db8::1]")]
    [DataRow("a..b@example.com", "b@example.com")]
    public void Email_IsFound(string text, string expected)
    {
        Check(new EmailDetector(), PiiCategories.EmailAddress, text, expected);
    }

    [TestMethod]
    [DataRow("jane@example")]
    [DataRow("@example.com")]
    [DataRow("jane @example.com")]
    [DataRow("icon@2x.png")]
    [DataRow("a@1.2")]
    [DataRow("jane@-example.com")]
    [DataRow("@@@@")]
    [DataRow("")]
    public void Email_IsNotFound(string text)
    {
        Check(new EmailDetector(), PiiCategories.EmailAddress, text, string.Empty);
    }

    [TestMethod]
    [DataRow("Server 192.0.2.17.", "192.0.2.17")]
    [DataRow("http://198.51.100.7:8080/x", "198.51.100.7")]
    [DataRow("203.0.113.1-203.0.113.9", "203.0.113.1|203.0.113.9")]
    [DataRow("192.0.2.0/24", "192.0.2.0")]
    [DataRow("2001:db8::ff00:42:8329, and", "2001:db8::ff00:42:8329")]
    [DataRow("[2001:db8::1]:443", "2001:db8::1")]
    [DataRow("2001:0db8:0000:0000:0000:ff00:0042:8329", "2001:0db8:0000:0000:0000:ff00:0042:8329")]
    [DataRow("::ffff:192.0.2.1", "::ffff:192.0.2.1")]
    [DataRow("Host:192.0.2.1", "192.0.2.1")]
    public void Ip_IsFound(string text, string expected)
    {
        Check(new IpAddressDetector(), PiiCategories.IpAddress, text, expected);
    }

    [TestMethod]
    [DataRow("v1.2.3.4")]
    [DataRow("package-1.2.3.4.zip")]
    [DataRow("1.2.3.4rc1")]
    [DataRow("1.2.3")]
    [DataRow("1.2.3.4.5")]
    [DataRow("256.1.1.1")]
    [DataRow("12:34:56")]
    [DataRow("std::abc")]
    [DataRow("00:1a:2b:3c:4d:5e")]
    [DataRow("2026-01-02T03:04:05Z")]
    [DataRow("::")]
    public void Ip_IsNotFound(string text)
    {
        Check(new IpAddressDetector(), PiiCategories.IpAddress, text, string.Empty);
    }

    internal static void Check(IPiiDetector detector, string category, string text, string expected)
    {
        IReadOnlyList<PiiMatch> matches = detector.Detect(text, CancellationToken.None);
        Assert.AreEqual(expected, string.Join('|', matches.Select(match => text.Substring(match.Start, match.Length))), text);
        Assert.IsTrue(matches.All(match => match.Category == category));
    }
}
