// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Model;

/// <summary>Tests of the cross-format drop policy of preserved content (T01.05.03, FR-ARC-021).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-021")]
public sealed class PreservationPolicyTests
{
    private const string Ns = "urn:test:x";

    private static PreservedPayload Xml(PreservedFormat format, PreservedKind kind, string ns, string name)
    {
        PreservedAnchor anchor = kind == PreservedKind.Attribute ? PreservedAnchor.Attributes
            : kind == PreservedKind.Extension ? PreservedAnchor.ExtensionList
            : PreservedAnchor.BeforeChild(0);
        PreservedMceContext? mce = kind == PreservedKind.AlternateContent ? new PreservedMceContext(selectedChoice: 0) : null;
        return PreservedPayload.CreateXml(format, kind, anchor, ns, name, "<" + name + "/>", null, null, mce);
    }

    private static PreservedPayload Record(string name)
    {
        return PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, name, new byte[] { 1 });
    }

    private static (PreservationPolicy Policy, RecordingDiagnosticsSink Sink) Create(PreservedFormat? target)
    {
        var sink = new RecordingDiagnosticsSink();
        return (new PreservationPolicy(target, new DiagnosticsReporter(sink)), sink);
    }

    [TestMethod]
    public void ShouldEmit_SameFormat_IsEmittedWithoutDiagnostic()
    {
        (PreservationPolicy policy, RecordingDiagnosticsSink sink) = Create(PreservedFormat.Ooxml);

        Assert.IsTrue(policy.ShouldEmit(Xml(PreservedFormat.Ooxml, PreservedKind.Element, Ns, "a")));
        Assert.IsTrue(policy.ShouldEmit(Xml(PreservedFormat.Ooxml, PreservedKind.Attribute, Ns, "b")));

        sink.AssertNone();
        Assert.AreEqual(0, policy.DroppedCount);
    }

    [TestMethod]
    public void Select_MixedFormats_KeepsOnlyTheTargetFormatInOrderAndReportsOncePerKindAndName()
    {
        (PreservationPolicy policy, RecordingDiagnosticsSink sink) = Create(PreservedFormat.Ooxml);
        PreservedPayload ooxml1 = Xml(PreservedFormat.Ooxml, PreservedKind.Element, Ns, "keep1");
        PreservedPayload odf1 = Xml(PreservedFormat.Odf, PreservedKind.Element, Ns, "foo");
        PreservedPayload odf2 = Xml(PreservedFormat.Odf, PreservedKind.Element, Ns, "foo");
        PreservedPayload ppt1 = Record("RT_Unknown");
        PreservedPayload ooxml2 = Xml(PreservedFormat.Ooxml, PreservedKind.AlternateContent, Ns, "keep2");
        PreservedPayload ppt2 = Record("RT_Unknown");
        PreservedPayload odfAttr = Xml(PreservedFormat.Odf, PreservedKind.Attribute, Ns, "foo");

        IReadOnlyList<PreservedPayload> kept = policy.Select([ooxml1, odf1, odf2, ppt1, ooxml2, ppt2, odfAttr]);

        CollectionAssert.AreEqual(new[] { ooxml1, ooxml2 }, new List<PreservedPayload>(kept));
        Assert.AreEqual(5, policy.DroppedCount);

        // (Element, {Ns}foo), (Record, RT_Unknown), (Attribute, {Ns}foo): three reports, not five.
        sink.AssertCodes("PS0102", "PS0102", "PS0102");
        sink.AssertSeverity("PS0102", DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void ShouldEmit_SameKindDifferentElementName_ReportsEach()
    {
        (PreservationPolicy policy, RecordingDiagnosticsSink sink) = Create(PreservedFormat.Ooxml);

        Assert.IsFalse(policy.ShouldEmit(Xml(PreservedFormat.Odf, PreservedKind.Element, Ns, "a")));
        Assert.IsFalse(policy.ShouldEmit(Xml(PreservedFormat.Odf, PreservedKind.Element, Ns, "b")));
        Assert.IsFalse(policy.ShouldEmit(Xml(PreservedFormat.Odf, PreservedKind.Element, "urn:test:y", "a")));

        sink.AssertCount("PS0102", 3);
    }

    [TestMethod]
    public void ShouldEmit_SameElementNameDifferentKind_ReportsEach()
    {
        (PreservationPolicy policy, RecordingDiagnosticsSink sink) = Create(PreservedFormat.Ooxml);

        Assert.IsFalse(policy.ShouldEmit(Xml(PreservedFormat.Odf, PreservedKind.Element, Ns, "a")));
        Assert.IsFalse(policy.ShouldEmit(Xml(PreservedFormat.Odf, PreservedKind.Extension, Ns, "a")));

        sink.AssertCount("PS0102", 2);
    }

    [TestMethod]
    public void Reports_NameWhatWasDroppedWithoutItsContent()
    {
        (PreservationPolicy policy, RecordingDiagnosticsSink sink) = Create(null);

        _ = policy.ShouldEmit(Record("RT_SmartTagStore11Container"));
        _ = policy.ShouldEmit(Xml(PreservedFormat.Odf, PreservedKind.Element, Ns, "a"));
        policy.DropPart("application/vnd.example+xml");

        Assert.AreEqual(
            "Record RT_SmartTagStore11Container|Element {urn:test:x}a|Part application/vnd.example+xml",
            string.Join('|', sink.With("PS0102").Select(static d => string.Join(' ', d.Arguments.Select(static argument => argument.Value)))));
        StringAssert.EndsWith(sink.With("PS0102")[0].Message, ": Record RT_SmartTagStore11Container.");
    }

    [TestMethod]
    public void ShouldEmit_RepeatedAcrossManyParts_ReportsOnce()
    {
        (PreservationPolicy policy, RecordingDiagnosticsSink sink) = Create(PreservedFormat.Odf);

        for (int slide = 0; slide < 20; slide++)
        {
            var location = new DiagnosticLocation(PartName: "/ppt/slides/slide" + slide + ".xml");
            Assert.IsFalse(policy.ShouldEmit(Xml(PreservedFormat.Ooxml, PreservedKind.Element, Ns, "a"), location));
        }

        sink.AssertCount("PS0102", 1);
        Assert.AreEqual(20, policy.DroppedCount);
        sink.AssertPart("PS0102", "/ppt/slides/slide0.xml");
    }

    [TestMethod]
    public void ShouldEmit_TargetWithoutPreservedFormat_DropsEverything()
    {
        (PreservationPolicy policy, RecordingDiagnosticsSink sink) = Create(null);

        Assert.IsFalse(policy.ShouldEmit(Xml(PreservedFormat.Ooxml, PreservedKind.Element, Ns, "a")));
        Assert.IsFalse(policy.ShouldEmit(Xml(PreservedFormat.Odf, PreservedKind.Element, Ns, "b")));
        Assert.IsFalse(policy.ShouldEmit(Record("RT_X")));

        Assert.IsNull(policy.TargetFormat);
        sink.AssertCount("PS0102", 3);
    }

    [TestMethod]
    public void ShouldEmit_PptRecordIntoOoxml_IsDroppedAndPptIntoPpt_IsKept()
    {
        (PreservationPolicy toOoxml, RecordingDiagnosticsSink ooxmlSink) = Create(PreservedFormat.Ooxml);
        (PreservationPolicy toPpt, RecordingDiagnosticsSink pptSink) = Create(PreservedFormat.Ppt);

        Assert.IsFalse(toOoxml.ShouldEmit(Record("RT_X")));
        Assert.IsTrue(toPpt.ShouldEmit(Record("RT_X")));

        ooxmlSink.AssertCount("PS0102", 1);
        pptSink.AssertNone();
    }

    [TestMethod]
    public void ShouldEmit_WarningsSuppressedBySink_StillDrops()
    {
        var sink = new RecordingDiagnosticsSink { MinimumSeverity = DiagnosticSeverity.Error };
        var policy = new PreservationPolicy(PreservedFormat.Ooxml, new DiagnosticsReporter(sink, DiagnosticSeverity.Error));

        Assert.IsFalse(policy.ShouldEmit(Xml(PreservedFormat.Odf, PreservedKind.Element, Ns, "a")));

        sink.AssertNone();
        Assert.AreEqual(1, policy.DroppedCount);
    }

    [TestMethod]
    public void Policy_NullArguments_Throw()
    {
        var reporter = new DiagnosticsReporter(new RecordingDiagnosticsSink());
        var policy = new PreservationPolicy(PreservedFormat.Ooxml, reporter);

        Assert.ThrowsExactly<ArgumentNullException>(() => new PreservationPolicy(PreservedFormat.Ooxml, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => policy.ShouldEmit(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => policy.Select(null!));
    }
}
