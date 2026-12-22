// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Security;

/// <summary>Tests of <see cref="Aes256KeyDerivation"/> (T31.05.02): the file key of revision 6 from non-ASCII passwords, and the permissions entry.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-080")]
[Requirement("FR-IMP-081")]
public sealed class Aes256KeyDerivationTests
{
    [TestMethod]
    public void Passwords_GiveTheFileKey()
    {
        EncryptionVector vector = EncryptionVector.R6;
        byte[] user = Aes256KeyDerivation.EncodePassword(vector.UserPassword)!;
        byte[] owner = Aes256KeyDerivation.EncodePassword(vector.OwnerPassword)!;

        Assert.AreEqual(vector.Key, Convert.ToHexString(Aes256KeyDerivation.TryUserPassword(user, vector.Aes256)!));
        Assert.AreEqual(vector.Key, Convert.ToHexString(Aes256KeyDerivation.TryOwnerPassword(owner, vector.Aes256)!));

        Assert.IsNull(Aes256KeyDerivation.TryUserPassword(owner, vector.Aes256));
        Assert.IsNull(Aes256KeyDerivation.TryOwnerPassword(user, vector.Aes256));
        Assert.IsNull(Aes256KeyDerivation.TryUserPassword([], vector.Aes256));
    }

    [TestMethod]
    public void Passwords_ArePreparedAndCutTo127Bytes()
    {
        // "pa", a combining diaeresis, "ss" and the Roman numeral nine become the composed letter and the letters IX.
        Assert.AreEqual("70C3A473734958", Convert.ToHexString(Aes256KeyDerivation.EncodePassword("pa\u0308ss\u2168")!));

        // The cut is at a byte: only the first byte of the last letter is left.
        byte[] cut = Aes256KeyDerivation.EncodePassword(new string('a', 126) + "\u00E9\u00E9")!;
        Assert.HasCount(127, cut);
        Assert.AreEqual(0xC3, cut[126]);

        // A control character is prohibited.
        Assert.IsNull(Aes256KeyDerivation.EncodePassword("a\u0007"));
    }

    [TestMethod]
    public void Permissions_ComeFromTheEncryptedEntry()
    {
        Assert.IsTrue(Aes256KeyDerivation.TryReadPermissions(EncryptionVector.R6.KeyBytes, Convert.FromHexString(EncryptionVector.Perms), out int permissions));
        Assert.AreEqual(EncryptionVector.Permissions, permissions);
        Assert.IsFalse(Aes256KeyDerivation.TryReadPermissions(EncryptionVector.R6.KeyBytes, new byte[16], out _));
    }
}
