// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Placeholders;

/// <summary>
/// Tests of the placeholder value type and its enumerations: defaults, the effective index, equality and the retention of an
/// unknown type token (T07.02.01, FR-DOM-100, FR-DOM-101, FR-DOM-111, SR-DOM-030..033).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-100")]
[Requirement("FR-DOM-101")]
[Requirement("FR-DOM-111")]
public sealed class PlaceholderTests
{
    private static readonly string[] s_schemaTokens =
    [
        "obj", "title", "body", "ctrTitle", "subTitle", "dt", "sldNum", "ftr", "hdr", "chart", "tbl", "clipArt", "dgm", "media",
        "sldImg", "pic",
    ];

    private static readonly string[] s_typeNames =
    [
        "Object", "Title", "Body", "CenteredTitle", "Subtitle", "DateTime", "SlideNumber", "Footer", "Header", "Chart",
        "Table", "ClipArt", "Diagram", "Media", "SlideImage", "Picture", "Unknown",
    ];

    private static readonly string[] s_kindNames =
        ["Content", "VerticalContent", "Text", "VerticalText", "Picture", "Chart", "Table", "SmartArt", "Media", "OnlineImage"];

    private static readonly string[] s_sizeNames = ["Full", "Half", "Quarter"];

    private static readonly string[] s_orientationNames = ["Horizontal", "Vertical"];

    // ---- Defaults ----

    [TestMethod]
    public void Default_IsTheSchemaDefaultMarker()
    {
        Placeholder placeholder = new();

        Assert.AreEqual(PlaceholderType.Object, placeholder.Type);
        Assert.IsNull(placeholder.Index);
        Assert.AreEqual(PlaceholderOrientation.Horizontal, placeholder.Orientation);
        Assert.AreEqual(PlaceholderSize.Full, placeholder.Size);
        Assert.IsFalse(placeholder.HasCustomPrompt);
        Assert.AreEqual("obj", placeholder.TypeToken);
        Assert.AreEqual(placeholder, default(Placeholder));
    }

    [TestMethod]
    public void Constructor_KeepsEveryMember()
    {
        var placeholder = new Placeholder(
            PlaceholderType.Picture, 13u, PlaceholderOrientation.Vertical, PlaceholderSize.Quarter, HasCustomPrompt: true);

        Assert.AreEqual(PlaceholderType.Picture, placeholder.Type);
        Assert.AreEqual(13u, placeholder.Index);
        Assert.AreEqual(PlaceholderOrientation.Vertical, placeholder.Orientation);
        Assert.AreEqual(PlaceholderSize.Quarter, placeholder.Size);
        Assert.IsTrue(placeholder.HasCustomPrompt);
    }

    // ---- Index ----

    [TestMethod]
    public void EffectiveIndex_IsZeroWhenIdxIsAbsent_AndTheIndexOtherwise()
    {
        Assert.AreEqual(0u, new Placeholder().EffectiveIndex);
        Assert.AreEqual(0u, new Placeholder(Index: 0).EffectiveIndex);
        Assert.AreEqual(1u, new Placeholder(Index: 1).EffectiveIndex);
        Assert.AreEqual(uint.MaxValue, new Placeholder(Index: uint.MaxValue).EffectiveIndex);
    }

    [TestMethod]
    public void AbsentIndex_AndIndexZero_AreDifferentValuesThatBindAlike()
    {
        var absent = new Placeholder(PlaceholderType.Title);
        var zero = new Placeholder(PlaceholderType.Title, Index: 0);

        Assert.IsNull(absent.Index);
        Assert.AreEqual(0u, zero.Index);
        Assert.AreNotEqual(absent, zero);
        Assert.AreEqual(absent.EffectiveIndex, zero.EffectiveIndex);
    }

    [TestMethod]
    public void NoLayoutCounterpart_Is4294967295()
    {
        Assert.AreEqual(4294967295u, Placeholder.NoLayoutCounterpart);
        Assert.AreEqual(Placeholder.NoLayoutCounterpart, new Placeholder(Index: Placeholder.NoLayoutCounterpart).EffectiveIndex);
    }

    // ---- Equality ----

    [TestMethod]
    public void Equality_ComparesEveryMember()
    {
        var baseline = new Placeholder(PlaceholderType.Body, 1u, PlaceholderOrientation.Vertical, PlaceholderSize.Half, true);
        var same = new Placeholder(PlaceholderType.Body, 1u, PlaceholderOrientation.Vertical, PlaceholderSize.Half, true);

        Assert.AreEqual(baseline, same);
        Assert.IsTrue(baseline == same);
        Assert.IsFalse(baseline != same);
        Assert.AreEqual(baseline.GetHashCode(), same.GetHashCode());

        Assert.AreNotEqual(baseline, baseline with { Type = PlaceholderType.Title });
        Assert.AreNotEqual(baseline, baseline with { Index = 2u });
        Assert.AreNotEqual(baseline, baseline with { Index = null });
        Assert.AreNotEqual(baseline, baseline with { Orientation = PlaceholderOrientation.Horizontal });
        Assert.AreNotEqual(baseline, baseline with { Size = PlaceholderSize.Full });
        Assert.AreNotEqual(baseline, baseline with { HasCustomPrompt = false });
    }

    [TestMethod]
    public void IsReadonlyRecordStruct()
    {
        Assert.IsTrue(typeof(Placeholder).IsValueType);
        Assert.IsTrue(typeof(Placeholder).IsDefined(typeof(System.Runtime.CompilerServices.IsReadOnlyAttribute), inherit: false));
    }

    // ---- Type tokens ----

    [TestMethod]
    public void FromTypeToken_MapsEverySchemaTokenOneToOne()
    {
        Assert.AreEqual(16, s_schemaTokens.Length);
        for (int i = 0; i < s_schemaTokens.Length; i++)
        {
            var placeholder = Placeholder.FromTypeToken(s_schemaTokens[i]);

            Assert.AreEqual((PlaceholderType)i, placeholder.Type, s_schemaTokens[i]);
            Assert.AreEqual(s_schemaTokens[i], placeholder.TypeToken);
            Assert.AreEqual(new Placeholder((PlaceholderType)i), placeholder);
        }
    }

    [TestMethod]
    public void FromTypeToken_MapsTheDocumentedMembers()
    {
        Assert.AreEqual(PlaceholderType.Object, Placeholder.FromTypeToken("obj").Type);
        Assert.AreEqual(PlaceholderType.Title, Placeholder.FromTypeToken("title").Type);
        Assert.AreEqual(PlaceholderType.CenteredTitle, Placeholder.FromTypeToken("ctrTitle").Type);
        Assert.AreEqual(PlaceholderType.Subtitle, Placeholder.FromTypeToken("subTitle").Type);
        Assert.AreEqual(PlaceholderType.DateTime, Placeholder.FromTypeToken("dt").Type);
        Assert.AreEqual(PlaceholderType.SlideNumber, Placeholder.FromTypeToken("sldNum").Type);
        Assert.AreEqual(PlaceholderType.Footer, Placeholder.FromTypeToken("ftr").Type);
        Assert.AreEqual(PlaceholderType.Header, Placeholder.FromTypeToken("hdr").Type);
        Assert.AreEqual(PlaceholderType.ClipArt, Placeholder.FromTypeToken("clipArt").Type);
        Assert.AreEqual(PlaceholderType.Diagram, Placeholder.FromTypeToken("dgm").Type);
        Assert.AreEqual(PlaceholderType.SlideImage, Placeholder.FromTypeToken("sldImg").Type);
        Assert.AreEqual(PlaceholderType.Picture, Placeholder.FromTypeToken("pic").Type);
    }

    [TestMethod]
    public void FromTypeToken_TheCameoExtension_IsUnknownAndKeepsItsSpelling()
    {
        var placeholder = Placeholder.FromTypeToken("cameo", index: 14u);

        Assert.AreEqual(PlaceholderType.Unknown, placeholder.Type);
        Assert.AreEqual("cameo", placeholder.TypeToken);
        Assert.AreEqual(14u, placeholder.Index);
        Assert.AreEqual(14u, placeholder.EffectiveIndex);
    }

    [TestMethod]
    public void FromTypeToken_OtherSpellings_AreUnknownAndKeepThem()
    {
        foreach (string token in new[] { "Title", "OBJ", "ctrtitle", " title", "title ", "", "x" })
        {
            var placeholder = Placeholder.FromTypeToken(token);

            Assert.AreEqual(PlaceholderType.Unknown, placeholder.Type, token);
            Assert.AreEqual(token, placeholder.TypeToken);
        }
    }

    [TestMethod]
    public void FromTypeToken_KeepsTheOtherMembers()
    {
        var placeholder = Placeholder.FromTypeToken("tbl", 3u, PlaceholderOrientation.Vertical, PlaceholderSize.Half, true);

        Assert.AreEqual(new Placeholder(PlaceholderType.Table, 3u, PlaceholderOrientation.Vertical, PlaceholderSize.Half, true), placeholder);
    }

    [TestMethod]
    public void FromTypeToken_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Placeholder.FromTypeToken(null!));
    }

    [TestMethod]
    public void UnknownType_EqualityComparesTheToken()
    {
        var cameo = Placeholder.FromTypeToken("cameo", 1u);

        Assert.AreEqual(cameo, Placeholder.FromTypeToken("cameo", 1u));
        Assert.AreEqual(cameo.GetHashCode(), Placeholder.FromTypeToken("cameo", 1u).GetHashCode());
        Assert.AreNotEqual(cameo, Placeholder.FromTypeToken("other", 1u));
        Assert.AreNotEqual(cameo, new Placeholder(PlaceholderType.Unknown, 1u));
        Assert.AreEqual(string.Empty, new Placeholder(PlaceholderType.Unknown).TypeToken);
    }

    [TestMethod]
    public void With_ChangingFromUnknownToAKnownType_DropsTheKeptToken()
    {
        var cameo = Placeholder.FromTypeToken("cameo", 1u);

        Placeholder title = cameo with { Type = PlaceholderType.Title };

        Assert.AreEqual("title", title.TypeToken);
        Assert.AreEqual(new Placeholder(PlaceholderType.Title, 1u), title);
        Assert.AreEqual(new Placeholder(PlaceholderType.Title, 1u).GetHashCode(), title.GetHashCode());

        // Changing another member keeps the spelling; going to Unknown from a known type has no spelling to keep.
        Assert.AreEqual("cameo", (cameo with { Index = 2u }).TypeToken);
        Assert.AreEqual(string.Empty, (title with { Type = PlaceholderType.Unknown }).TypeToken);
    }

    [TestMethod]
    public void TypeToken_OfAnUndefinedMember_IsEmpty()
    {
        Assert.AreEqual(string.Empty, new Placeholder((PlaceholderType)99).TypeToken);
    }

    // ---- Enumerations ----

    [TestMethod]
    public void PlaceholderType_HasTheSixteenSchemaMembersAndUnknown_WithStableValues()
    {
        string[] names = Enum.GetNames<PlaceholderType>();

        Assert.AreEqual(17, names.Length);
        Assert.AreEqual(0, (int)PlaceholderType.Object);
        Assert.AreEqual(16, (int)PlaceholderType.Unknown);
        CollectionAssert.AreEqual(
            s_typeNames,
            names);
    }

    [TestMethod]
    public void PlaceholderKind_HasTheTenKindsOfChapterSevenWithStableValues()
    {
        CollectionAssert.AreEqual(
            s_kindNames,
            Enum.GetNames<PlaceholderKind>());
        Assert.AreEqual(0, (int)PlaceholderKind.Content);
        Assert.AreEqual(9, (int)PlaceholderKind.OnlineImage);
    }

    [TestMethod]
    public void SizeAndOrientation_HaveTheSchemaDefaultsAsTheirZeroValues()
    {
        Assert.AreEqual(PlaceholderSize.Full, Enum.GetValues<PlaceholderSize>()[0]);
        Assert.AreEqual(PlaceholderOrientation.Horizontal, Enum.GetValues<PlaceholderOrientation>()[0]);
        CollectionAssert.AreEqual(s_sizeNames, Enum.GetNames<PlaceholderSize>());
        CollectionAssert.AreEqual(s_orientationNames, Enum.GetNames<PlaceholderOrientation>());
    }

    [TestMethod]
    public void SizeAndOrientationTokens_MapOneToOne()
    {
        Assert.AreEqual("full", PlaceholderTokens.ToToken(PlaceholderSize.Full));
        Assert.AreEqual("half", PlaceholderTokens.ToToken(PlaceholderSize.Half));
        Assert.AreEqual("quarter", PlaceholderTokens.ToToken(PlaceholderSize.Quarter));
        Assert.AreEqual("horz", PlaceholderTokens.ToToken(PlaceholderOrientation.Horizontal));
        Assert.AreEqual("vert", PlaceholderTokens.ToToken(PlaceholderOrientation.Vertical));

        Assert.IsTrue(PlaceholderTokens.TryParse("half", out PlaceholderSize size));
        Assert.AreEqual(PlaceholderSize.Half, size);
        Assert.IsTrue(PlaceholderTokens.TryParse("vert", out PlaceholderOrientation orientation));
        Assert.AreEqual(PlaceholderOrientation.Vertical, orientation);

        Assert.IsFalse(PlaceholderTokens.TryParse("Half", out size));
        Assert.AreEqual(PlaceholderSize.Full, size);
        Assert.IsFalse(PlaceholderTokens.TryParse("diag", out orientation));
        Assert.AreEqual(PlaceholderOrientation.Horizontal, orientation);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PlaceholderTokens.ToToken((PlaceholderSize)7));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PlaceholderTokens.ToToken((PlaceholderOrientation)7));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PlaceholderTokens.ToToken(PlaceholderType.Unknown));
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderTokens.TryParse(null!, out PlaceholderSize _));
    }
}
