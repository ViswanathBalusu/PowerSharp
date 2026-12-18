// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the mapper of the custom properties part (<see cref="CustomPropertiesMapper"/>, T07.17.03, SR-DOM-064, SR-DOM-065, FR-DOM-185, FR-DOM-186, FR-DOM-190):
/// one case for each variant element, the <c>pid</c> and <c>fmtid</c> rules, <c>linkTarget</c>, duplicate names, and the raw variants that raise PS0713.
/// The expected values are written out from the variant types of ECMA-376 Part 1 section 22.4, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-064")]
[Requirement("SR-DOM-065")]
[Requirement("FR-DOM-185")]
[Requirement("FR-DOM-186")]
[Requirement("FR-DOM-190")]
public sealed class CustomPropertiesMapperTests
{
    private const string Cu = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";
    private const string Vt = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";
    private const string FormatId = "{D5CDD505-2E9C-101B-9397-08002B2CF9AE}";
    private const string PartName = "/docProps/custom.xml";

    private static readonly XNamespace s_cu = Cu;
    private static readonly XNamespace s_vt = Vt;

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string Part(string children)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Properties xmlns=\"" + Cu + "\" xmlns:vt=\"" + Vt + "\">" + children + "</Properties>";
    }

    private static string Property(string name, string variant, int pid = 2, string extra = "")
    {
        return "<property fmtid=\"" + FormatId + "\" pid=\"" + pid.ToString(CultureInfo.InvariantCulture) + "\" name=\"" + name + "\"" + extra + ">" + variant + "</property>";
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static DocumentProperties Read(string xml, RecordingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var target = new DocumentProperties();
        CustomPropertiesMapper.Read(context, reader, target);
        return target;
    }

    // Reads a single property with the given variant element and returns its value.
    private static PropertyValue ReadValue(string variant, RecordingDiagnosticsSink? sink = null)
    {
        DocumentProperties properties = Read(Part(Property("p", variant)), sink);
        Assert.AreEqual(1, properties.Custom.Count);
        return properties.Custom["p"].Value;
    }

    private static string Write(DocumentProperties source)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        CustomPropertiesMapper.Write(source, scope, stream);
        sink.AssertNone();
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static XElement Root(DocumentProperties source)
    {
        return XDocument.Parse(Write(source)).Root!;
    }

    // The variant element that the writer wrote for the only property of the set.
    private static XElement WrittenVariant(PropertyValue value)
    {
        var properties = new DocumentProperties();
        _ = properties.Custom.Set("p", value);
        return Root(properties).Element(s_cu + "property")!.Elements().Single();
    }

    // ---- reading: one case for each variant element ----------------------------------------------------------------------------------

    [TestMethod]
    public void Read_StringVariants_AreStrings()
    {
        Assert.AreEqual(PropertyValue.From("wide"), ReadValue("<vt:lpwstr>wide</vt:lpwstr>"));
        Assert.AreEqual(PropertyValue.From("narrow"), ReadValue("<vt:lpstr>narrow</vt:lpstr>"));
        Assert.AreEqual(PropertyValue.From("basic"), ReadValue("<vt:bstr>basic</vt:bstr>"));
        Assert.AreEqual(PropertyValue.From(string.Empty), ReadValue("<vt:lpwstr/>"));
        Assert.AreEqual(PropertyValue.From("  keeps space  "), ReadValue("<vt:lpwstr>  keeps space  </vt:lpwstr>"));
    }

    [TestMethod]
    public void Read_SignedIntegerVariants_AreInt32()
    {
        Assert.AreEqual(PropertyValue.From(-128), ReadValue("<vt:i1>-128</vt:i1>"));
        Assert.AreEqual(PropertyValue.From(32767), ReadValue("<vt:i2>32767</vt:i2>"));
        Assert.AreEqual(PropertyValue.From(int.MinValue), ReadValue("<vt:i4>-2147483648</vt:i4>"));
        Assert.AreEqual(PropertyValue.From(42), ReadValue("<vt:int>42</vt:int>"));
        Assert.AreEqual(PropertyValue.From(7), ReadValue("<vt:i4> +7 </vt:i4>"));
    }

    [TestMethod]
    public void Read_Int64Variant_IsInt64()
    {
        Assert.AreEqual(PropertyValue.From(9223372036854775807L), ReadValue("<vt:i8>9223372036854775807</vt:i8>"));
        Assert.AreEqual(PropertyValue.From(long.MinValue), ReadValue("<vt:i8>-9223372036854775808</vt:i8>"));
    }

    [TestMethod]
    public void Read_UnsignedIntegerVariants_AreUInt32AndUInt64()
    {
        Assert.AreEqual(PropertyValue.From(255u), ReadValue("<vt:ui1>255</vt:ui1>"));
        Assert.AreEqual(PropertyValue.From(65535u), ReadValue("<vt:ui2>65535</vt:ui2>"));
        Assert.AreEqual(PropertyValue.From(4294967295u), ReadValue("<vt:ui4>4294967295</vt:ui4>"));
        Assert.AreEqual(PropertyValue.From(1u), ReadValue("<vt:uint>1</vt:uint>"));
        Assert.AreEqual(PropertyValue.From(18446744073709551615UL), ReadValue("<vt:ui8>18446744073709551615</vt:ui8>"));
    }

    [TestMethod]
    public void Read_FloatingPointVariants_AreSingleAndDouble()
    {
        Assert.AreEqual(PropertyValue.From(1.5f), ReadValue("<vt:r4>1.5</vt:r4>"));
        Assert.AreEqual(PropertyValue.From(0.1f), ReadValue("<vt:r4>0.1</vt:r4>"));
        Assert.AreEqual(PropertyValue.From(-2.25), ReadValue("<vt:r8>-2.25</vt:r8>"));
        Assert.AreEqual(PropertyValue.From(1e300), ReadValue("<vt:r8>1E300</vt:r8>"));
        Assert.AreEqual(PropertyValue.From(double.PositiveInfinity), ReadValue("<vt:r8>INF</vt:r8>"));
        Assert.AreEqual(PropertyValue.From(double.NegativeInfinity), ReadValue("<vt:r8>-INF</vt:r8>"));
        Assert.IsTrue(ReadValue("<vt:r8>NaN</vt:r8>").TryGet(out double nan) && double.IsNaN(nan));
        Assert.IsTrue(ReadValue("<vt:r4>NaN</vt:r4>").TryGet(out float single) && float.IsNaN(single));
    }

    [TestMethod]
    public void Read_DecimalVariant_KeepsTheScaleOfTheText()
    {
        PropertyValue value = ReadValue("<vt:decimal>2.50</vt:decimal>");

        Assert.AreEqual(PropertyValueKind.Decimal, value.Kind);
        Assert.IsTrue(value.TryGet(out decimal amount));
        Assert.AreEqual(2.50m, amount);
        Assert.AreEqual("2.50", amount.ToString(CultureInfo.InvariantCulture));
        Assert.AreEqual(PropertyValue.From(-0.001m), ReadValue("<vt:decimal>-0.001</vt:decimal>"));
    }

    [TestMethod]
    public void Read_CurrencyVariant_IsCurrency()
    {
        PropertyValue plain = ReadValue("<vt:cy>12.3456</vt:cy>");
        PropertyValue dollars = ReadValue("<vt:cy>$7.5</vt:cy>");
        PropertyValue negative = ReadValue("<vt:cy>-$0.0001</vt:cy>");

        Assert.AreEqual(PropertyValue.FromCurrency(12.3456m), plain);
        Assert.AreEqual(PropertyValue.FromCurrency(7.5m), dollars);
        Assert.AreEqual(PropertyValue.FromCurrency(-0.0001m), negative);
        Assert.AreEqual(PropertyValueKind.Currency, plain.Kind);
    }

    [TestMethod]
    public void Read_BooleanVariant_IsBoolean()
    {
        Assert.AreEqual(PropertyValue.From(true), ReadValue("<vt:bool>true</vt:bool>"));
        Assert.AreEqual(PropertyValue.From(false), ReadValue("<vt:bool>false</vt:bool>"));
        Assert.AreEqual(PropertyValue.From(true), ReadValue("<vt:bool>1</vt:bool>"));
        Assert.AreEqual(PropertyValue.From(false), ReadValue("<vt:bool>0</vt:bool>"));
    }

    [TestMethod]
    public void Read_DateVariants_AreDateTime()
    {
        var utc = new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.Zero);

        Assert.AreEqual(PropertyValue.From(utc), ReadValue("<vt:filetime>2021-03-04T05:06:07Z</vt:filetime>"));
        Assert.AreEqual(PropertyValue.From(utc), ReadValue("<vt:date>2021-03-04T05:06:07Z</vt:date>"));
        Assert.AreEqual(PropertyValue.From(utc), ReadValue("<vt:filetime>2021-03-04T07:06:07+02:00</vt:filetime>"));
        Assert.AreEqual(PropertyValue.From(utc), ReadValue("<vt:filetime>2021-03-04T05:06:07</vt:filetime>"), "A floating time is read as UTC.");
        Assert.AreEqual(PropertyValue.From(utc.AddTicks(5_000_000)), ReadValue("<vt:filetime>2021-03-04T05:06:07.5Z</vt:filetime>"));
    }

    [TestMethod]
    public void Read_ClsidVariant_IsGuid()
    {
        var guid = new Guid("0f1e2d3c-4b5a-6978-8a9b-acbdcedfe0f1");

        Assert.AreEqual(PropertyValue.From(guid), ReadValue("<vt:clsid>{0F1E2D3C-4B5A-6978-8A9B-ACBDCEDFE0F1}</vt:clsid>"));
        Assert.AreEqual(PropertyValue.From(guid), ReadValue("<vt:clsid>0f1e2d3c-4b5a-6978-8a9b-acbdcedfe0f1</vt:clsid>"));
    }

    [TestMethod]
    public void Read_BlobVariants_AreBlob()
    {
        byte[] bytes = [0, 1, 2, 3, 250, 251];

        PropertyValue blob = ReadValue("<vt:blob>AAECA/r7</vt:blob>");

        Assert.IsTrue(blob.TryGet(out ReadOnlyMemory<byte> read));
        CollectionAssert.AreEqual(bytes, read.ToArray());
        Assert.AreEqual(PropertyValue.From(bytes), ReadValue("<vt:oblob>AAEC\r\nA/r7</vt:oblob>"), "White space inside the base64 text is ignored.");
        Assert.AreEqual(PropertyValue.From(Array.Empty<byte>()), ReadValue("<vt:blob/>"));
    }

    [TestMethod]
    public void Read_ErrorVariant_IsError()
    {
        Assert.AreEqual(PropertyValue.FromError(0x800A07D0u), ReadValue("<vt:error>0x800A07D0</vt:error>"));
        Assert.AreEqual(PropertyValue.FromError(0x2Au), ReadValue("<vt:error>0x2a</vt:error>"));
        Assert.AreEqual(PropertyValue.FromError(10u), ReadValue("<vt:error>10</vt:error>"));
    }

    // ---- reading: raw variants and PS0713 --------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_VariantsWithoutAKind_AreRawAndReportedOncePerFile()
    {
        var sink = new RecordingDiagnosticsSink();
        string vector = "<vt:vector size=\"2\" baseType=\"i4\"><vt:i4>1</vt:i4><vt:i4>2</vt:i4></vt:vector>";

        DocumentProperties properties = Read(
            Part(Property("vec", vector, 2) + Property("nothing", "<vt:null/>", 3) + Property("empty", "<vt:empty/>", 4) + Property("array", "<vt:array lBounds=\"0\" uBounds=\"1\" type=\"i4\"><vt:i4>1</vt:i4><vt:i4>2</vt:i4></vt:array>", 5)),
            sink);

        Assert.AreEqual(4, properties.Custom.Count);
        foreach (CustomProperty property in properties.Custom)
        {
            Assert.AreEqual(PropertyValueKind.Raw, property.Value.Kind, property.Name);
        }

        Assert.IsTrue(properties.Custom["vec"].Value.TryGetRaw(out string? xml));
        var element = XElement.Parse(xml);
        Assert.AreEqual(s_vt + "vector", element.Name);
        Assert.AreEqual("i4", (string?)element.Attribute("baseType"));
        AssertSequence(element.Elements(s_vt + "i4").Select(static item => item.Value), "1", "2");
        sink.AssertCount("PS0713", 1);
    }

    [TestMethod]
    public void Read_VariantOutsideTheVariantTypesNamespace_IsRaw()
    {
        var sink = new RecordingDiagnosticsSink();

        PropertyValue value = ReadValue("<x:thing xmlns:x=\"urn:example:x\" a=\"1\">t</x:thing>", sink);

        Assert.IsTrue(value.TryGetRaw(out string? xml));
        var element = XElement.Parse(xml);
        Assert.AreEqual((XNamespace)"urn:example:x" + "thing", element.Name);
        Assert.AreEqual("t", element.Value);
        sink.AssertCount("PS0713", 1);
    }

    [TestMethod]
    [DataRow("<vt:i4>abc</vt:i4>")]
    [DataRow("<vt:i4>2147483648</vt:i4>")]
    [DataRow("<vt:i1>200</vt:i1>")]
    [DataRow("<vt:ui2>-1</vt:ui2>")]
    [DataRow("<vt:ui8>18446744073709551616</vt:ui8>")]
    [DataRow("<vt:r8>fast</vt:r8>")]
    [DataRow("<vt:r4>1E50</vt:r4>")]
    [DataRow("<vt:decimal>1e5</vt:decimal>")]
    [DataRow("<vt:cy>1.00001</vt:cy>")]
    [DataRow("<vt:bool>maybe</vt:bool>")]
    [DataRow("<vt:filetime>yesterday</vt:filetime>")]
    [DataRow("<vt:clsid>not-a-guid</vt:clsid>")]
    [DataRow("<vt:blob>!!!</vt:blob>")]
    [DataRow("<vt:error>0x123456789</vt:error>")]
    public void Read_SimpleVariantWithTextOfAnotherType_IsKeptRaw(string variant)
    {
        var sink = new RecordingDiagnosticsSink();

        PropertyValue value = ReadValue(variant, sink);

        Assert.AreEqual(PropertyValueKind.Raw, value.Kind);
        Assert.IsTrue(value.TryGetRaw(out string? xml));
        string local = variant.Substring(4, variant.IndexOf('>', StringComparison.Ordinal) - 4);
        Assert.AreEqual(local, XElement.Parse(xml).Name.LocalName);
        sink.AssertCount("PS0713", 1);
    }

    // ---- reading: names, pid, link target, duplicates -------------------------------------------------------------------------------

    [TestMethod]
    public void Read_PropertiesKeepOrderNamePidAndLinkTarget()
    {
        DocumentProperties properties = Read(Part(
            Property("Zeta", "<vt:lpwstr>z</vt:lpwstr>", 7)
            + Property("alpha", "<vt:i4>1</vt:i4>", 3, " linkTarget=\"Sheet1!A1\"")
            + Property("Mid", "<vt:bool>true</vt:bool>", 11)));

        CustomProperty[] items = [.. properties.Custom];
        AssertSequence(items.Select(static item => item.Name), "Zeta", "alpha", "Mid");
        AssertSequence(items.Select(static item => item.Pid), 7, 3, 11);
        Assert.IsNull(items[0].LinkTarget);
        Assert.AreEqual("Sheet1!A1", items[1].LinkTarget);
    }

    [TestMethod]
    public void Read_MissingPid_TakesTheNextFree()
    {
        DocumentProperties properties = Read(Part(
            "<property fmtid=\"" + FormatId + "\" name=\"a\"><vt:i4>1</vt:i4></property>"
            + Property("b", "<vt:i4>2</vt:i4>", 9)
            + "<property fmtid=\"" + FormatId + "\" name=\"c\"><vt:i4>3</vt:i4></property>"));

        AssertSequence(properties.Custom.Select(static item => item.Pid), 2, 9, 10);
    }

    [TestMethod]
    public void Read_PidBelowTwoOrRepeated_IsRenumbered()
    {
        DocumentProperties properties = Read(Part(
            Property("a", "<vt:i4>1</vt:i4>", 5) + Property("b", "<vt:i4>2</vt:i4>", 5) + Property("c", "<vt:i4>3</vt:i4>", 1) + Property("d", "<vt:i4>4</vt:i4>", 0)));

        int[] pids = [.. properties.Custom.Select(static item => item.Pid)];
        Assert.AreEqual(5, pids[0]);
        Assert.AreEqual(4, pids.Distinct().Count());
        Assert.IsTrue(pids.All(static pid => pid >= 2));
    }

    [TestMethod]
    public void Read_DuplicateNames_KeepTheFirstAndPreserveTheOthers()
    {
        var sink = new RecordingDiagnosticsSink();

        DocumentProperties properties = Read(Part(
            Property("Name", "<vt:lpwstr>first</vt:lpwstr>", 2)
            + Property("NAME", "<vt:lpwstr>second</vt:lpwstr>", 3)
            + Property("name", "<vt:lpwstr>third</vt:lpwstr>", 4)), sink);

        Assert.AreEqual(1, properties.Custom.Count);
        Assert.AreEqual(PropertyValue.From("first"), properties.Custom["name"].Value);
        PreservedPayload[] kept = [.. properties.Preserved];
        Assert.HasCount(2, kept);
        Assert.IsTrue(kept.All(static payload => payload.LocalName == "property" && payload.Anchor.Kind == PreservedAnchorKind.PartLevel));
        Assert.Contains("second", kept[0].Text!);
        sink.AssertCount("PS0714", 1);
    }

    [TestMethod]
    public void Read_PropertyWithoutUsableName_IsPreservedNotLost()
    {
        string longName = new('n', CustomPropertyCollection.MaxNameLength + 1);

        DocumentProperties properties = Read(Part(
            "<property fmtid=\"" + FormatId + "\" pid=\"2\"><vt:i4>1</vt:i4></property>"
            + Property(string.Empty, "<vt:i4>2</vt:i4>", 3)
            + Property(longName, "<vt:i4>3</vt:i4>", 4)
            + Property("ok", "<vt:i4>4</vt:i4>", 5)));

        Assert.AreEqual(1, properties.Custom.Count);
        Assert.IsTrue(properties.Custom.Contains("ok"));
        Assert.AreEqual(3, properties.Preserved.Count);
    }

    [TestMethod]
    public void Read_NameOf255CodeUnits_IsAccepted()
    {
        string name = new('n', CustomPropertyCollection.MaxNameLength);

        DocumentProperties properties = Read(Part(Property(name, "<vt:i4>1</vt:i4>")));

        Assert.IsTrue(properties.Custom.Contains(name));
    }

    [TestMethod]
    public void Read_PropertyWithoutVariant_IsPreserved()
    {
        DocumentProperties properties = Read(Part("<property fmtid=\"" + FormatId + "\" pid=\"2\" name=\"bare\"/>" + Property("ok", "<vt:i4>4</vt:i4>", 3)));

        Assert.AreEqual(1, properties.Custom.Count);
        PreservedPayload kept = properties.Preserved.Single();
        Assert.Contains("bare", kept.Text!);
    }

    [TestMethod]
    public void Read_SecondVariantInAProperty_IsIgnored()
    {
        DocumentProperties properties = Read(Part(Property("p", "<vt:i4>1</vt:i4><vt:lpwstr>extra</vt:lpwstr>") + Property("q", "<vt:i4>2</vt:i4>", 3)));

        Assert.AreEqual(PropertyValue.From(1), properties.Custom["p"].Value);
        Assert.AreEqual(PropertyValue.From(2), properties.Custom["q"].Value);
    }

    [TestMethod]
    public void Read_MoreThanTheLimit_Throws()
    {
        var limits = new ResourceLimits { MaxCustomProperties = 2 };

        string xml = Part(Property("a", "<vt:i4>1</vt:i4>", 2) + Property("b", "<vt:i4>1</vt:i4>", 3) + Property("c", "<vt:i4>1</vt:i4>", 4));

        _ = Assert.Throws<ResourceLimitExceededException>(() =>
        {
            _ = Read(xml, limits: limits);
        });
    }

    [TestMethod]
    public void Read_UnknownRootChildren_AreKept()
    {
        DocumentProperties properties = Read(Part(Property("a", "<vt:i4>1</vt:i4>") + "<x:other xmlns:x=\"urn:example:x\">1</x:other>"));

        Assert.AreEqual(1, properties.Custom.Count);
        Assert.AreEqual("other", properties.Preserved.Single().LocalName);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_NewValues_AreWrittenAsTheVariantOfTheirKind()
    {
        Assert.AreEqual(("lpwstr", "text & more"), Describe(PropertyValue.From("text & more")));
        Assert.AreEqual(("i4", "-5"), Describe(PropertyValue.From(-5)));
        Assert.AreEqual(("i8", "9223372036854775807"), Describe(PropertyValue.From(long.MaxValue)));
        Assert.AreEqual(("ui4", "4294967295"), Describe(PropertyValue.From(uint.MaxValue)));
        Assert.AreEqual(("ui8", "18446744073709551615"), Describe(PropertyValue.From(ulong.MaxValue)));
        Assert.AreEqual(("r8", "0.1"), Describe(PropertyValue.From(0.1)));
        Assert.AreEqual(("r8", "1E+300"), Describe(PropertyValue.From(1e300)));
        Assert.AreEqual(("r8", "INF"), Describe(PropertyValue.From(double.PositiveInfinity)));
        Assert.AreEqual(("r8", "-INF"), Describe(PropertyValue.From(double.NegativeInfinity)));
        Assert.AreEqual(("r8", "NaN"), Describe(PropertyValue.From(double.NaN)));
        Assert.AreEqual(("r4", "0.1"), Describe(PropertyValue.From(0.1f)));
        Assert.AreEqual(("decimal", "2.50"), Describe(PropertyValue.From(2.50m)));
        Assert.AreEqual(("cy", "7.5000"), Describe(PropertyValue.FromCurrency(7.5m)));
        Assert.AreEqual(("bool", "true"), Describe(PropertyValue.From(true)));
        Assert.AreEqual(("bool", "false"), Describe(PropertyValue.From(false)));
        Assert.AreEqual(("clsid", "{0F1E2D3C-4B5A-6978-8A9B-ACBDCEDFE0F1}"), Describe(PropertyValue.From(new Guid("0f1e2d3c-4b5a-6978-8a9b-acbdcedfe0f1"))));
        Assert.AreEqual(("blob", "AAECA/r7"), Describe(PropertyValue.From(new byte[] { 0, 1, 2, 3, 250, 251 })));
        Assert.AreEqual(("error", "0x800A07D0"), Describe(PropertyValue.FromError(0x800A07D0u)));
        Assert.AreEqual(("error", "0x0000002A"), Describe(PropertyValue.FromError(42u)));
    }

    private static (string Name, string Text) Describe(PropertyValue value)
    {
        XElement variant = WrittenVariant(value);
        Assert.AreEqual(s_vt, variant.Name.Namespace);
        return (variant.Name.LocalName, variant.Value);
    }

    [TestMethod]
    public void Write_DateTime_IsUtcInWholeSecondsUnlessItHasAFraction()
    {
        Assert.AreEqual(("filetime", "2021-03-04T03:06:07Z"), Describe(PropertyValue.From(new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.FromHours(2)))));
        Assert.AreEqual(("filetime", "2021-03-04T03:06:07.5Z"), Describe(PropertyValue.From(new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.FromHours(2)).AddTicks(5_000_000))));
    }

    [TestMethod]
    public void Write_Property_HasFmtidPidNameAndLinkTargetInThatOrder()
    {
        var properties = new DocumentProperties();
        _ = properties.Custom.Set("First", PropertyValue.From(1));
        CustomProperty linked = properties.Custom.Set("Second", PropertyValue.From("x"));
        linked.LinkTarget = "Slide1!Title";

        XElement root = Root(properties);

        XElement[] items = [.. root.Elements(s_cu + "property")];
        Assert.HasCount(2, items);
        Assert.AreEqual(FormatId, (string?)items[0].Attribute("fmtid"));
        Assert.AreEqual("2", (string?)items[0].Attribute("pid"));
        Assert.AreEqual("First", (string?)items[0].Attribute("name"));
        Assert.IsNull(items[0].Attribute("linkTarget"));
        Assert.AreEqual("3", (string?)items[1].Attribute("pid"));
        Assert.AreEqual("Slide1!Title", (string?)items[1].Attribute("linkTarget"));
        string[] order = [.. items[1].Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).Select(static attribute => attribute.Name.LocalName)];
        AssertSequence(order, "fmtid", "pid", "name", "linkTarget");
    }

    [TestMethod]
    public void Write_NoProperties_GivesAnEmptyRoot()
    {
        string text = Write(new DocumentProperties());

        XElement root = XDocument.Parse(text).Root!;
        Assert.AreEqual(s_cu + "Properties", root.Name);
        Assert.IsFalse(root.HasElements);
    }

    [TestMethod]
    public void Write_Part_DeclaresTheVariantTypesNamespaceOnTheRoot()
    {
        var properties = new DocumentProperties();
        _ = properties.Custom.Set("p", PropertyValue.From(1));

        string text = Write(properties);

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<Properties xmlns=\"" + Cu + "\" xmlns:vt=\"" + Vt + "\">", text);
    }

    [TestMethod]
    public void Write_RawValue_IsWrittenAsItIs()
    {
        var properties = new DocumentProperties();
        _ = properties.Custom.Set("v", PropertyValue.FromRaw("<vt:vector xmlns:vt=\"" + Vt + "\" size=\"1\" baseType=\"i4\"><vt:i4>5</vt:i4></vt:vector>"));

        XElement property = Root(properties).Element(s_cu + "property")!;

        XElement vector = property.Element(s_vt + "vector")!;
        Assert.AreEqual("1", (string?)vector.Attribute("size"));
        Assert.AreEqual("5", (string?)vector.Element(s_vt + "i4"));
    }

    [TestMethod]
    [DataRow("<a/><b/>")]
    [DataRow("just text")]
    [DataRow("<a>")]
    public void Write_RawValueThatIsNotOneElement_IsRejected(string xml)
    {
        var properties = new DocumentProperties();
        _ = properties.Custom.Set("v", PropertyValue.FromRaw(xml));
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

        _ = Assert.Throws<ArgumentException>(() => CustomPropertiesMapper.Write(properties, scope, new MemoryStream()));
    }

    // ---- round trips ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_EveryKind_ComesBackEqual()
    {
        var properties = new DocumentProperties();
        PropertyValue[] values =
        [
            PropertyValue.From("text"),
            PropertyValue.From(-7),
            PropertyValue.From(long.MinValue),
            PropertyValue.From(7u),
            PropertyValue.From(ulong.MaxValue),
            PropertyValue.From(0.1),
            PropertyValue.From(-0.0),
            PropertyValue.From(double.NegativeInfinity),
            PropertyValue.From(1.1f),
            PropertyValue.From(123.4500m),
            PropertyValue.FromCurrency(-7.25m),
            PropertyValue.From(true),
            PropertyValue.From(new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.FromHours(-3))),
            PropertyValue.From(Guid.Parse("9f8e7d6c-5b4a-4392-8180-706f5e4d3c2b")),
            PropertyValue.From(new byte[] { 9, 8, 7, 0, 255 }),
            PropertyValue.FromError(0x80070057u),
        ];
        for (int i = 0; i < values.Length; i++)
        {
            _ = properties.Custom.Set("p" + i.ToString(CultureInfo.InvariantCulture), values[i]);
        }

        DocumentProperties again = Read(Write(properties));

        Assert.AreEqual(values.Length, again.Custom.Count);
        for (int i = 0; i < values.Length; i++)
        {
            CustomProperty property = again.Custom["p" + i.ToString(CultureInfo.InvariantCulture)];
            Assert.AreEqual(values[i], property.Value, "value " + i.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(i + 2, property.Pid);
        }

        // The scale of a decimal is part of the file text and survives.
        Assert.IsTrue(again.Custom["p9"].Value.TryGet(out decimal scaled));
        Assert.AreEqual("123.4500", scaled.ToString(CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void RoundTrip_RawValue_IsStableAfterTheFirstRead()
    {
        DocumentProperties first = Read(Part(Property("v", "<vt:vector size=\"2\" baseType=\"lpstr\"><vt:lpstr>a</vt:lpstr><vt:lpstr>b</vt:lpstr></vt:vector>")));
        Assert.IsTrue(first.Custom["v"].Value.TryGetRaw(out string? xml));

        DocumentProperties second = Read(Write(first));

        Assert.AreEqual(first.Custom["v"].Value, second.Custom["v"].Value);
        Assert.IsTrue(XNode.DeepEquals(XElement.Parse(xml), XElement.Parse(Write(first)).Element(s_cu + "property")!.Elements().Single()));
    }

    [TestMethod]
    public void RoundTrip_PidsLinkTargetsAndDuplicates_AreKept()
    {
        var sink = new RecordingDiagnosticsSink();
        DocumentProperties first = Read(
            Part(
                Property("Keep", "<vt:lpwstr>k</vt:lpwstr>", 5, " linkTarget=\"Slide2!Shape1\"")
                + Property("keep", "<vt:lpwstr>duplicate</vt:lpwstr>", 6)
                + Property("Other", "<vt:i4>3</vt:i4>", 9)),
            sink);

        DocumentProperties second = Read(Write(first));

        AssertSequence(second.Custom.Select(static item => item.Name), "Keep", "Other");
        AssertSequence(second.Custom.Select(static item => item.Pid), 5, 9);
        Assert.AreEqual("Slide2!Shape1", second.Custom["Keep"].LinkTarget);
        Assert.AreEqual(1, second.Preserved.Count, "The duplicate was written back as a preserved element.");
        Assert.Contains("duplicate", second.Preserved.Single().Text!);
    }

    [TestMethod]
    public void RoundTrip_NamesAndStringsWithCharactersThatXmlForbids_AreKept()
    {
        var properties = new DocumentProperties();
        _ = properties.Custom.Set("bell\u0007name", PropertyValue.From("value\u0001 _x0041_ end"));
        properties.Custom["bell\u0007name"].LinkTarget = "link\u0002";

        DocumentProperties again = Read(Write(properties));

        CustomProperty property = again.Custom["bell\u0007name"];
        Assert.AreEqual(PropertyValue.From("value\u0001 _x0041_ end"), property.Value);
        Assert.AreEqual("link\u0002", property.LinkTarget);
    }

    [TestMethod]
    public void Write_TwiceFromTheSameModel_GivesTheSameBytes()
    {
        var properties = new DocumentProperties();
        _ = properties.Custom.Set("a", PropertyValue.From(1.5));
        _ = properties.Custom.Set("b", PropertyValue.From(new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero)));

        Assert.AreEqual(Write(properties), Write(properties));
    }

    [TestMethod]
    public void Write_ReadOfPowerPointStylePart_IsXmlEquivalentToTheInput()
    {
        string xml = Part(
            Property("Client", "<vt:lpwstr>Contoso</vt:lpwstr>", 2)
            + Property("Reviewed", "<vt:bool>true</vt:bool>", 3)
            + Property("Count", "<vt:i4>12</vt:i4>", 4)
            + Property("Due", "<vt:filetime>2022-06-30T22:00:00Z</vt:filetime>", 5));

        XElement written = Root(Read(xml));

        Assert.IsTrue(XNode.DeepEquals(XDocument.Parse(xml).Root!, written), written.ToString());
    }
}
