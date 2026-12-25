// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>Tests of what revocation lists and OCSP responses prove (T32.08.01, FR-SEC-146). Every certificate, list and response is made in memory.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-146")]
public sealed class RevocationEvidenceTests
{
    private const string OcspSigning = "1.3.6.1.5.5.7.3.9";

    private static readonly DateTimeOffset s_time = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static RevocationStatus Check(X509Certificate2 leaf, X509Certificate2 issuer, byte[]? list = null, byte[]? response = null, DateTimeOffset? now = null)
    {
        using var evidence = new RevocationEvidence();
        Assert.IsTrue(list is null || evidence.TryAddList(list));
        Assert.IsTrue(response is null || evidence.TryAddResponse(response));
        return evidence.Check(leaf, issuer, s_time, now ?? s_now);
    }

    [TestMethod]
    [DataRow(false, "SHA256")]
    [DataRow(false, "SHA384")]
    [DataRow(false, "SHA512")]
    [DataRow(true, "SHA256")]
    [DataRow(true, "SHA384")]
    public void AValueOfTheIssuer_TellsTheStatus(bool isEc, string hash)
    {
        using var authority = new TestAuthority(isEc: isEc, hash: new HashAlgorithmName(hash));
        X509Certificate2 leaf = authority.Issue("CN=Leaf", 0x91);
        X509Certificate2 other = authority.Issue("CN=Other", 0x11);

        Assert.AreEqual(RevocationStatus.Good, Check(leaf, authority.Root, authority.List(s_time, s_time.AddDays(7))));
        Assert.AreEqual(RevocationStatus.Good, Check(leaf, authority.Root, authority.List(s_time, s_time.AddDays(7), (other, s_time.AddDays(-2)))));
        Assert.AreEqual(RevocationStatus.Revoked, Check(leaf, authority.Root, authority.List(s_time, s_time.AddDays(7), (other, s_time), (leaf, s_time.AddDays(-2)))));
        Assert.AreEqual(RevocationStatus.Good, Check(leaf, authority.Root, response: authority.Response(leaf, s_time, null)));
        Assert.AreEqual(RevocationStatus.Revoked, Check(leaf, authority.Root, response: authority.Response(leaf, s_time, null, revoked: s_time.AddDays(-2))));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, response: authority.Response(leaf, s_time, null, status: TestAuthority.Unknown)));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, response: authority.Response(other, s_time, null)));
    }

    [TestMethod]
    public void TheTimes_DecideWhatAValueProves()
    {
        using var authority = new TestAuthority();
        X509Certificate2 leaf = authority.Issue("CN=Leaf", 0x12);

        // Revoked after the time in question, as a later value says.
        Assert.AreEqual(RevocationStatus.Good, Check(leaf, authority.Root, authority.List(s_time.AddDays(9), s_time.AddDays(16), (leaf, s_time.AddDays(3)))));

        // In force at the time, and out of force before it.
        Assert.AreEqual(RevocationStatus.Good, Check(leaf, authority.Root, authority.List(s_time.AddDays(-3), s_time.AddDays(4))));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, authority.List(s_time.AddDays(-9), s_time.AddDays(-2))));
        Assert.AreEqual(RevocationStatus.Good, Check(leaf, authority.Root, response: authority.Response(leaf, s_time.AddDays(-3), s_time.AddDays(4))));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, response: authority.Response(leaf, s_time.AddDays(-3), null)));

        // An old value that says revoked stays true.
        Assert.AreEqual(RevocationStatus.Revoked, Check(leaf, authority.Root, authority.List(s_time.AddDays(-9), s_time.AddDays(-2), (leaf, s_time.AddDays(-10)))));

        // Issued after the certificate expired, when it may have been dropped; and issued after the verification.
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, authority.List(TestAuthority.End.AddDays(-9), TestAuthority.End)));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, authority.List(s_time.AddDays(1), s_time.AddDays(8)), now: s_time));
    }

    [TestMethod]
    public void AValueOfSomeoneElse_ProvesNothing()
    {
        using var authority = new TestAuthority();
        using var impostor = new TestAuthority();
        using var silent = new TestAuthority(usage: X509KeyUsageFlags.KeyCertSign);
        X509Certificate2 leaf = authority.Issue("CN=Leaf", 0x13);
        X509Certificate2 unmarked = authority.Issue("CN=Responder", 0x14);
        X509Certificate2 foreign = impostor.Issue("CN=Responder", 0x15, null, OcspSigning);
        X509Certificate2 past = authority.Issue("CN=Responder", 0x16, s_time.AddDays(-1), OcspSigning);
        X509Certificate2 responder = authority.Issue("CN=Responder", 0x17, null, OcspSigning);

        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, impostor.List(s_time, s_time.AddDays(7))));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, response: impostor.Response(leaf, s_time, null)));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, response: authority.Response(leaf, s_time, null, responder: unmarked)));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, response: authority.Response(leaf, s_time, null, responder: foreign)));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, response: authority.Response(leaf, s_time, null, responder: past)));
        Assert.AreEqual(RevocationStatus.Good, Check(leaf, authority.Root, response: authority.Response(leaf, s_time, null, responder: responder)));

        X509Certificate2 second = silent.Issue("CN=Leaf", 0x18);
        Assert.AreEqual(RevocationStatus.Unknown, Check(second, silent.Root, silent.List(s_time, s_time.AddDays(7))));
        Assert.AreEqual(RevocationStatus.Good, Check(second, silent.Root, response: silent.Response(second, s_time, null)));
    }

    [TestMethod]
    public void WhatCannotBeRead_IsNotAdded()
    {
        using var authority = new TestAuthority();
        X509Certificate2 leaf = authority.Issue("CN=Leaf", 0x19);
        byte[] list = authority.List(s_time, s_time.AddDays(7));
        byte[] response = authority.Response(leaf, s_time, null);
        using var evidence = new RevocationEvidence();

        Assert.IsFalse(evidence.TryAddCertificate([1, 2, 3]));
        Assert.IsFalse(evidence.TryAddList(list.AsMemory(0, list.Length - 1)));
        Assert.IsFalse(evidence.TryAddList((byte[])[.. list, 0]));
        Assert.IsFalse(evidence.TryAddList(response));
        Assert.IsFalse(evidence.TryAddResponse(response.AsMemory(0, response.Length - 1)));
        Assert.IsFalse(evidence.TryAddResponse(list));

        // tryLater (3), without a body.
        Assert.IsFalse(evidence.TryAddResponse((byte[])[0x30, 3, 0x0A, 1, 3]));

        // Changed content, and a critical extension that is not known.
        list[^1] ^= 1;
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, list));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, response: authority.Response(leaf, s_time, null, critical: true)));
    }

    [TestMethod]
    [DataRow("2.5.29.28", false)]
    [DataRow("2.5.29.27", false)]
    [DataRow("1.2.3.4", true)]
    public void APartialList_ProvesNothing(string extension, bool critical)
    {
        using var authority = new TestAuthority();
        X509Certificate2 leaf = authority.Issue("CN=Leaf", 0x1A);
        Assert.AreEqual(RevocationStatus.Good, Check(leaf, authority.Root, authority.ListWith("1.2.3.4", false, s_time)));
        Assert.AreEqual(RevocationStatus.Unknown, Check(leaf, authority.Root, authority.ListWith(extension, critical, s_time)));
    }
}
