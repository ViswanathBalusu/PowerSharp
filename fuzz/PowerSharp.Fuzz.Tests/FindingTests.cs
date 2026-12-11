// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the finding model and its storage layout of T36.06.01 (FR-TST-214, SR-TST-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FindingTests
{
    private static readonly DateTimeOffset s_first = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_last = new DateTimeOffset(2026, 12, 11, 11, 30, 15, TimeSpan.Zero) + TimeSpan.FromTicks(1234567);

    private static StackSignature Signature()
    {
        return StackSignature.FromStackTraceText(
            FindingKind.UnexpectedException,
            "System.IndexOutOfRangeException",
            "   at PowerSharp.Packaging.Zip.ZipReader.ReadEntry(Int32 index)\n   at PowerSharp.Packaging.Zip.ZipReader.Open(Stream stream)");
    }

    private static OracleViolation Violation()
    {
        return new OracleViolation(FindingKind.UnexpectedException, "Unexpected System.IndexOutOfRangeException: boom", Signature());
    }

    private static Finding NewFinding(string target = "zip")
    {
        return Finding.Create(target, Violation(), new byte[] { 1, 2, 3 }, 42, "powersharp-fuzz", "0.1.0", s_first);
    }

    // ------------------------------------------------------------------ layout

    [TestMethod]
    public void FindingLayout_FileNames_AreThoseOfSr_Tst_006()
    {
        Assert.AreEqual("input.bin", FindingLayout.InputFileName);
        Assert.AreEqual("minimized.bin", FindingLayout.MinimizedFileName);
        Assert.AreEqual("stack.txt", FindingLayout.StackFileName);
        Assert.AreEqual("meta.json", FindingLayout.MetadataFileName);
        CollectionAssert.AreEqual(new[] { "input.bin", "minimized.bin", "stack.txt", "meta.json" }, FindingLayout.FileNames.ToArray());
    }

    [TestMethod]
    public void RelativeDirectory_TargetAndSignature_IsTargetSlashHash()
    {
        StackSignature signature = Signature();

        Assert.AreEqual("zip/" + signature.Hash, FindingLayout.RelativeDirectory("zip", signature));
        Assert.AreEqual("zip/" + signature.Hash, NewFinding().RelativeDirectory);
    }

    [TestMethod]
    public void GetDirectory_Root_UsesThePlatformSeparator()
    {
        StackSignature signature = Signature();

        Assert.AreEqual(Path.Combine("findings", "zip", signature.Hash), FindingLayout.GetDirectory("findings", "zip", signature));
    }

    [TestMethod]
    [DataRow("zip")]
    [DataRow("ZipEntries")]
    [DataRow("pptx.xml-part_1")]
    [DataRow("7z")]
    public void ValidateTargetName_SafeName_IsReturned(string name)
    {
        Assert.AreEqual(name, FindingLayout.ValidateTargetName(name));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(".")]
    [DataRow("..")]
    [DataRow(".hidden")]
    [DataRow("-flag")]
    [DataRow("a/b")]
    [DataRow("a\\b")]
    [DataRow("a b")]
    [DataRow("a:b")]
    [DataRow("café")]
    [DataRow("../zip")]
    public void ValidateTargetName_UnsafeName_Throws(string name)
    {
        Assert.Throws<ArgumentException>(() => FindingLayout.ValidateTargetName(name));
        Assert.Throws<ArgumentException>(() => FindingLayout.RelativeDirectory(name, Signature()));
        Assert.Throws<ArgumentException>(() => FindingLayout.GetDirectory("root", name, Signature()));
    }

    [TestMethod]
    public void ValidateTargetName_TooLongOrNull_Throws()
    {
        Assert.AreEqual(new string('a', 100), FindingLayout.ValidateTargetName(new string('a', 100)));
        Assert.Throws<ArgumentException>(() => FindingLayout.ValidateTargetName(new string('a', 101)));
        Assert.Throws<ArgumentNullException>(() => FindingLayout.ValidateTargetName(null!));
    }

    // ------------------------------------------------------------------ finding

    [TestMethod]
    public void Create_Violation_CarriesWhatTheOracleReported()
    {
        Finding finding = NewFinding();

        Assert.AreEqual("zip", finding.Target);
        Assert.AreEqual(FindingKind.UnexpectedException, finding.Kind);
        Assert.AreEqual(Signature(), finding.Signature);
        Assert.AreEqual("Unexpected System.IndexOutOfRangeException: boom", finding.Message);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, finding.Input.ToArray());
        Assert.IsNull(finding.Minimized);
        Assert.AreEqual(42L, finding.Seed);
        Assert.AreEqual("powersharp-fuzz", finding.EngineName);
        Assert.AreEqual("0.1.0", finding.EngineVersion);
        Assert.AreEqual(s_first, finding.FirstSeen);
        Assert.AreEqual(s_first, finding.LastSeen);
    }

    [TestMethod]
    public void Create_InputBuffer_IsCopied()
    {
        byte[] buffer = [1, 2, 3];

        var finding = Finding.Create("zip", Violation(), buffer, 1, "e", "1", s_first);
        buffer[0] = 99;

        Assert.AreEqual((byte)1, finding.Input.Span[0]);
    }

    [TestMethod]
    public void Create_UnsafeTarget_Throws()
    {
        Assert.Throws<ArgumentException>(() => NewFinding("../escape"));
        Assert.Throws<ArgumentNullException>(() => Finding.Create("zip", null!, new byte[1], 1, "e", "1", s_first));
    }

    [TestMethod]
    public void With_Minimized_KeepsTheRest()
    {
        Finding finding = NewFinding() with { Minimized = new byte[] { 7 } };

        Assert.AreEqual((byte)7, finding.Minimized!.Value.Span[0]);
        Assert.AreEqual(Signature(), finding.Signature);
        Assert.Throws<ArgumentException>(() => _ = finding with { Target = "no/slash" });
    }

    // ------------------------------------------------------------------ meta.json

    [TestMethod]
    public void ToJson_Metadata_HasTheFieldsOfSr_Tst_006InFixedOrder()
    {
        Finding finding = NewFinding() with { LastSeen = s_last };

        string json = finding.ToMetadata().ToJson();

        string expected = $$"""
            {
              "schema": 1,
              "target": "zip",
              "kind": "UnexpectedException",
              "signature": "{{Signature().Hash}}",
              "exception": "System.IndexOutOfRangeException",
              "engine": "powersharp-fuzz",
              "engineVersion": "0.1.0",
              "seed": 42,
              "firstSeen": "2026-12-11T10:00:00.0000000Z",
              "lastSeen": "2026-12-11T11:30:15.1234567Z",
              "message": "Unexpected System.IndexOutOfRangeException: boom"
            }

            """;
        Assert.AreEqual(expected.ReplaceLineEndings("\n"), json);
    }

    [TestMethod]
    public void ToJson_TimesWithAnOffset_AreWrittenInUtc()
    {
        FindingMetadata metadata = NewFinding().ToMetadata() with { FirstSeen = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.FromHours(2)) };

        StringAssert.Contains(metadata.ToJson(), "\"firstSeen\": \"2026-12-11T10:00:00.0000000Z\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ToJson_MessageWithQuotesAndNewLines_IsEscapedAndAgreesWithParse()
    {
        FindingMetadata metadata = NewFinding().ToMetadata() with { Message = "a \"quoted\"\nline\\" };

        Assert.AreEqual(metadata, FindingMetadata.Parse(metadata.ToJson()));
    }

    [TestMethod]
    public void ToJson_LongMessage_IsCut()
    {
        FindingMetadata metadata = NewFinding().ToMetadata() with { Message = new string('m', 5000) };

        Assert.AreEqual(FindingMetadata.MaxMessageLength, FindingMetadata.Parse(metadata.ToJson()).Message.Length);
    }

    [TestMethod]
    public void ToJson_SameFinding_GivesTheSameBytes()
    {
        Assert.AreEqual(NewFinding().ToMetadata().ToJson(), NewFinding().ToMetadata().ToJson());
        Assert.IsTrue(NewFinding().ToMetadata().ToJson().EndsWith("}\n", StringComparison.Ordinal));
        Assert.IsFalse(NewFinding().ToMetadata().ToJson().Contains('\r', StringComparison.Ordinal));
    }

    [TestMethod]
    public void Parse_WrittenMetadata_RoundTrips()
    {
        FindingMetadata metadata = (NewFinding() with { LastSeen = s_last, Seed = long.MinValue }).ToMetadata();

        var parsed = FindingMetadata.Parse(metadata.ToJson());

        Assert.AreEqual(metadata, parsed);
        Assert.AreEqual(s_last, parsed.LastSeen);
        Assert.AreEqual(long.MinValue, parsed.Seed);
    }

    [TestMethod]
    public void Parse_FindingWithoutExceptionType_RoundTripsTheNull()
    {
        var violation = new OracleViolation(FindingKind.TimeBudgetExceeded, "slow", StackSignature.FromStackTraceText(FindingKind.TimeBudgetExceeded, null, null));
        FindingMetadata metadata = Finding.Create("cfb", violation, new byte[2], 5, "powersharp-fuzz", "0.1.0", s_first).ToMetadata();

        var parsed = FindingMetadata.Parse(metadata.ToJson());

        Assert.IsNull(parsed.ExceptionType);
        Assert.AreEqual(FindingKind.TimeBudgetExceeded, parsed.Kind);
        Assert.AreEqual(metadata, parsed);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("not json")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("{\"schema\": 2}")]
    [DataRow("{\"schema\": \"1\"}")]
    public void Parse_NotMetadata_ThrowsFormatException(string json)
    {
        Assert.Throws<FormatException>(() => FindingMetadata.Parse(json));
    }

    [TestMethod]
    public void Parse_UnknownKindOrBadTime_ThrowsFormatException()
    {
        string json = NewFinding().ToMetadata().ToJson();

        Assert.Throws<FormatException>(() => FindingMetadata.Parse(json.Replace("UnexpectedException", "Nothing", StringComparison.Ordinal)));
        Assert.Throws<FormatException>(() => FindingMetadata.Parse(json.Replace("2026-12-11T10:00:00.0000000Z", "yesterday", StringComparison.Ordinal)));
        Assert.Throws<FormatException>(() => FindingMetadata.Parse(json.Replace("\"target\": \"zip\"", "\"target\": 5", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void StackFile_SignatureText_ParsesBack()
    {
        Finding finding = NewFinding();

        Assert.AreEqual(finding.Signature, StackSignature.Parse(finding.Signature.Text));
        Assert.AreEqual(finding.ToMetadata().Signature, finding.Signature.Hash);
    }
}
