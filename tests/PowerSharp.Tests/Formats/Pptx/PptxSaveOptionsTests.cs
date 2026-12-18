// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Zip;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of <see cref="PptxSaveOptions"/> and the enumerations of <c>PptxEnums.cs</c> (spec 21 section 3.4, FR-PPTX-220, IR-PPTX-001, IR-PPTX-004, T21.09.01). The
/// defaults and the numeric values are typed from the API sketch of section 3.4, not read back from the code.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-220")]
[Requirement("IR-PPTX-001")]
[Requirement("IR-PPTX-004")]
public sealed class PptxSaveOptionsTests
{
    private static readonly string[] s_thumbnailMembers = ["Preserve", "RegenerateWhenAvailable", "Regenerate", "Remove"];
    private static readonly string[] s_namingMembers = ["Preserve", "Normalize"];
    private static readonly string[] s_macroMembers = ["DropWithWarning", "Fail"];
    private static readonly string[] s_conformanceMembers = ["AsLoaded", "Transitional", "Strict", "Ecma376First"];
    private static readonly string[] s_thumbnailNames = ["preserve", "regenerateWhenAvailable", "regenerate", "remove"];
    private static readonly string[] s_namingNames = ["preserve", "normalize"];
    private static readonly string[] s_macroNames = ["dropWithWarning", "fail"];
    private static readonly string[] s_compressionNames = ["optimal", "fastest", "smallestSize", "noCompression"];
    private static readonly string[] s_conformanceNames = ["asLoaded", "transitional", "strict", "ecma376First"];

    // ---- defaults (section 3.4) -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void New_HasTheDefaultsOfSection34()
    {
        var options = new PptxSaveOptions();

        Assert.AreEqual(OoxmlConformance.AsLoaded, options.Conformance);
        Assert.AreEqual(Zip64Mode.IfNecessary, options.Zip64);
        Assert.AreEqual(CompressionLevel.Optimal, options.Compression);
        Assert.AreEqual(ThumbnailPolicy.RegenerateWhenAvailable, options.Thumbnail);
        Assert.IsFalse(options.ForceRewrite);
        Assert.AreEqual(PartNamingPolicy.Preserve, options.PartNaming);
        Assert.AreEqual(MacroPolicy.DropWithWarning, options.Macros);
        Assert.AreEqual(new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), options.ZipTimestamp);
        Assert.AreEqual(DateTimeKind.Unspecified, options.ZipTimestamp.Kind);
    }

    [TestMethod]
    public void New_DefaultsPassValidate()
    {
        new PptxSaveOptions().Validate();
    }

    [TestMethod]
    public void ZipTimestamp_Default_IsTheMsDosEpochThatOfficeWrites()
    {
        // 1980-01-01 00:00:00 encodes as date 0x0021 and time 0x0000: ((1980-1980) << 9) | (1 << 5) | 1 = 0x21.
        DateTime epoch = new PptxSaveOptions().ZipTimestamp;
        int dosDate = ((epoch.Year - 1980) << 9) | (epoch.Month << 5) | epoch.Day;
        int dosTime = (epoch.Hour << 11) | (epoch.Minute << 5) | (epoch.Second / 2);

        Assert.AreEqual(0x0021, dosDate);
        Assert.AreEqual(0x0000, dosTime);
    }

    // ---- immutability and value semantics (IR-PPTX-001, IR-PPTX-004) -----------------------------------------------------------------

    [TestMethod]
    public void With_ChangesTheCopyAndNeverTheOriginal()
    {
        var original = new PptxSaveOptions();

        PptxSaveOptions copy = original with { Conformance = OoxmlConformance.Strict, ForceRewrite = true, Compression = CompressionLevel.SmallestSize };

        Assert.AreEqual(OoxmlConformance.AsLoaded, original.Conformance);
        Assert.IsFalse(original.ForceRewrite);
        Assert.AreEqual(CompressionLevel.Optimal, original.Compression);
        Assert.AreEqual(OoxmlConformance.Strict, copy.Conformance);
        Assert.IsTrue(copy.ForceRewrite);
        Assert.AreEqual(CompressionLevel.SmallestSize, copy.Compression);
        Assert.AreEqual(PartNamingPolicy.Preserve, copy.PartNaming, "A member that was not named keeps its value.");
    }

    [TestMethod]
    public void Equality_IsByValue()
    {
        var a = new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Remove, ZipTimestamp = new DateTime(2001, 2, 4, 6, 8, 10) };
        var b = new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Remove, ZipTimestamp = new DateTime(2001, 2, 4, 6, 8, 10) };

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, b with { Macros = MacroPolicy.Fail });
        Assert.AreNotEqual(new PptxSaveOptions(), a);
    }

    [TestMethod]
    public void Type_IsASealedRecord_AndTheEnumerationsLiveInTheFormatNamespace()
    {
        // IR-PPTX-001: sealed records, enums in PowerSharp.Formats.Pptx.
        Assert.IsTrue(typeof(PptxSaveOptions).IsSealed);
        Assert.IsNotNull(typeof(PptxSaveOptions).GetMethod("<Clone>$"), "A record has the compiler-generated clone method.");
        foreach (Type type in new[] { typeof(OoxmlConformance), typeof(ThumbnailPolicy), typeof(PartNamingPolicy), typeof(MacroPolicy) })
        {
            Assert.IsTrue(type.IsEnum, type.Name);
            Assert.AreEqual("PowerSharp.Formats.Pptx", type.Namespace, type.Name);
        }
    }

    [TestMethod]
    public void Type_HasNoFactory()
    {
        // IR-PPTX-004: no save-options factory; options are created with new and with.
        System.Reflection.MethodInfo[] statics = typeof(PptxSaveOptions).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly);
        foreach (System.Reflection.MethodInfo method in statics)
        {
            Assert.IsTrue(method.Name.StartsWith("op_", StringComparison.Ordinal), "Unexpected static member " + method.Name);
        }
    }

    // ---- the enumerations (names and values are stable) -------------------------------------------------------------------------------

    [TestMethod]
    public void Enumerations_HaveTheMembersAndValuesOfSection34InOrder()
    {
        CollectionAssert.AreEqual(s_thumbnailMembers, Enum.GetNames<ThumbnailPolicy>());
        CollectionAssert.AreEqual(s_namingMembers, Enum.GetNames<PartNamingPolicy>());
        CollectionAssert.AreEqual(s_macroMembers, Enum.GetNames<MacroPolicy>());
        CollectionAssert.AreEqual(s_conformanceMembers, Enum.GetNames<OoxmlConformance>());

        Assert.AreEqual(0, (int)ThumbnailPolicy.Preserve);
        Assert.AreEqual(1, (int)ThumbnailPolicy.RegenerateWhenAvailable);
        Assert.AreEqual(2, (int)ThumbnailPolicy.Regenerate);
        Assert.AreEqual(3, (int)ThumbnailPolicy.Remove);
        Assert.AreEqual(0, (int)PartNamingPolicy.Preserve);
        Assert.AreEqual(1, (int)PartNamingPolicy.Normalize);
        Assert.AreEqual(0, (int)MacroPolicy.DropWithWarning);
        Assert.AreEqual(1, (int)MacroPolicy.Fail);
    }

    [TestMethod]
    public void Enumerations_MapToTheNamesOfTheSaveRequest()
    {
        // Section 12.2: thumbnail (preserve, regenerateWhenAvailable, regenerate, remove), partNaming (preserve, normalize), macros (dropWithWarning, fail),
        // compression (optimal, fastest, smallestSize, noCompression). The agent layer lower-cases the first letter of the member name.
        static string Camel(string name)
        {
            return char.ToLowerInvariant(name[0]) + name[1..];
        }

        CollectionAssert.AreEquivalent(
            s_thumbnailNames,
            Enum.GetNames<ThumbnailPolicy>().Select(Camel).ToArray());
        CollectionAssert.AreEquivalent(s_namingNames, Enum.GetNames<PartNamingPolicy>().Select(Camel).ToArray());
        CollectionAssert.AreEquivalent(s_macroNames, Enum.GetNames<MacroPolicy>().Select(Camel).ToArray());
        CollectionAssert.AreEquivalent(
            s_compressionNames,
            Enum.GetNames<CompressionLevel>().Select(Camel).ToArray());
        CollectionAssert.AreEquivalent(
            s_conformanceNames,
            Enum.GetNames<OoxmlConformance>().Select(Camel).ToArray());
    }

    // ---- Validate (names the invalid member) -----------------------------------------------------------------------------------------

    [TestMethod]
    public void Validate_EveryDefinedValueOfEveryEnumerationPasses()
    {
        foreach (OoxmlConformance value in Enum.GetValues<OoxmlConformance>())
        {
            (new PptxSaveOptions() with { Conformance = value }).Validate();
        }

        foreach (Zip64Mode value in Enum.GetValues<Zip64Mode>())
        {
            (new PptxSaveOptions() with { Zip64 = value }).Validate();
        }

        foreach (CompressionLevel value in Enum.GetValues<CompressionLevel>())
        {
            (new PptxSaveOptions() with { Compression = value }).Validate();
        }

        foreach (ThumbnailPolicy value in Enum.GetValues<ThumbnailPolicy>())
        {
            (new PptxSaveOptions() with { Thumbnail = value }).Validate();
        }

        foreach (PartNamingPolicy value in Enum.GetValues<PartNamingPolicy>())
        {
            (new PptxSaveOptions() with { PartNaming = value }).Validate();
        }

        foreach (MacroPolicy value in Enum.GetValues<MacroPolicy>())
        {
            (new PptxSaveOptions() with { Macros = value }).Validate();
        }
    }

    [TestMethod]
    public void Validate_UndefinedConformance_NamesConformance()
    {
        AssertInvalid(new PptxSaveOptions { Conformance = (OoxmlConformance)4 }, "Conformance");
    }

    [TestMethod]
    public void Validate_UndefinedZip64_NamesZip64()
    {
        AssertInvalid(new PptxSaveOptions { Zip64 = (Zip64Mode)3 }, "Zip64");
    }

    [TestMethod]
    public void Validate_UndefinedCompression_NamesCompression()
    {
        AssertInvalid(new PptxSaveOptions { Compression = (CompressionLevel)4 }, "Compression");
    }

    [TestMethod]
    public void Validate_UndefinedThumbnail_NamesThumbnail()
    {
        AssertInvalid(new PptxSaveOptions { Thumbnail = (ThumbnailPolicy)4 }, "Thumbnail");
        AssertInvalid(new PptxSaveOptions { Thumbnail = (ThumbnailPolicy)(-1) }, "Thumbnail");
    }

    [TestMethod]
    public void Validate_UndefinedPartNaming_NamesPartNaming()
    {
        AssertInvalid(new PptxSaveOptions { PartNaming = (PartNamingPolicy)2 }, "PartNaming");
    }

    [TestMethod]
    public void Validate_UndefinedMacros_NamesMacros()
    {
        AssertInvalid(new PptxSaveOptions { Macros = (MacroPolicy)2 }, "Macros");
    }

    [TestMethod]
    public void Validate_ZipTimestampInsideTheMsDosRange_Passes()
    {
        // The first and the last instants that an MS-DOS date can hold: 1980-01-01 00:00:00 and 2107-12-31 23:59:58, and any kind.
        foreach (DateTime value in new[]
                 {
                     new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
                     new DateTime(2107, 12, 31, 23, 59, 58, DateTimeKind.Unspecified),
                     new DateTime(2107, 12, 31, 23, 59, 59, DateTimeKind.Unspecified),
                     new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc),
                     new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Local),
                 })
        {
            (new PptxSaveOptions() with { ZipTimestamp = value }).Validate();
        }
    }

    [TestMethod]
    public void Validate_ZipTimestampOutsideTheMsDosRange_NamesZipTimestamp()
    {
        foreach (DateTime value in new[]
                 {
                     new DateTime(1979, 12, 31, 23, 59, 59, DateTimeKind.Unspecified),
                     DateTime.MinValue,
                     new DateTime(2108, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
                     DateTime.MaxValue,
                 })
        {
            AssertInvalid(new PptxSaveOptions { ZipTimestamp = value }, "ZipTimestamp");
        }
    }

    [TestMethod]
    public void Validate_NamesTheFirstInvalidMemberInTheOrderOfTheDeclaration()
    {
        var options = new PptxSaveOptions { Macros = (MacroPolicy)9, Conformance = (OoxmlConformance)9, ZipTimestamp = DateTime.MinValue };

        AssertInvalid(options, "Conformance");
        AssertInvalid(options with { Conformance = OoxmlConformance.Strict }, "Macros");
        AssertInvalid(options with { Conformance = OoxmlConformance.Strict, Macros = MacroPolicy.Fail }, "ZipTimestamp");
    }

    [TestMethod]
    public void Validate_Message_NamesTheValueAndTheEnumeration()
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => (new PptxSaveOptions { Thumbnail = (ThumbnailPolicy)7 }).Validate());

        Assert.Contains("7", exception.Message);
        Assert.Contains("ThumbnailPolicy", exception.Message);
    }

    [TestMethod]
    public void ZipTimestamp_Validated_IsAcceptedByTheZipWriterOptions()
    {
        // The timestamp that Validate accepts must be one that chapter 06's ZIP writer accepts too (FR-PPTX-225 passes it through unchanged).
        var options = new PptxSaveOptions { ZipTimestamp = new DateTime(2107, 12, 31, 23, 59, 58) };
        options.Validate();

        (new ZipWriteOptions { EntryTimestamp = options.ZipTimestamp }).Validate();
    }

    private static void AssertInvalid(PptxSaveOptions options, string parameterName)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual(parameterName, exception.ParamName);
    }
}
