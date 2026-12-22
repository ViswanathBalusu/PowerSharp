// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Security;

/// <summary>Tests of <see cref="LegacyKeyDerivation"/> (T31.05.01): Algorithms 1 to 7 of ISO 32000-2 for revisions 2 to 4, with 40- and 128-bit keys.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-080")]
[Requirement("FR-IMP-081")]
public sealed class LegacyKeyDerivationTests
{
    public static IEnumerable<object[]> Vectors => EncryptionVector.All.Where(static v => v.Version < 5).Select(static v => new object[] { v.Name });

    private static EncryptionVector Vector(string name)
    {
        return EncryptionVector.All.Single(v => v.Name == name);
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void Passwords_GiveTheFileKey(string name)
    {
        EncryptionVector vector = Vector(name);
        byte[] user = LegacyKeyDerivation.EncodePassword(vector.UserPassword)!;
        byte[] owner = LegacyKeyDerivation.EncodePassword(vector.OwnerPassword)!;

        Assert.AreEqual(vector.Key, Convert.ToHexString(LegacyKeyDerivation.TryUserPassword(user, vector.Legacy)!));
        Assert.AreEqual(vector.Key, Convert.ToHexString(LegacyKeyDerivation.TryOwnerPassword(owner, vector.Legacy)!));

        Assert.IsNull(LegacyKeyDerivation.TryUserPassword(owner, vector.Legacy));
        Assert.IsNull(LegacyKeyDerivation.TryOwnerPassword(user, vector.Legacy));
        Assert.IsNull(LegacyKeyDerivation.TryUserPassword([], vector.Legacy));
    }

    [TestMethod]
    public void OtherEntries_ChangeTheFileKey()
    {
        LegacyEncryption encryption = EncryptionVector.R3.Legacy;
        byte[] user = LegacyKeyDerivation.EncodePassword(EncryptionVector.R3.UserPassword)!;

        Assert.IsNull(LegacyKeyDerivation.TryUserPassword(user, encryption with { Permissions = -4 }));
        Assert.IsNull(LegacyKeyDerivation.TryUserPassword(user, encryption with { FileId = default }));
        Assert.IsNull(LegacyKeyDerivation.TryUserPassword(user, encryption with { KeyLength = 5 }));

        // The metadata flag is part of the key from revision 4 on.
        Assert.IsNotNull(LegacyKeyDerivation.TryUserPassword(user, encryption with { EncryptMetadata = false }));
        Assert.IsNull(LegacyKeyDerivation.TryUserPassword(user, encryption with { Revision = 4, EncryptMetadata = false }));
    }

    [TestMethod]
    public void ObjectKeys_AreThoseOfAlgorithm1()
    {
        Assert.AreEqual("EBD410F9B96A1CA9AA5F", ObjectKey(EncryptionVector.R2, aes: false));
        Assert.AreEqual("130F29EB56B821B8A55548F178F04CD2", ObjectKey(EncryptionVector.R3, aes: false));
        Assert.AreEqual("C3C4455B3E913F6EB77F8D9F0B93F29D", ObjectKey(EncryptionVector.R4, aes: true));
    }

    [TestMethod]
    public void Passwords_AreEncodedInPdfDocEncodingUpTo32Bytes()
    {
        Assert.AreEqual("A0E985", Convert.ToHexString(LegacyKeyDerivation.EncodePassword("\u20AC\u00E9\u2013")!));
        Assert.HasCount(32, LegacyKeyDerivation.EncodePassword(new string('a', 40))!);
        Assert.IsEmpty(LegacyKeyDerivation.EncodePassword(string.Empty)!);

        // No byte stands for these, also after the 32 that count.
        Assert.IsNull(LegacyKeyDerivation.EncodePassword("\u4E2D"));
        Assert.IsNull(LegacyKeyDerivation.EncodePassword(new string('a', 40) + "\u4E2D"));
    }

    private static string ObjectKey(EncryptionVector vector, bool aes)
    {
        return Convert.ToHexString(LegacyKeyDerivation.DeriveObjectKey(vector.KeyBytes, 7, 2, aes));
    }
}
