// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Security;

/// <summary>
/// Tests of the permission policy (T27.18.04): the <c>/P</c> value for every combination of the eight flags in every revision, the random
/// owner password, and the diagnostics <c>PS2702</c>, <c>PS2732</c>, <c>PS2733</c>, <c>PS2734</c> and <c>PS2736</c>. The <c>/P</c>
/// expectations are built bit by bit from the 1-based bit positions of ISO 32000-2 table 22 (not from the constants of the code under
/// test), and anchored by the well-known values -4 (everything allowed), -3904 (nothing allowed, revision 3 and later) and -64
/// (nothing allowed, revision 2). The generated password is the base64url form of the bytes 0 to 31, computed with Python.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class PermissionPolicyTests
{
    private static readonly (PdfPermissions Flag, int Bit)[] s_bits =
    [
        (PdfPermissions.Print, 3),
        (PdfPermissions.Modify, 4),
        (PdfPermissions.Copy, 5),
        (PdfPermissions.Annotate, 6),
        (PdfPermissions.FillForms, 9),
        (PdfPermissions.ExtractForAccessibility, 10),
        (PdfPermissions.Assemble, 11),
        (PdfPermissions.PrintHighQuality, 12),
    ];

    private static readonly PdfEncryptionAlgorithm[] s_algorithms =
    [
        PdfEncryptionAlgorithm.Rc4With40BitKey,
        PdfEncryptionAlgorithm.Rc4With128BitKey,
        PdfEncryptionAlgorithm.Aes128,
        PdfEncryptionAlgorithm.Aes256,
    ];

    private static readonly string[] s_forcedOnRevision2 = ["PS2702", "PS2733", "PS2736"];

    private static readonly SecurityRandom s_counting = new(destination =>
    {
        for (int index = 0; index < destination.Length; index++)
        {
            destination[index] = (byte)index;
        }
    });

    [GeneratedRegex("^[A-Za-z0-9_-]{43}$")]
    private static partial Regex Base64UrlOf32Bytes();

    // The expected /P, built from bit positions: every reserved bit is 1, bits 1 and 2 are 0, and a permission bit is 1 when requested.
    private static int ExpectedBits(int revision, PdfPermissions flags)
    {
        uint value = 0;
        for (int bit = 1; bit <= 32; bit++)
        {
            bool set;
            if (bit <= 2)
            {
                set = false;
            }
            else if (bit is 7 or 8 or >= 13)
            {
                set = true;
            }
            else
            {
                (PdfPermissions Flag, int Bit) entry = Array.Find(s_bits, b => b.Bit == bit);
                bool requested = (flags & entry.Flag) != 0;
                set = revision == 2 && bit >= 9 ? true : requested;
            }

            if (set)
            {
                value |= 1u << (bit - 1);
            }
        }

        return unchecked((int)value);
    }

    private static PdfPermissions Subset(int mask)
    {
        PdfPermissions flags = PdfPermissions.None;
        for (int index = 0; index < s_bits.Length; index++)
        {
            if ((mask & (1 << index)) != 0)
            {
                flags |= s_bits[index].Flag;
            }
        }

        return flags;
    }

    private static (PermissionPolicyResult Result, List<string> Codes, List<Diagnostic> Diagnostics) Run(
        PdfEncryptionAlgorithm algorithm,
        PdfPermissions permissions,
        string? user = "",
        string? owner = null,
        bool accessibility = false,
        SecurityRandom? random = null)
    {
        CollectingDiagnosticsSink sink = new();
        DiagnosticsReporter reporter = new(sink);
        PermissionPolicyResult result = PermissionPolicy.Resolve(algorithm, permissions, user, owner, accessibility, random ?? s_counting, reporter);
        return (result, sink.Diagnostics.Select(d => d.Code.ToString()).OrderBy(c => c, StringComparer.Ordinal).ToList(), sink.Diagnostics.ToList());
    }

    // ---- /P --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-367")]
    [Requirement("SR-PDF-110")]
    public void PermissionBits_have_the_well_known_values()
    {
        Assert.AreEqual(-4, PermissionPolicy.ComputePermissionBits(3, PdfPermissions.All));
        Assert.AreEqual(-3904, PermissionPolicy.ComputePermissionBits(3, PdfPermissions.None));
        Assert.AreEqual(-3900, PermissionPolicy.ComputePermissionBits(3, PdfPermissions.Print));
        Assert.AreEqual(-3392, PermissionPolicy.ComputePermissionBits(4, PdfPermissions.ExtractForAccessibility));
        Assert.AreEqual(-3904 | 0xF3C, PermissionPolicy.ComputePermissionBits(6, PdfPermissions.All));
        Assert.AreEqual(-4, PermissionPolicy.ComputePermissionBits(2, PdfPermissions.All));
        Assert.AreEqual(-64, PermissionPolicy.ComputePermissionBits(2, PdfPermissions.None));
        Assert.AreEqual(-60, PermissionPolicy.ComputePermissionBits(2, PdfPermissions.Print));
        Assert.AreEqual(unchecked((int)0xFFFFF0C0), PermissionPolicy.ComputePermissionBits(3, PdfPermissions.None));
        Assert.AreEqual(unchecked((int)0xFFFFFFC0), PermissionPolicy.ComputePermissionBits(2, PdfPermissions.None));
    }

    [TestMethod]
    [Requirement("FR-PDF-367")]
    [Requirement("SR-PDF-110")]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(6)]
    public void PermissionBits_match_the_bit_table_for_every_flag_combination(int revision)
    {
        for (int mask = 0; mask < 256; mask++)
        {
            PdfPermissions flags = Subset(mask);

            int actual = PermissionPolicy.ComputePermissionBits(revision, flags);

            Assert.AreEqual(ExpectedBits(revision, flags), actual, $"revision {revision}, flags {flags}");
            // Bits 1 and 2 are always 0 and bits 7, 8 and 13 to 32 always 1, so only the eight flags vary.
            Assert.AreEqual(0, actual & 3, $"revision {revision}, flags {flags}");
            Assert.AreEqual(0xFFFFF0C0u, (uint)actual & 0xFFFFF0C0u, $"revision {revision}, flags {flags}");
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-367")]
    public void PermissionBits_reject_unknown_revisions_and_undefined_bits()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PermissionPolicy.ComputePermissionBits(5, PdfPermissions.All));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PermissionPolicy.ComputePermissionBits(1, PdfPermissions.All));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PermissionPolicy.ComputePermissionBits(3, (PdfPermissions)1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PermissionPolicy.ComputePermissionBits(3, (PdfPermissions)4096));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PermissionPolicy.ComputePermissionBits(3, (PdfPermissions)(-1)));
    }

    [TestMethod]
    [Requirement("FR-PDF-360")]
    public void Revision_follows_the_algorithm()
    {
        Assert.AreEqual(2, PermissionPolicy.RevisionOf(PdfEncryptionAlgorithm.Rc4With40BitKey));
        Assert.AreEqual(3, PermissionPolicy.RevisionOf(PdfEncryptionAlgorithm.Rc4With128BitKey));
        Assert.AreEqual(4, PermissionPolicy.RevisionOf(PdfEncryptionAlgorithm.Aes128));
        Assert.AreEqual(6, PermissionPolicy.RevisionOf(PdfEncryptionAlgorithm.Aes256));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PermissionPolicy.RevisionOf((PdfEncryptionAlgorithm)4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PermissionPolicy.Resolve((PdfEncryptionAlgorithm)(-1), PdfPermissions.All, "", null, false, s_counting));
    }

    // ---- Diagnostics over every combination ------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-367")]
    [Requirement("FR-PDF-368")]
    [Requirement("FR-PDF-378")]
    public void Every_flag_combination_in_every_revision_reports_exactly_the_applicable_codes()
    {
        const PdfPermissions Beyond2 = PdfPermissions.FillForms | PdfPermissions.ExtractForAccessibility | PdfPermissions.Assemble | PdfPermissions.PrintHighQuality;
        foreach (PdfEncryptionAlgorithm algorithm in s_algorithms)
        {
            int revision = PermissionPolicy.RevisionOf(algorithm);
            for (int mask = 0; mask < 256; mask++)
            {
                PdfPermissions flags = Subset(mask);
                List<string> expected = [];
                if (revision == 2 && (flags & Beyond2) != 0)
                {
                    expected.Add("PS2733");
                }

                if ((flags & PdfPermissions.PrintHighQuality) != 0 && (flags & PdfPermissions.Print) == 0)
                {
                    expected.Add("PS2734");
                }

                if (algorithm is PdfEncryptionAlgorithm.Rc4With40BitKey or PdfEncryptionAlgorithm.Rc4With128BitKey)
                {
                    expected.Add("PS2736");
                }

                expected.Sort(StringComparer.Ordinal);

                (PermissionPolicyResult result, List<string> codes, _) = Run(algorithm, flags);

                CollectionAssert.AreEqual(expected, codes, $"{algorithm}, flags {flags}");
                Assert.AreEqual(flags, result.Permissions, $"{algorithm}, flags {flags}");
                Assert.AreEqual(ExpectedBits(revision, flags), result.PermissionBits, $"{algorithm}, flags {flags}");
                Assert.AreEqual(revision, result.Revision);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-367")]
    [Requirement("FR-PDF-368")]
    [Requirement("FR-PDF-378")]
    public void The_codes_have_the_severities_of_the_registry()
    {
        (_, _, List<Diagnostic> rc4) = Run(PdfEncryptionAlgorithm.Rc4With40BitKey, PdfPermissions.PrintHighQuality | PdfPermissions.FillForms);

        Assert.AreEqual(DiagnosticSeverity.Info, rc4.Single(d => d.Code.ToString() == "PS2733").Severity);
        Assert.AreEqual(DiagnosticSeverity.Warning, rc4.Single(d => d.Code.ToString() == "PS2734").Severity);
        Assert.AreEqual(DiagnosticSeverity.Warning, rc4.Single(d => d.Code.ToString() == "PS2736").Severity);
    }

    [TestMethod]
    [Requirement("FR-PDF-378")]
    public void No_report_is_needed_to_resolve_and_the_default_algorithm_is_silent()
    {
        PermissionPolicyResult result = PermissionPolicy.Resolve(PdfEncryptionAlgorithm.Rc4With40BitKey, PdfPermissions.All, "", null, accessibilityProfile: true, s_counting);
        (_, List<string> codes, _) = Run(PdfEncryptionAlgorithm.Aes256, PdfPermissions.All);

        Assert.AreEqual(2, result.Revision);
        Assert.AreEqual(0, codes.Count);
    }

    // ---- Accessibility profiles ------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-369")]
    [DataRow(PdfEncryptionAlgorithm.Rc4With128BitKey)]
    [DataRow(PdfEncryptionAlgorithm.Aes128)]
    [DataRow(PdfEncryptionAlgorithm.Aes256)]
    public void An_accessibility_profile_forces_bit_10_and_reports_the_adjustment(PdfEncryptionAlgorithm algorithm)
    {
        (PermissionPolicyResult result, List<string> codes, List<Diagnostic> diagnostics) = Run(algorithm, PdfPermissions.Print | PdfPermissions.Copy, accessibility: true);

        Assert.AreEqual(PdfPermissions.Print | PdfPermissions.Copy | PdfPermissions.ExtractForAccessibility, result.Permissions);
        Assert.AreEqual(512, result.PermissionBits & 512);
        Assert.AreEqual(unchecked((int)0xFFFFF0C0) | 4 | 16 | 512, result.PermissionBits);
        Assert.AreEqual(1, codes.Count(c => c == "PS2702"));
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostics.Single(d => d.Code.ToString() == "PS2702").Severity);
    }

    [TestMethod]
    [Requirement("FR-PDF-369")]
    public void An_accessibility_profile_changes_nothing_when_the_bit_is_already_set_and_a_plain_profile_never_forces_it()
    {
        (PermissionPolicyResult already, List<string> alreadyCodes, _) = Run(PdfEncryptionAlgorithm.Aes256, PdfPermissions.ExtractForAccessibility, accessibility: true);
        (PermissionPolicyResult plain, List<string> plainCodes, _) = Run(PdfEncryptionAlgorithm.Aes256, PdfPermissions.None, accessibility: false);

        Assert.AreEqual(PdfPermissions.ExtractForAccessibility, already.Permissions);
        Assert.IsFalse(alreadyCodes.Contains("PS2702"));
        Assert.AreEqual(PdfPermissions.None, plain.Permissions);
        Assert.AreEqual(-3904, plain.PermissionBits);
        Assert.AreEqual(0, plainCodes.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-369")]
    public void Revision_2_cannot_express_bit_10_so_the_forced_flag_is_reported_as_ignored()
    {
        (PermissionPolicyResult result, List<string> codes, _) = Run(PdfEncryptionAlgorithm.Rc4With40BitKey, PdfPermissions.Print, accessibility: true);

        Assert.AreEqual(PdfPermissions.Print | PdfPermissions.ExtractForAccessibility, result.Permissions);
        CollectionAssert.AreEqual(s_forcedOnRevision2, codes);
        Assert.AreEqual(ExpectedBits(2, PdfPermissions.Print), result.PermissionBits);
    }

    // ---- Owner password --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-366")]
    public void A_null_owner_password_becomes_32_random_bytes_in_base64url()
    {
        int requested = 0;
        SecurityRandom random = new(destination =>
        {
            requested += destination.Length;
            for (int index = 0; index < destination.Length; index++)
            {
                destination[index] = (byte)index;
            }
        });

        (PermissionPolicyResult result, List<string> codes, _) = Run(PdfEncryptionAlgorithm.Aes256, PdfPermissions.All, user: "user", owner: null, random: random);

        Assert.AreEqual("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8", result.OwnerPassword);
        Assert.IsTrue(result.OwnerPasswordGenerated);
        Assert.AreEqual(32, requested);
        Assert.AreEqual(0, codes.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-366")]
    public void Generated_owner_passwords_differ_with_the_platform_generator_and_fit_every_revision()
    {
        string first = PermissionPolicy.GenerateOwnerPassword(SecurityRandom.Default);
        string second = PermissionPolicy.GenerateOwnerPassword(SecurityRandom.Default);

        Assert.AreNotEqual(first, second);
        Assert.IsTrue(Base64UrlOf32Bytes().IsMatch(first), first.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // ASCII, so the revision 2 to 4 encoding accepts it and truncates it to 32 bytes.
        Assert.HasCount(32, StandardSecurityR2R4.EncodePassword(first));
    }

    [TestMethod]
    [Requirement("FR-PDF-366")]
    public void A_given_owner_password_is_kept_and_the_random_source_is_not_used()
    {
        int calls = 0;
        SecurityRandom random = new(_ => calls++);

        (PermissionPolicyResult result, _, _) = Run(PdfEncryptionAlgorithm.Aes128, PdfPermissions.All, user: "u", owner: "o", random: random);

        Assert.AreEqual("o", result.OwnerPassword);
        Assert.IsFalse(result.OwnerPasswordGenerated);
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    [Requirement("FR-PDF-366")]
    [DataRow(PdfEncryptionAlgorithm.Aes256, "same", "same", true)]
    [DataRow(PdfEncryptionAlgorithm.Aes128, "same", "same", true)]
    [DataRow(PdfEncryptionAlgorithm.Aes256, "same", "Same", false)]
    [DataRow(PdfEncryptionAlgorithm.Aes256, "a", "b", false)]
    [DataRow(PdfEncryptionAlgorithm.Aes256, "", "", true)]
    [DataRow(PdfEncryptionAlgorithm.Rc4With128BitKey, "", "", true)]
    [DataRow(PdfEncryptionAlgorithm.Aes128, "secret", "", true)]
    [DataRow(PdfEncryptionAlgorithm.Rc4With40BitKey, "secret", "", true)]
    [DataRow(PdfEncryptionAlgorithm.Aes256, "secret", "", false)]
    public void An_owner_password_equal_to_the_user_password_warns_PS2732(PdfEncryptionAlgorithm algorithm, string user, string owner, bool warns)
    {
        (_, List<string> codes, List<Diagnostic> diagnostics) = Run(algorithm, PdfPermissions.All, user, owner);

        Assert.AreEqual(warns ? 1 : 0, codes.Count(c => c == "PS2732"));
        if (warns)
        {
            Assert.AreEqual(DiagnosticSeverity.Warning, diagnostics.Single(d => d.Code.ToString() == "PS2732").Severity);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-366")]
    public void Revisions_2_to_4_compare_only_the_first_32_characters()
    {
        string user = new string('p', 32) + "one";
        string owner = new string('p', 32) + "two";

        (_, List<string> legacy, _) = Run(PdfEncryptionAlgorithm.Aes128, PdfPermissions.All, user, owner);
        (_, List<string> modern, _) = Run(PdfEncryptionAlgorithm.Aes256, PdfPermissions.All, user, owner);

        Assert.AreEqual(1, legacy.Count(c => c == "PS2732"));
        Assert.AreEqual(0, modern.Count(c => c == "PS2732"));
    }

    // ---- Secrets stay out of everything ----------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-377")]
    public void No_diagnostic_and_no_result_text_shows_a_password()
    {
        const string Secret = "s3cret-pass";
        foreach (PdfEncryptionAlgorithm algorithm in s_algorithms)
        {
            (PermissionPolicyResult result, _, List<Diagnostic> diagnostics) = Run(algorithm, PdfPermissions.PrintHighQuality | PdfPermissions.FillForms, user: Secret, owner: Secret, accessibility: true);

            Assert.IsTrue(diagnostics.Count >= 3, algorithm.ToString());
            foreach (Diagnostic diagnostic in diagnostics)
            {
                Assert.DoesNotContain("s3cret", diagnostic.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("s3cret", diagnostic.ToString(), StringComparison.Ordinal);
            }

            Assert.DoesNotContain("s3cret", result.ToString(), StringComparison.Ordinal);
        }

        (PermissionPolicyResult generated, _, _) = Run(PdfEncryptionAlgorithm.Aes256, PdfPermissions.All);
        Assert.DoesNotContain(generated.OwnerPassword, generated.ToString(), StringComparison.Ordinal);
    }

    [TestMethod]
    public void Resolve_rejects_undefined_permission_bits_and_a_missing_random_source()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PermissionPolicy.Resolve(PdfEncryptionAlgorithm.Aes256, (PdfPermissions)1, "", null, false, s_counting));
        Assert.ThrowsExactly<ArgumentNullException>(() => PermissionPolicy.Resolve(PdfEncryptionAlgorithm.Aes256, PdfPermissions.All, "", null, false, null!));
    }
}
