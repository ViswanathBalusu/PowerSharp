// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>Tests of the rewriting of recorded relationship IDs when a payload is cloned (T01.05.02, FR-ARC-020).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-020")]
public sealed class RelationshipReferenceRewriterTests
{
    private const string Ns = "urn:test:x";
    private const string RNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static readonly string[] s_twoIds = ["rId1", "rId2"];

    // Records the value of the attribute whose text is `name="value"` (or single quoted) at the nth occurrence of `marker`.
    private static PreservedRelationshipReference Ref(string text, string attribute, int occurrence = 0, char quote = '"')
    {
        string needle = attribute + "=" + quote;
        int at = -1;
        for (int i = 0; i <= occurrence; i++)
        {
            at = text.IndexOf(needle, at + 1, StringComparison.Ordinal);
            Assert.IsGreaterThanOrEqualTo(0, at, "fixture: attribute not found");
        }

        int start = at + needle.Length;
        int end = text.IndexOf(quote, start);
        return new PreservedRelationshipReference(attribute, start, end - start);
    }

    private static PreservedPayload Payload(string text, params PreservedRelationshipReference[] references)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(1),
            Ns,
            "pic",
            text,
            "x",
            [new PreservedNamespace("r", RNs)],
            null,
            references,
            null);
    }

    private static Dictionary<string, string> Map(params string[] pairs)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < pairs.Length; i += 2)
        {
            map[pairs[i]] = pairs[i + 1];
        }

        return map;
    }

    [TestMethod]
    public void Remap_SameIdInTextAndAttribute_OnlyTheAttributeChanges()
    {
        const string Text = "<x:pic xmlns:x=\"urn:test:x\"><x:name>rId2</x:name><x:blip r:embed=\"rId2\" alt=\"rId2\"/><!-- rId2 --></x:pic>";
        PreservedPayload payload = Payload(Text, Ref(Text, "r:embed"));

        PreservedPayload clone = RelationshipReferenceRewriter.Remap(payload, Map("rId2", "rId9"));

        Assert.AreEqual(
            "<x:pic xmlns:x=\"urn:test:x\"><x:name>rId2</x:name><x:blip r:embed=\"rId9\" alt=\"rId2\"/><!-- rId2 --></x:pic>",
            clone.Text);
        Assert.AreEqual("rId9", clone.GetRelationshipId(clone.RelationshipReferences[0]));
        Assert.AreEqual("rId2", payload.GetRelationshipId(payload.RelationshipReferences[0]), "the original is unchanged");
    }

    [TestMethod]
    public void Remap_SeveralReferencesOfDifferentLength_ShiftsTheRecordedRanges()
    {
        const string Text = "<x:a r:id=\"rId1\"><x:b r:embed=\"rId22\"/><x:c r:link=\"rId3\"/><x:d r:pict=\"rId4\" r:href=\"rId5\"/></x:a>";
        PreservedPayload payload = Payload(
            Text,
            Ref(Text, "r:id"),
            Ref(Text, "r:embed"),
            Ref(Text, "r:link"),
            Ref(Text, "r:pict"),
            Ref(Text, "r:href"));

        // rId1 -> longer, rId22 -> shorter, rId3 unmapped, rId4 -> same, rId5 -> longer.
        PreservedPayload clone = RelationshipReferenceRewriter.Remap(payload, Map("rId1", "rId100", "rId22", "r7", "rId4", "rId4", "rId5", "rId1234"));

        Assert.AreEqual(
            "<x:a r:id=\"rId100\"><x:b r:embed=\"r7\"/><x:c r:link=\"rId3\"/><x:d r:pict=\"rId4\" r:href=\"rId1234\"/></x:a>",
            clone.Text);
        Assert.HasCount(5, clone.RelationshipReferences);
        string[] expected = ["rId100", "r7", "rId3", "rId4", "rId1234"];
        string[] names = ["r:id", "r:embed", "r:link", "r:pict", "r:href"];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(names[i], clone.RelationshipReferences[i].AttributeName);
            Assert.AreEqual(expected[i], clone.GetRelationshipId(clone.RelationshipReferences[i]));
        }
    }

    [TestMethod]
    public void Remap_KeepsEverythingElseOfThePayload()
    {
        const string Text = "<x:a r:id=\"rId1\"/>";
        var mce = new PreservedMceContext(ignorable: ["p14"]);
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            Ns,
            "ext",
            Text,
            "x",
            [new PreservedNamespace("r", RNs)],
            mce,
            [Ref(Text, "r:id")],
            "{URI}");

        PreservedPayload clone = RelationshipReferenceRewriter.Remap(payload, Map("rId1", "rId8"));

        Assert.AreNotSame(payload, clone);
        Assert.AreEqual(payload.Format, clone.Format);
        Assert.AreEqual(payload.Kind, clone.Kind);
        Assert.AreEqual(payload.Anchor, clone.Anchor);
        Assert.AreEqual(payload.NamespaceUri, clone.NamespaceUri);
        Assert.AreEqual(payload.LocalName, clone.LocalName);
        Assert.AreEqual(payload.Prefix, clone.Prefix);
        Assert.AreEqual("{URI}", clone.ExtensionUri);
        Assert.AreSame(mce, clone.Mce);
        Assert.HasCount(1, clone.Namespaces);
        Assert.AreEqual(RNs, clone.Namespaces[0].NamespaceUri);
        Assert.IsFalse(payload.IsSameEntryAs(clone), "a clone is a new entry");
    }

    [TestMethod]
    public void Remap_NothingMapped_ReturnsTheSamePayload()
    {
        const string Text = "<x:a r:id=\"rId1\"/>";
        PreservedPayload payload = Payload(Text, Ref(Text, "r:id"));

        Assert.AreSame(payload, RelationshipReferenceRewriter.Remap(payload, Map("rId7", "rId8")));
        Assert.AreSame(payload, RelationshipReferenceRewriter.Remap(payload, Map("rId1", "rId1")));
        Assert.AreSame(payload, RelationshipReferenceRewriter.Remap(payload, Map()));
    }

    [TestMethod]
    public void Remap_NoRecordedReferences_NeverTouchesTheText()
    {
        const string Text = "<x:a r:id=\"rId1\"/>";
        PreservedPayload payload = Payload(Text);

        Assert.AreSame(payload, RelationshipReferenceRewriter.Remap(payload, Map("rId1", "rId2")));
    }

    [TestMethod]
    public void Remap_BinaryPayload_IsReturnedAsItIs()
    {
        var record = PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, "RT_Test", new byte[] { 1, 2, 3 });

        Assert.AreSame(record, RelationshipReferenceRewriter.Remap(record, Map("rId1", "rId2")));
    }

    [TestMethod]
    public void Remap_SingleQuotedValue_EscapesTheReplacement()
    {
        const string Text = "<x:a r:id='rId1'/>";
        PreservedPayload payload = Payload(Text, Ref(Text, "r:id", 0, '\''));

        PreservedPayload clone = RelationshipReferenceRewriter.Remap(payload, Map("rId1", "a'<&b\"c"));

        Assert.AreEqual("<x:a r:id='a&apos;&lt;&amp;b\"c'/>", clone.Text);
        Assert.AreEqual(clone.RelationshipReferences[0].ValueLength, "a&apos;&lt;&amp;b\"c".Length);
    }

    [TestMethod]
    public void Remap_DoubleQuotedValue_EscapesTheReplacement()
    {
        const string Text = "<x:a r:id=\"rId1\"/>";
        PreservedPayload payload = Payload(Text, Ref(Text, "r:id"));

        PreservedPayload clone = RelationshipReferenceRewriter.Remap(payload, Map("rId1", "a\"<&b'"));

        Assert.AreEqual("<x:a r:id=\"a&quot;&lt;&amp;b'\"/>", clone.Text);
    }

    [TestMethod]
    public void Remap_AttributePayload_TakesTheNewIdUnescaped()
    {
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Attribute,
            PreservedAnchor.Attributes,
            RNs,
            "id",
            "rId1",
            "r",
            null,
            null,
            [new PreservedRelationshipReference("r:id", 0, 4)],
            null);

        PreservedPayload clone = RelationshipReferenceRewriter.Remap(payload, Map("rId1", "rId12"));

        Assert.AreEqual("rId12", clone.Text);
        Assert.AreEqual(5, clone.RelationshipReferences[0].ValueLength);
    }

    [TestMethod]
    public void Remap_IsDeterministic()
    {
        const string Text = "<x:a r:id=\"rId1\"><x:b r:embed=\"rId2\"/></x:a>";
        PreservedPayload payload = Payload(Text, Ref(Text, "r:id"), Ref(Text, "r:embed"));
        Dictionary<string, string> map = Map("rId2", "rId20", "rId1", "rId10");

        PreservedPayload first = RelationshipReferenceRewriter.Remap(payload, map);
        PreservedPayload second = RelationshipReferenceRewriter.Remap(payload, map);

        Assert.AreEqual(first.Text, second.Text);
        CollectionAssert.AreEqual(first.RelationshipReferences.ToArray(), second.RelationshipReferences.ToArray());
    }

    [TestMethod]
    public void Remap_FunctionIsCalledOncePerReferenceInTextOrder()
    {
        const string Text = "<x:a r:id=\"rId1\"><x:b r:embed=\"rId2\"/></x:a>";
        PreservedPayload payload = Payload(Text, Ref(Text, "r:id"), Ref(Text, "r:embed"));
        var seen = new List<string>();

        PreservedPayload clone = RelationshipReferenceRewriter.Remap(payload, id =>
        {
            seen.Add(id);
            return id == "rId2" ? "rId5" : null;
        });

        CollectionAssert.AreEqual(s_twoIds, seen);
        Assert.AreEqual("<x:a r:id=\"rId1\"><x:b r:embed=\"rId5\"/></x:a>", clone.Text);
    }

    [TestMethod]
    public void Remap_EmptyNewId_Throws()
    {
        const string Text = "<x:a r:id=\"rId1\"/>";
        PreservedPayload payload = Payload(Text, Ref(Text, "r:id"));

        Assert.ThrowsExactly<ArgumentException>(() => RelationshipReferenceRewriter.Remap(payload, Map("rId1", string.Empty)));
    }

    [TestMethod]
    public void Remap_NullArguments_Throw()
    {
        PreservedPayload payload = Payload("<x:a/>");

        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipReferenceRewriter.Remap(null!, Map()));
        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipReferenceRewriter.Remap(payload, (IReadOnlyDictionary<string, string>)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipReferenceRewriter.Remap(payload, (Func<string, string?>)null!));
    }
}
