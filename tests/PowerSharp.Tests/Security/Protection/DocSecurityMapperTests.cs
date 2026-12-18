// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Ole;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Protection;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Security.Protection;

/// <summary>
/// Tests of <see cref="DocSecurityMapper"/> (T32.04.04, FR-SEC-096, FR-SEC-097, FR-SEC-098, SR-SEC-008): each bit of <c>DocSecurity</c> (1 password protected,
/// 2 read-only recommended, 4 read-only enforced, 8 locked for annotations) and the bits that no flag names, the value that a save writes for an encrypted and
/// for a plain package, the final mark (<c>_MarkAsFinal</c> as a Boolean custom property together with the content status <c>Final</c>) with the restoring of the
/// previous status, and the round trip of all of it through the PPTX parts and the PPT property sets. The bit values and the expected texts are literals taken from
/// the specification, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-096")]
[Requirement("FR-SEC-097")]
[Requirement("FR-SEC-098")]
[Requirement("SR-SEC-008")]
public sealed class DocSecurityMapperTests
{
    private const string ExtendedNs = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
    private const string CustomNs = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";
    private const string VariantNs = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";

    // ---- the bit field (FR-SEC-096) -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TheBitConstantsAreThoseOfTheDocSecurityProperty()
    {
        Assert.AreEqual(1, DocSecurityMapper.PasswordProtectedBit);
        Assert.AreEqual(2, DocSecurityMapper.ReadOnlyRecommendedBit);
        Assert.AreEqual(4, DocSecurityMapper.ReadOnlyEnforcedBit);
        Assert.AreEqual(8, DocSecurityMapper.LockedForAnnotationsBit);
    }

    [TestMethod]
    [DataRow(null, true, 2)]
    [DataRow(0, true, 2)]
    [DataRow(1, true, 3)]
    [DataRow(4, true, 6)]
    [DataRow(8, true, 10)]
    [DataRow(13, true, 15)]
    [DataRow(2, true, 2)]
    [DataRow(15, true, 15)]
    [DataRow(16, true, 18)]
    [DataRow(2, false, 0)]
    [DataRow(3, false, 1)]
    [DataRow(6, false, 4)]
    [DataRow(15, false, 13)]
    [DataRow(18, false, 16)]
    [DataRow(1, false, 1)]
    [DataRow(0, false, 0)]
    [DataRow(null, false, null)]
    public void SetReadOnlyRecommended_ChangesBit2AndKeepsTheOtherBits(int? stored, bool value, int? expected)
    {
        var properties = new DocumentProperties();
        properties.Extended.DocSecurity = stored;

        bool changed = DocSecurityMapper.SetReadOnlyRecommended(properties, value);

        Assert.AreEqual(expected, properties.Extended.DocSecurity);
        Assert.AreEqual(stored != expected, changed);
        Assert.AreEqual(value, DocSecurityMapper.GetReadOnlyRecommended(properties));
    }

    [TestMethod]
    [DataRow(null, false)]
    [DataRow(0, false)]
    [DataRow(1, false)]
    [DataRow(2, true)]
    [DataRow(3, true)]
    [DataRow(4, false)]
    [DataRow(5, false)]
    [DataRow(6, true)]
    [DataRow(8, false)]
    [DataRow(10, true)]
    [DataRow(13, false)]
    [DataRow(15, true)]
    public void GetReadOnlyRecommended_ReadsBit2Only(int? stored, bool expected)
    {
        var properties = new DocumentProperties();
        properties.Extended.DocSecurity = stored;

        Assert.AreEqual(expected, DocSecurityMapper.GetReadOnlyRecommended(properties));
    }

    [TestMethod]
    [DataRow(null, false)]
    [DataRow(0, false)]
    [DataRow(1, true)]
    [DataRow(2, false)]
    [DataRow(3, true)]
    [DataRow(14, false)]
    [DataRow(15, true)]
    public void GetPasswordProtected_ReadsBit1Only(int? stored, bool expected)
    {
        var properties = new DocumentProperties();
        properties.Extended.DocSecurity = stored;

        Assert.AreEqual(expected, DocSecurityMapper.GetPasswordProtected(properties));
    }

    [TestMethod]
    public void SetReadOnlyRecommended_ToTheValueItAlreadyHas_RecordsNoMutation()
    {
        using var presentation = new Presentation();
        presentation.Properties.Extended.DocSecurity = 2;
        long before = presentation.Version;

        bool set = DocSecurityMapper.SetReadOnlyRecommended(presentation.Properties, true);
        bool clear = DocSecurityMapper.SetReadOnlyRecommended(new DocumentProperties(), false);

        Assert.IsFalse(set);
        Assert.IsFalse(clear);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void SetReadOnlyRecommended_ChangingTheValue_RecordsOneMutation()
    {
        using var presentation = new Presentation();
        long before = presentation.Version;

        Assert.IsTrue(DocSecurityMapper.SetReadOnlyRecommended(presentation.Properties, true));

        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Members_RejectNull()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DocSecurityMapper.GetReadOnlyRecommended(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DocSecurityMapper.SetReadOnlyRecommended(null!, true));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DocSecurityMapper.GetPasswordProtected(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DocSecurityMapper.GetMarkedAsFinal(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DocSecurityMapper.SetMarkedAsFinal(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DocSecurityMapper.ClearMarkedAsFinal(null!, null));
    }

    // ---- the bit that follows the package (FR-SEC-098) ----------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(null, true, 1)]
    [DataRow(0, true, 1)]
    [DataRow(2, true, 3)]
    [DataRow(4, true, 5)]
    [DataRow(8, true, 9)]
    [DataRow(14, true, 15)]
    [DataRow(15, true, 15)]
    [DataRow(1, true, 1)]
    [DataRow(1, false, 0)]
    [DataRow(3, false, 2)]
    [DataRow(5, false, 4)]
    [DataRow(9, false, 8)]
    [DataRow(15, false, 14)]
    [DataRow(14, false, 14)]
    [DataRow(0, false, 0)]
    [DataRow(null, false, null)]
    public void ForSave_SetsBit1ForAnEncryptedPackageClearsItOtherwiseAndKeepsBits4And8(int? stored, bool encrypted, int? expected)
    {
        Assert.AreEqual(expected, DocSecurityMapper.ForSave(stored, encrypted));
    }

    [TestMethod]
    public void ForSave_DoesNotTouchTheModel()
    {
        var properties = new DocumentProperties();
        properties.Extended.DocSecurity = 6;

        _ = DocSecurityMapper.ForSave(properties.Extended.DocSecurity, isEncrypted: true);

        Assert.AreEqual(6, properties.Extended.DocSecurity);
    }

    // ---- mark as final (FR-SEC-097) -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void SetMarkedAsFinal_WritesTheBooleanPropertyAndTheStatus()
    {
        var properties = new DocumentProperties();

        string? previous = DocSecurityMapper.SetMarkedAsFinal(properties);

        Assert.IsNull(previous);
        Assert.IsTrue(DocSecurityMapper.GetMarkedAsFinal(properties));
        Assert.AreEqual("Final", properties.Core.ContentStatus);
        Assert.AreEqual(PropertyValueKind.Boolean, properties.Custom["_MarkAsFinal"].Value.Kind);
        Assert.IsTrue(properties.Custom["_MarkAsFinal"].Value.TryGet(out bool value) && value);
    }

    [TestMethod]
    public void ClearMarkedAsFinal_RemovesThePropertyAndTheStatusItAdded()
    {
        var properties = new DocumentProperties();
        string? previous = DocSecurityMapper.SetMarkedAsFinal(properties);

        bool changed = DocSecurityMapper.ClearMarkedAsFinal(properties, previous);

        Assert.IsTrue(changed);
        Assert.IsFalse(DocSecurityMapper.GetMarkedAsFinal(properties));
        Assert.IsFalse(properties.Custom.Contains("_MarkAsFinal"));
        Assert.IsNull(properties.Core.ContentStatus);
    }

    [TestMethod]
    public void ClearMarkedAsFinal_RestoresThePreviousStatus()
    {
        var properties = new DocumentProperties();
        properties.Core.ContentStatus = "Draft";

        string? previous = DocSecurityMapper.SetMarkedAsFinal(properties);
        Assert.AreEqual("Draft", previous);
        Assert.AreEqual("Final", properties.Core.ContentStatus);

        Assert.IsTrue(DocSecurityMapper.ClearMarkedAsFinal(properties, previous));
        Assert.AreEqual("Draft", properties.Core.ContentStatus);
        Assert.IsFalse(properties.Custom.Contains("_MarkAsFinal"));
    }

    [TestMethod]
    public void ClearMarkedAsFinal_LeavesAStatusThatWasChangedAfterMarking()
    {
        var properties = new DocumentProperties();
        properties.Core.ContentStatus = "Draft";
        string? previous = DocSecurityMapper.SetMarkedAsFinal(properties);
        properties.Core.ContentStatus = "In review";

        _ = DocSecurityMapper.ClearMarkedAsFinal(properties, previous);

        Assert.AreEqual("In review", properties.Core.ContentStatus);
        Assert.IsFalse(DocSecurityMapper.GetMarkedAsFinal(properties));
    }

    [TestMethod]
    public void ClearMarkedAsFinal_WithoutAKnownPreviousStatus_RemovesTheFinalStatus()
    {
        // A file that was final when it was loaded: nothing recorded what the status was before.
        var properties = new DocumentProperties();
        properties.Core.ContentStatus = "final";
        _ = properties.Custom.Set("_MarkAsFinal", PropertyValue.From(true));

        Assert.IsTrue(DocSecurityMapper.ClearMarkedAsFinal(properties, null));

        Assert.IsNull(properties.Core.ContentStatus);
        Assert.IsFalse(properties.Custom.Contains("_MarkAsFinal"));
    }

    [TestMethod]
    public void SetMarkedAsFinal_OnAPresentationThatIsFinalAlready_ChangesNothingAndForgetsNothing()
    {
        using var presentation = new Presentation();
        DocumentProperties properties = presentation.Properties;
        _ = DocSecurityMapper.SetMarkedAsFinal(properties);
        long before = presentation.Version;

        string? previous = DocSecurityMapper.SetMarkedAsFinal(properties);

        Assert.IsNull(previous, "The status was Final already, so there is nothing to restore.");
        Assert.AreEqual(before, presentation.Version);
        Assert.AreEqual("Final", properties.Core.ContentStatus);
    }

    [TestMethod]
    public void SetMarkedAsFinal_WhenOnlyOneHalfIsThere_AddsTheOther()
    {
        var withStatusOnly = new DocumentProperties();
        withStatusOnly.Core.ContentStatus = "Final";
        var withPropertyOnly = new DocumentProperties();
        _ = withPropertyOnly.Custom.Set("_MarkAsFinal", PropertyValue.From(true));

        Assert.IsNull(DocSecurityMapper.SetMarkedAsFinal(withStatusOnly));
        Assert.IsNull(DocSecurityMapper.SetMarkedAsFinal(withPropertyOnly));

        Assert.IsTrue(DocSecurityMapper.GetMarkedAsFinal(withStatusOnly));
        Assert.AreEqual("Final", withPropertyOnly.Core.ContentStatus);
    }

    [TestMethod]
    public void GetMarkedAsFinal_OnlyABooleanThatIsTrueMarksThePresentation()
    {
        var properties = new DocumentProperties();
        Assert.IsFalse(DocSecurityMapper.GetMarkedAsFinal(properties));

        _ = properties.Custom.Set("_MarkAsFinal", PropertyValue.From(false));
        Assert.IsFalse(DocSecurityMapper.GetMarkedAsFinal(properties));

        _ = properties.Custom.Set("_MarkAsFinal", PropertyValue.From(1));
        Assert.IsFalse(DocSecurityMapper.GetMarkedAsFinal(properties), "An integer is not the Boolean that PowerPoint writes.");

        _ = properties.Custom.Set("_MarkAsFinal", PropertyValue.From("true"));
        Assert.IsFalse(DocSecurityMapper.GetMarkedAsFinal(properties), "Nor is a string.");

        _ = properties.Custom.Set("_MarkAsFinal", PropertyValue.From(true));
        Assert.IsTrue(DocSecurityMapper.GetMarkedAsFinal(properties));
    }

    [TestMethod]
    public void GetMarkedAsFinal_TheNameIsComparedIgnoringCase()
    {
        var properties = new DocumentProperties();
        _ = properties.Custom.Set("_markasfinal", PropertyValue.From(true));

        Assert.IsTrue(DocSecurityMapper.GetMarkedAsFinal(properties));
        Assert.IsNull(DocSecurityMapper.SetMarkedAsFinal(properties));
        Assert.HasCount(1, properties.Custom);
        Assert.AreEqual("_markasfinal", properties.Custom[0].Name, "The name keeps the case it was first written in.");
        Assert.IsTrue(DocSecurityMapper.ClearMarkedAsFinal(properties, null));
        Assert.HasCount(0, properties.Custom);
    }

    [TestMethod]
    public void ClearMarkedAsFinal_OnAPresentationThatIsNotFinal_ChangesNothing()
    {
        using var presentation = new Presentation();
        presentation.Properties.Core.ContentStatus = "Draft";
        _ = presentation.Properties.Custom.Set("Other", PropertyValue.From(2));
        long before = presentation.Version;

        bool changed = DocSecurityMapper.ClearMarkedAsFinal(presentation.Properties, null);

        Assert.IsFalse(changed);
        Assert.AreEqual(before, presentation.Version);
        Assert.AreEqual("Draft", presentation.Properties.Core.ContentStatus);
        Assert.IsTrue(presentation.Properties.Custom.Contains("Other"));
    }

    // ---- through the PPTX parts (SR-SEC-008) ------------------------------------------------------------------------------------------

    private static (string Extended, string Custom, string Core) WritePptx(DocumentProperties source)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var extended = new MemoryStream();
        using var custom = new MemoryStream();
        using var core = new MemoryStream();
        ExtendedPropertiesMapper.Write(source.Extended, scope, extended);
        CustomPropertiesMapper.Write(source, scope, custom);
        CorePropertiesMapper.Write(source.Core, core);
        sink.AssertNone();
        return (Encoding.UTF8.GetString(extended.ToArray()), Encoding.UTF8.GetString(custom.ToArray()), Encoding.UTF8.GetString(core.ToArray()));
    }

    private static DocumentProperties ReadPptx((string Extended, string Custom, string Core) parts)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var target = new DocumentProperties();
        using (PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(parts.Extended)), "/docProps/app.xml", ownsStream: true))
        {
            ExtendedPropertiesMapper.Read(context, reader, target.Extended);
        }

        using (PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(parts.Custom)), "/docProps/custom.xml", ownsStream: true))
        {
            CustomPropertiesMapper.Read(context, reader, target);
        }

        using var core = new MemoryStream(Encoding.UTF8.GetBytes(parts.Core));
        CorePropertiesMapper.Read(core, scope, null, target.Core);
        sink.AssertNone();
        return target;
    }

    [TestMethod]
    public void Pptx_DocSecurityIsAnIntegerElementAndTheMarkIsABooleanCustomProperty()
    {
        var properties = new DocumentProperties();
        properties.Core.ContentStatus = "Draft";
        _ = DocSecurityMapper.SetReadOnlyRecommended(properties, true);
        properties.Extended.DocSecurity |= DocSecurityMapper.LockedForAnnotationsBit;
        _ = DocSecurityMapper.SetMarkedAsFinal(properties);

        (string extended, string custom, string core) = WritePptx(properties);

        XNamespace ep = ExtendedNs;
        XNamespace cp = CustomNs;
        XNamespace vt = VariantNs;
        Assert.AreEqual("10", (string?)XDocument.Parse(extended).Root!.Element(ep + "DocSecurity"));
        XElement property = XDocument.Parse(custom).Root!.Elements(cp + "property").Single();
        Assert.AreEqual("_MarkAsFinal", (string?)property.Attribute("name"));
        Assert.AreEqual("true", (string?)property.Element(vt + "bool"));
        Assert.AreEqual("Final", (string?)XDocument.Parse(core).Descendants().Single(static e => e.Name.LocalName == "contentStatus"));
    }

    [TestMethod]
    public void Pptx_EveryBitAndTheMarkSurviveAWriteAndARead()
    {
        for (int bits = 0; bits < 32; bits++)
        {
            var source = new DocumentProperties();
            source.Extended.DocSecurity = bits;
            string label = "DocSecurity " + bits;

            DocumentProperties target = ReadPptx(WritePptx(source));

            Assert.AreEqual(bits, target.Extended.DocSecurity, label);
            Assert.AreEqual((bits & 2) != 0, DocSecurityMapper.GetReadOnlyRecommended(target), label);
            Assert.AreEqual((bits & 1) != 0, DocSecurityMapper.GetPasswordProtected(target), label);
        }

        var marked = new DocumentProperties();
        marked.Core.ContentStatus = "Draft";
        string? previous = DocSecurityMapper.SetMarkedAsFinal(marked);
        DocumentProperties loaded = ReadPptx(WritePptx(marked));

        Assert.IsTrue(DocSecurityMapper.GetMarkedAsFinal(loaded));
        Assert.AreEqual("Final", loaded.Core.ContentStatus);
        Assert.IsTrue(DocSecurityMapper.ClearMarkedAsFinal(loaded, previous));
        Assert.AreEqual("Draft", loaded.Core.ContentStatus);
        Assert.IsFalse(DocSecurityMapper.GetMarkedAsFinal(ReadPptx(WritePptx(loaded))));
    }

    // ---- through the PPT property sets (SR-SEC-008) ------------------------------------------------------------------------------------

    private static (DocumentProperties Properties, byte[] Summary, byte[] DocumentSummary) RoundTripPpt(DocumentProperties source)
    {
        var sink = new CollectingDiagnosticsSink();
        PropertySetStreams streams = PropertySetBuilder.Build(source, 1252, false, null, new DiagnosticsReporter(sink), null);
        var target = new DocumentProperties();
        _ = PropertySetMapper.Map(streams.SummaryInformation, streams.DocumentSummaryInformation, target, new DiagnosticsReporter(sink));
        Assert.AreEqual(0, sink.Diagnostics.Count);
        return (target, streams.SummaryInformation, streams.DocumentSummaryInformation);
    }

    private static OleProperty Property(byte[] stream, int section, uint id)
    {
        OlePropertySetStream? parsed = PropertySetReader.Read(stream, "stream", new DiagnosticsReporter(new CollectingDiagnosticsSink()), 10_000);
        Assert.IsNotNull(parsed);
        Assert.IsTrue(parsed.Sections[section].TryGetProperty(id, out OleProperty property), "property " + id);
        return property;
    }

    [TestMethod]
    public void Ppt_DocSecurityIsAnI4PropertyAndTheMarkIsABooleanUserDefinedProperty()
    {
        var properties = new DocumentProperties();
        _ = DocSecurityMapper.SetReadOnlyRecommended(properties, true);
        properties.Extended.DocSecurity |= DocSecurityMapper.ReadOnlyEnforcedBit;
        _ = DocSecurityMapper.SetMarkedAsFinal(properties);

        (DocumentProperties target, byte[] summary, byte[] documentSummary) = RoundTripPpt(properties);

        Assert.AreEqual(OleVarType.I4, Property(summary, 0, 0x13).Value!.VarType);
        Assert.AreEqual(6, Property(summary, 0, 0x13).Value!.Integer);
        Assert.AreEqual(OleValueKind.Boolean, Property(documentSummary, 1, 2).Value!.Kind);
        Assert.AreEqual(1, Property(documentSummary, 1, 2).Value!.Integer);
        Assert.AreEqual(6, target.Extended.DocSecurity);
        Assert.IsTrue(DocSecurityMapper.GetReadOnlyRecommended(target));
        Assert.IsTrue(DocSecurityMapper.GetMarkedAsFinal(target));
        Assert.AreEqual("Final", target.Core.ContentStatus);
        Assert.IsNotEmpty(documentSummary);
    }

    [TestMethod]
    public void Ppt_EveryBitAndTheClearedMarkSurviveAWriteAndARead()
    {
        for (int bits = 0; bits < 32; bits++)
        {
            var source = new DocumentProperties();
            source.Extended.DocSecurity = bits;

            (DocumentProperties target, _, _) = RoundTripPpt(source);

            Assert.AreEqual(bits, target.Extended.DocSecurity, "DocSecurity " + bits);
            Assert.AreEqual((bits & 2) != 0, DocSecurityMapper.GetReadOnlyRecommended(target), "DocSecurity " + bits);
        }

        var marked = new DocumentProperties();
        string? previous = DocSecurityMapper.SetMarkedAsFinal(marked);
        (DocumentProperties loaded, _, _) = RoundTripPpt(marked);
        Assert.IsTrue(DocSecurityMapper.ClearMarkedAsFinal(loaded, previous));

        (DocumentProperties cleared, _, _) = RoundTripPpt(loaded);

        Assert.IsFalse(DocSecurityMapper.GetMarkedAsFinal(cleared));
        Assert.IsNull(cleared.Core.ContentStatus);
        Assert.AreEqual(0, cleared.Custom.Count);
    }
}
