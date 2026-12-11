// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Security.Cryptography;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security;

/// <summary>
/// <c>SecuritySettings</c>, <c>EncryptionSettings</c> and <c>EncryptionInfo</c> (T32.03.05, IR-SEC-001, FR-SEC-005, FR-SEC-008, FR-SEC-058):
/// the settings validate their ranges, the password is copied and cleared, and the encryption of a loaded document is recorded and reused.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SEC-001")]
[Requirement("FR-SEC-005")]
[Requirement("FR-SEC-008")]
[Requirement("FR-SEC-058")]
public sealed class SecuritySettingsTests
{
    private const string Marker = "PSMARK-pässwörd-7Kq2xV9mLw";

    private static SecretValue Secret(string text = Marker)
    {
        return SecretValue.FromChars(text.AsSpan());
    }

    private static void AssertRejected(Action action, string parameter)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(action);
        Assert.AreEqual(parameter, exception.ParamName);
    }

    // ------------------------------------------------------------------ EncryptionSettings: defaults and ranges

    [TestMethod]
    public void EncryptionSettings_Defaults_AreTheStrongOnesOfTheSpecification()
    {
        var settings = new EncryptionSettings();

        Assert.AreEqual(EncryptionKind.Agile, settings.Kind);
        Assert.AreEqual(HashAlgorithmName.SHA512, settings.Hash);
        Assert.AreEqual(256, settings.KeyBits);
        Assert.AreEqual(100_000, settings.SpinCount);
        Assert.AreEqual(128, settings.Rc4KeyBits);
        settings.Validate();
    }

    [TestMethod]
    [DataRow(10_000)]
    [DataRow(10_001)]
    [DataRow(100_000)]
    [DataRow(10_000_000)]
    public void SpinCount_InsideTheRange_IsAccepted(int spinCount)
    {
        var settings = new EncryptionSettings { SpinCount = spinCount };

        Assert.AreEqual(spinCount, settings.SpinCount);
        settings.Validate();
    }

    [TestMethod]
    [DataRow(9_999)]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(10_000_001)]
    [DataRow(int.MaxValue)]
    public void SpinCount_OutsideTheRange_IsRejectedWithTheNameOfTheProperty(int spinCount)
    {
        AssertRejected(() => _ = new EncryptionSettings { SpinCount = spinCount }, "SpinCount");
    }

    [TestMethod]
    [DataRow(128)]
    [DataRow(192)]
    [DataRow(256)]
    public void KeyBits_OfAes_AreAccepted(int bits)
    {
        Assert.AreEqual(bits, new EncryptionSettings { KeyBits = bits }.KeyBits);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(40)]
    [DataRow(127)]
    [DataRow(129)]
    [DataRow(160)]
    [DataRow(512)]
    [DataRow(-128)]
    public void KeyBits_ThatAesDoesNotHave_AreRejected(int bits)
    {
        AssertRejected(() => _ = new EncryptionSettings { KeyBits = bits }, "KeyBits");
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(48)]
    [DataRow(56)]
    [DataRow(120)]
    [DataRow(128)]
    public void Rc4KeyBits_InStepsOfEightFrom40To128_AreAccepted(int bits)
    {
        Assert.AreEqual(bits, new EncryptionSettings { Rc4KeyBits = bits }.Rc4KeyBits);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(32)]
    [DataRow(39)]
    [DataRow(41)]
    [DataRow(100)]
    [DataRow(129)]
    [DataRow(136)]
    [DataRow(256)]
    public void Rc4KeyBits_OutsideTheRangeOrNotAMultipleOfEight_AreRejected(int bits)
    {
        AssertRejected(() => _ = new EncryptionSettings { Rc4KeyBits = bits }, "Rc4KeyBits");
    }

    [TestMethod]
    public void Hash_OfSha1To512_IsAcceptedAndNamesAreNormalized()
    {
        Assert.AreEqual(HashAlgorithmName.SHA1, new EncryptionSettings { Hash = HashAlgorithmName.SHA1 }.Hash);
        Assert.AreEqual(HashAlgorithmName.SHA256, new EncryptionSettings { Hash = HashAlgorithmName.SHA256 }.Hash);
        Assert.AreEqual(HashAlgorithmName.SHA384, new EncryptionSettings { Hash = HashAlgorithmName.SHA384 }.Hash);

        var lower = new EncryptionSettings { Hash = new HashAlgorithmName("sha256") };

        Assert.AreEqual("SHA256", lower.Hash.Name);
    }

    [TestMethod]
    public void Hash_OfAnotherAlgorithmOrNone_IsRejected()
    {
        AssertRejected(() => _ = new EncryptionSettings { Hash = HashAlgorithmName.MD5 }, "Hash");
        AssertRejected(() => _ = new EncryptionSettings { Hash = HashAlgorithmName.SHA3_256 }, "Hash");
        AssertRejected(() => _ = new EncryptionSettings { Hash = default }, "Hash");
        AssertRejected(() => _ = new EncryptionSettings { Hash = new HashAlgorithmName("SHA-256") }, "Hash");
    }

    [TestMethod]
    public void Kind_NotAMemberOfTheEnumeration_IsRejected()
    {
        AssertRejected(() => _ = new EncryptionSettings { Kind = (EncryptionKind)3 }, "Kind");
        AssertRejected(() => _ = new EncryptionSettings { Kind = (EncryptionKind)(-1) }, "Kind");
    }

    [TestMethod]
    public void WithExpression_ChecksTheNewValueAndKeepsTheOthers()
    {
        var original = new EncryptionSettings { Hash = HashAlgorithmName.SHA256, SpinCount = 50_000 };

        EncryptionSettings changed = original with { KeyBits = 192 };

        Assert.AreEqual(HashAlgorithmName.SHA256, changed.Hash);
        Assert.AreEqual(50_000, changed.SpinCount);
        Assert.AreEqual(192, changed.KeyBits);
        Assert.AreEqual(256, original.KeyBits, "The original is unchanged.");
        AssertRejected(() => _ = original with { SpinCount = 1 }, "SpinCount");
        Assert.AreEqual(original, original with { });
        Assert.AreNotEqual(original, changed);
    }

    [TestMethod]
    public void ToInfo_DescribesWhatEachKindWrites()
    {
        Assert.AreEqual(
            new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, true),
            new EncryptionSettings().ToInfo());
        Assert.AreEqual(
            new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 128, "SHA1", 10_000, true),
            new EncryptionSettings { Hash = HashAlgorithmName.SHA1, KeyBits = 128, SpinCount = 10_000 }.ToInfo());

        // Standard and RC4 CryptoAPI fix hash, key size and iteration count; the agile values and the other key size are ignored.
        Assert.AreEqual(
            new EncryptionInfo(EncryptionKind.Standard, "AES-ECB", 128, "SHA1", 50_000, false),
            new EncryptionSettings { Kind = EncryptionKind.Standard, KeyBits = 256, SpinCount = 20_000, Rc4KeyBits = 40 }.ToInfo());
        Assert.AreEqual(
            new EncryptionInfo(EncryptionKind.Rc4CryptoApi, "RC4", 40, "SHA1", 50_000, false),
            new EncryptionSettings { Kind = EncryptionKind.Rc4CryptoApi, KeyBits = 256, Rc4KeyBits = 40 }.ToInfo());
    }

    // ------------------------------------------------------------------ Presentation.Security

    [TestMethod]
    public void Security_IsOwnedByThePresentationAndReadingItChangesNothing()
    {
        var presentation = new Presentation();

        SecuritySettings security = presentation.Security;

        Assert.AreSame(security, presentation.Security);
        Assert.AreSame(presentation, security.Presentation);
        Assert.IsNull(security.Parent);
        Assert.AreEqual(0L, presentation.Version);
        Assert.IsNull(typeof(Presentation).GetProperty(nameof(Presentation.Security))!.GetSetMethod(nonPublic: false));
        Assert.IsTrue(typeof(SecuritySettings).IsSealed);
        Assert.IsTrue(typeof(EncryptionSettings).IsSealed);
    }

    [TestMethod]
    public void NewPresentation_IsNotEncrypted()
    {
        SecuritySettings security = new Presentation().Security;

        Assert.IsNull(security.Encryption);
        Assert.IsFalse(security.HasPassword);
        Assert.IsNull(security.CurrentSettings);
        Assert.IsNull(security.Password);
        Assert.IsTrue(security.EncryptDocumentProperties, "The default of D-124 is true.");
    }

    [TestMethod]
    public void NoPublicMemberOfTheSecurityTypes_ReturnsTheStoredPassword()
    {
        foreach (Type type in new[] { typeof(SecuritySettings), typeof(EncryptionSettings), typeof(EncryptionInfo) })
        {
            foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                Type? result = member switch
                {
                    PropertyInfo property => property.PropertyType,
                    MethodInfo method => method.ReturnType,
                    FieldInfo field => field.FieldType,
                    _ => null,
                };
                if (result is null)
                {
                    continue;
                }

                Assert.AreNotEqual(typeof(SecretValue), result, type.Name + "." + member.Name);
                Assert.AreNotEqual(typeof(ReadOnlySpan<char>), result, type.Name + "." + member.Name);
                Assert.AreNotEqual(typeof(char[]), result, type.Name + "." + member.Name);
            }
        }
    }

    [TestMethod]
    public void TheSettingsAndTheInfoHoldNoSalt_SoReusingThemOnSaveReusesNoRandomValue()
    {
        foreach (Type type in new[] { typeof(EncryptionSettings), typeof(EncryptionInfo) })
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                Assert.AreNotEqual(typeof(byte[]), property.PropertyType, type.Name + "." + property.Name);
                Assert.AreNotEqual(typeof(ReadOnlyMemory<byte>), property.PropertyType, type.Name + "." + property.Name);
            }

            foreach (FieldInfo field in type.GetFields(BindingFlags.NonPublic | BindingFlags.Instance))
            {
                Assert.AreNotEqual(typeof(byte[]), field.FieldType, type.Name + "." + field.Name);
            }
        }
    }

    // ------------------------------------------------------------------ SetPassword

    [TestMethod]
    public void SetPassword_WithoutSettings_UsesTheDefaultsAndReportsOneMutation()
    {
        var presentation = new Presentation();
        using SecretValue secret = Secret();

        presentation.Security.SetPassword(secret);

        Assert.IsTrue(presentation.Security.HasPassword);
        Assert.AreEqual(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, true), presentation.Security.Encryption);
        Assert.AreEqual(new EncryptionSettings(), presentation.Security.CurrentSettings);
        Assert.AreEqual(1L, presentation.Version);
    }

    [TestMethod]
    public void SetPassword_CopiesTheSecret_SoTheCallerCanDisposeItsOwn()
    {
        var presentation = new Presentation();
        SecretValue secret = Secret();

        presentation.Security.SetPassword(secret);
        SecretValue stored = presentation.Security.Password!;
        secret.Dispose();

        Assert.AreNotSame(secret, stored);
        Assert.IsTrue(presentation.Security.HasPassword);
        Assert.IsTrue(stored.AsSpan().SequenceEqual(Marker.AsSpan()), "The stored copy survives the disposal of the original.");
    }

    [TestMethod]
    public void SetPassword_WithSettings_RecordsThemAndTheEncryptionTheyDescribe()
    {
        var presentation = new Presentation();
        using SecretValue secret = Secret();
        var settings = new EncryptionSettings { Hash = HashAlgorithmName.SHA256, KeyBits = 192, SpinCount = 20_000 };

        presentation.Security.SetPassword(secret, settings);

        Assert.AreEqual(settings, presentation.Security.CurrentSettings);
        Assert.AreEqual(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 192, "SHA256", 20_000, true), presentation.Security.Encryption);
    }

    [TestMethod]
    public void SetPassword_ReplacingThePassword_ClearsTheOldCopyAndKeepsTheSettings()
    {
        var presentation = new Presentation();
        using SecretValue first = Secret("first-password");
        using SecretValue second = Secret("second-password");
        var settings = new EncryptionSettings { Hash = HashAlgorithmName.SHA384, KeyBits = 128, SpinCount = 30_000 };
        presentation.Security.SetPassword(first, settings);
        SecretValue oldCopy = presentation.Security.Password!;
        EncryptionInfo? info = presentation.Security.Encryption;

        presentation.Security.SetPassword(second);

        Assert.AreEqual(0, oldCopy.Length, "The old copy is disposed and zeroed.");
        Assert.IsTrue(presentation.Security.Password!.AsSpan().SequenceEqual("second-password".AsSpan()));
        Assert.AreEqual(settings, presentation.Security.CurrentSettings, "Without settings the parameters in force are kept.");
        Assert.AreEqual(info, presentation.Security.Encryption);
        Assert.AreEqual(2L, presentation.Version);
    }

    [TestMethod]
    public void SetPassword_WithNewSettings_ChangesTheKind()
    {
        var presentation = new Presentation();
        using SecretValue secret = Secret();
        presentation.Security.SetPassword(secret);

        presentation.Security.SetPassword(secret, new EncryptionSettings { Kind = EncryptionKind.Standard });

        Assert.AreEqual(new EncryptionInfo(EncryptionKind.Standard, "AES-ECB", 128, "SHA1", 50_000, false), presentation.Security.Encryption);
    }

    [TestMethod]
    public void SetPassword_AcceptsOneAnd255CodeUnits_AndRejectsEmptyAndLongerPasswords()
    {
        var presentation = new Presentation();
        using SecretValue one = Secret("x");
        using SecretValue max = Secret(new string('k', 255));
        using SecretValue empty = Secret(string.Empty);
        using SecretValue tooLong = Secret(new string('k', 256));

        presentation.Security.SetPassword(one);
        presentation.Security.SetPassword(max);
        long version = presentation.Version;
        SecretValue stored = presentation.Security.Password!;

        Assert.Throws<ArgumentException>(() => presentation.Security.SetPassword(empty));
        Assert.Throws<ArgumentException>(() => presentation.Security.SetPassword(tooLong));

        Assert.AreEqual(version, presentation.Version, "A refused call changes nothing.");
        Assert.AreSame(stored, presentation.Security.Password);
        Assert.AreEqual(255, stored.Length);
    }

    [TestMethod]
    public void SetPassword_WithANullOrDisposedSecret_ThrowsAndChangesNothing()
    {
        var presentation = new Presentation();
        SecretValue disposed = Secret();
        disposed.Dispose();

        Assert.Throws<ArgumentNullException>(() => presentation.Security.SetPassword(null!));
        Assert.Throws<ObjectDisposedException>(() => presentation.Security.SetPassword(disposed));

        Assert.IsFalse(presentation.Security.HasPassword);
        Assert.IsNull(presentation.Security.Encryption);
        Assert.AreEqual(0L, presentation.Version);
    }

    [TestMethod]
    public void SetPassword_WithAnInvalidSettingsValue_NeverGetsAsFarAsTheSettings()
    {
        // The record refuses the value when it is built, before SetPassword can see it.
        var presentation = new Presentation();
        using SecretValue secret = Secret();

        AssertRejected(() => presentation.Security.SetPassword(secret, new EncryptionSettings { SpinCount = 9_999 }), "SpinCount");

        Assert.IsFalse(presentation.Security.HasPassword);
        Assert.AreEqual(0L, presentation.Version);
    }

    [TestMethod]
    public void SetPassword_ExceptionMessages_NeverContainThePassword()
    {
        var presentation = new Presentation();
        string text = Marker + new string('z', 256);
        using SecretValue tooLong = Secret(text);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => presentation.Security.SetPassword(tooLong));

        Assert.IsFalse(exception.ToString().Contains("PSMARK", StringComparison.Ordinal));
        Assert.AreEqual("password", exception.ParamName);
    }

    // ------------------------------------------------------------------ RemovePassword

    [TestMethod]
    public void RemovePassword_ClearsThePasswordAndTheEncryption_AndReportsOneMutation()
    {
        var presentation = new Presentation();
        using SecretValue secret = Secret();
        presentation.Security.SetPassword(secret, new EncryptionSettings { SpinCount = 40_000 });
        SecretValue stored = presentation.Security.Password!;
        long version = presentation.Version;

        presentation.Security.RemovePassword();

        Assert.IsFalse(presentation.Security.HasPassword);
        Assert.IsNull(presentation.Security.Encryption);
        Assert.IsNull(presentation.Security.CurrentSettings);
        Assert.IsNull(presentation.Security.Password);
        Assert.AreEqual(0, stored.Length, "The stored copy is zeroed.");
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void RemovePassword_OfAPresentationThatIsNotEncrypted_ChangesNothing()
    {
        var presentation = new Presentation();

        presentation.Security.RemovePassword();

        Assert.AreEqual(0L, presentation.Version);
        Assert.IsFalse(presentation.Security.HasPassword);
    }

    [TestMethod]
    public void RemovePassword_ThenSetPassword_StartsFromTheDefaultsAgain()
    {
        var presentation = new Presentation();
        using SecretValue secret = Secret();
        presentation.Security.SetPassword(secret, new EncryptionSettings { Kind = EncryptionKind.Rc4CryptoApi, Rc4KeyBits = 40 });
        presentation.Security.RemovePassword();

        presentation.Security.SetPassword(secret);

        Assert.AreEqual(new EncryptionSettings(), presentation.Security.CurrentSettings);
    }

    [TestMethod]
    public void Dispose_OfThePresentation_ClearsTheStoredPassword()
    {
        var presentation = new Presentation();
        using SecretValue secret = Secret();
        presentation.Security.SetPassword(secret);
        SecretValue stored = presentation.Security.Password!;

        presentation.Dispose();

        Assert.AreEqual(0, stored.Length);
        Assert.IsFalse(presentation.Security.HasPassword);
        presentation.Dispose();
    }

    // ------------------------------------------------------------------ EncryptDocumentProperties

    [TestMethod]
    public void EncryptDocumentProperties_ReportsAMutationOnlyWhenTheValueChanges()
    {
        var presentation = new Presentation();

        presentation.Security.EncryptDocumentProperties = true;
        Assert.AreEqual(0L, presentation.Version);

        presentation.Security.EncryptDocumentProperties = false;
        Assert.IsFalse(presentation.Security.EncryptDocumentProperties);
        Assert.AreEqual(1L, presentation.Version);

        presentation.Security.EncryptDocumentProperties = false;
        Assert.AreEqual(1L, presentation.Version);
    }

    [TestMethod]
    public void EncryptDocumentProperties_DoesNotChangeWithThePassword()
    {
        var presentation = new Presentation();
        using SecretValue secret = Secret();
        presentation.Security.EncryptDocumentProperties = false;

        presentation.Security.SetPassword(secret);
        presentation.Security.RemovePassword();

        Assert.IsFalse(presentation.Security.EncryptDocumentProperties);
    }

    // ------------------------------------------------------------------ loaded settings are recorded and reused (FR-SEC-008)

    [TestMethod]
    public void RecordLoaded_KeepsTheEncryptionAsReadAndTheSettingsThatReproduceIt_WithoutAMutation()
    {
        var presentation = new Presentation();
        var read = new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 192, "SHA256", 50_000, true);
        SecretValue loader = Secret();

        presentation.Security.RecordLoaded(read, loader);
        loader.Dispose();

        Assert.AreEqual(read, presentation.Security.Encryption);
        Assert.IsTrue(presentation.Security.HasPassword);
        Assert.AreEqual(
            new EncryptionSettings { Hash = HashAlgorithmName.SHA256, KeyBits = 192, SpinCount = 50_000 },
            presentation.Security.CurrentSettings);
        Assert.IsTrue(presentation.Security.Password!.AsSpan().SequenceEqual(Marker.AsSpan()), "The copy outlives the secret of the loader.");
        Assert.AreEqual(0L, presentation.Version, "Loading is not a mutation.");
    }

    [TestMethod]
    public void RecordLoaded_ThenSetPasswordWithoutSettings_ReusesTheLoadedKindAndParameters()
    {
        var presentation = new Presentation();
        using SecretValue loader = Secret("old-password");
        using SecretValue changed = Secret("new-password");
        var read = new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 128, "SHA1", 100_000, true);
        presentation.Security.RecordLoaded(read, loader);

        presentation.Security.SetPassword(changed);

        Assert.AreEqual(read, presentation.Security.Encryption);
        Assert.AreEqual(HashAlgorithmName.SHA1, presentation.Security.CurrentSettings!.Hash);
        Assert.AreEqual(128, presentation.Security.CurrentSettings.KeyBits);
        Assert.AreEqual(100_000, presentation.Security.CurrentSettings.SpinCount);
        Assert.IsTrue(presentation.Security.Password!.AsSpan().SequenceEqual("new-password".AsSpan()));
    }

    [TestMethod]
    public void RecordLoaded_ThenSetPasswordWithSettings_ChangesWhatTheCallerChanges()
    {
        var presentation = new Presentation();
        using SecretValue loader = Secret();
        presentation.Security.RecordLoaded(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 128, "SHA1", 100_000, true), loader);

        presentation.Security.SetPassword(loader, new EncryptionSettings());

        Assert.AreEqual(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, true), presentation.Security.Encryption);
    }

    [TestMethod]
    public void RecordLoaded_ThenRemovePassword_WritesAPlainDocument()
    {
        var presentation = new Presentation();
        using SecretValue loader = Secret();
        presentation.Security.RecordLoaded(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, true), loader);

        presentation.Security.RemovePassword();

        Assert.IsFalse(presentation.Security.HasPassword);
        Assert.IsNull(presentation.Security.Encryption);
        Assert.AreEqual(1L, presentation.Version);
    }

    [TestMethod]
    public void RecordLoaded_Standard_KeepsTheLoadedKeySizeInTheInfoButWritesAes128()
    {
        var presentation = new Presentation();
        using SecretValue loader = Secret();
        var read = new EncryptionInfo(EncryptionKind.Standard, "AES-ECB", 256, "SHA1", 50_000, false);

        presentation.Security.RecordLoaded(read, loader);

        Assert.AreEqual(read, presentation.Security.Encryption);
        Assert.AreEqual(EncryptionKind.Standard, presentation.Security.CurrentSettings!.Kind);
        Assert.AreEqual(128, presentation.Security.CurrentSettings.EffectiveKeyBits);
    }

    [TestMethod]
    [DataRow(40, 40)]
    [DataRow(56, 56)]
    [DataRow(128, 128)]
    [DataRow(45, 128)]
    [DataRow(256, 128)]
    public void RecordLoaded_Rc4_ReusesTheKeySizeOfThePptFile(int loadedBits, int expectedBits)
    {
        var presentation = new Presentation();
        using SecretValue loader = Secret();

        presentation.Security.RecordLoaded(new EncryptionInfo(EncryptionKind.Rc4CryptoApi, "RC4", loadedBits, "SHA1", 50_000, false), loader, encryptDocumentProperties: false);

        Assert.AreEqual(EncryptionKind.Rc4CryptoApi, presentation.Security.CurrentSettings!.Kind);
        Assert.AreEqual(expectedBits, presentation.Security.CurrentSettings.Rc4KeyBits);
        Assert.IsFalse(presentation.Security.EncryptDocumentProperties, "Properties that were plaintext stay plaintext.");
    }

    [TestMethod]
    public void RecordLoaded_ValuesThatTheSettingsDoNotOffer_BecomeTheNearestAcceptedOnes()
    {
        var presentation = new Presentation();
        using SecretValue loader = Secret();

        // A spin count below the minimum is raised to it, an unknown hash and an odd key size become the defaults.
        presentation.Security.RecordLoaded(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 100, "MD5", 1_000, true), loader);
        Assert.AreEqual(new EncryptionSettings { SpinCount = 10_000 }, presentation.Security.CurrentSettings);

        // A spin count above the maximum is lowered to it; a missing one is the default.
        presentation.Security.RecordLoaded(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "sha384", 2_000_000_000, true), loader);
        Assert.AreEqual(new EncryptionSettings { Hash = HashAlgorithmName.SHA384, SpinCount = 10_000_000 }, presentation.Security.CurrentSettings);

        presentation.Security.RecordLoaded(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", null, true), loader);
        Assert.AreEqual(new EncryptionSettings(), presentation.Security.CurrentSettings);
        presentation.Security.CurrentSettings!.Validate();
    }

    [TestMethod]
    public void RecordLoaded_ASecondTime_ClearsTheFirstCopy()
    {
        var presentation = new Presentation();
        using SecretValue first = Secret("one");
        using SecretValue second = Secret("two");
        var info = new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, true);
        presentation.Security.RecordLoaded(info, first);
        SecretValue firstCopy = presentation.Security.Password!;

        presentation.Security.RecordLoaded(info, second);

        Assert.AreEqual(0, firstCopy.Length);
        Assert.IsTrue(presentation.Security.Password!.AsSpan().SequenceEqual("two".AsSpan()));
    }

    [TestMethod]
    public void RecordLoaded_WithNullArguments_Throws()
    {
        SecuritySettings security = new Presentation().Security;
        using SecretValue secret = Secret();

        Assert.Throws<ArgumentNullException>(() => security.RecordLoaded(null!, secret));
        Assert.Throws<ArgumentNullException>(() => security.RecordLoaded(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, true), null!));
        Assert.IsFalse(security.HasPassword);
    }
}
