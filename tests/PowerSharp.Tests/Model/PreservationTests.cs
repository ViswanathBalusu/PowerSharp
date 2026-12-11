// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>
/// Tests of the preserved-content types, the lazily allocated <see cref="ModelNode.Preserved"/> list and the shifting of
/// anchors when known children change (T01.05.01, FR-ARC-020, spec 01 section 6.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-020")]
public sealed class PreservationTests
{
    private const string Ns = "urn:test:x";

    // ---- Fixtures ----

    private static PreservedPayload Element(string name, PreservedAnchor anchor)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            anchor,
            Ns,
            name,
            "<x:" + name + " xmlns:x=\"" + Ns + "\"/>",
            "x");
    }

    private static TestNode NodeWithChildren(params string[] names)
    {
        var node = new TestNode("parent");
        foreach (string name in names)
        {
            node.Children.Add(new TestNode(name));
        }

        return node;
    }

    // Renders the node's known children and its between-children payloads in writer order: "c0 [a] c1".
    private static string Render(TestNode node)
    {
        var text = new StringBuilder();
        for (int gap = 0; gap <= node.Children.Count; gap++)
        {
            foreach (PreservedPayload payload in node.Preserved.GetInGap(gap))
            {
                text.Append('[').Append(payload.LocalName).Append("] ");
            }

            if (gap < node.Children.Count)
            {
                text.Append(node.Children[gap].Name).Append(' ');
            }
        }

        return text.ToString().TrimEnd();
    }

    // ---- Anchors ----

    [TestMethod]
    public void Anchor_Factories_CarryKindAndIndex()
    {
        Assert.AreEqual(PreservedAnchorKind.BeforeChild, PreservedAnchor.BeforeChild(3).Kind);
        Assert.AreEqual(3, PreservedAnchor.BeforeChild(3).ChildIndex);
        Assert.AreEqual(PreservedAnchorKind.AfterChild, PreservedAnchor.AfterChild(0).Kind);
        Assert.AreEqual(PreservedAnchorKind.Attributes, PreservedAnchor.Attributes.Kind);
        Assert.AreEqual(PreservedAnchorKind.ExtensionList, PreservedAnchor.ExtensionList.Kind);
        Assert.AreEqual(PreservedAnchorKind.PartLevel, PreservedAnchor.PartLevel.Kind);
        Assert.IsTrue(PreservedAnchor.AfterChild(1).IsChildRelative);
        Assert.IsFalse(PreservedAnchor.Attributes.IsChildRelative);
    }

    [TestMethod]
    public void Anchor_NegativeIndex_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PreservedAnchor.BeforeChild(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PreservedAnchor.AfterChild(-1));
    }

    [TestMethod]
    public void Anchor_DefaultAndEquality_AreValueBased()
    {
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), default(PreservedAnchor));
        Assert.AreEqual(PreservedAnchor.AfterChild(2), PreservedAnchor.AfterChild(2));
        Assert.AreNotEqual(PreservedAnchor.AfterChild(2), PreservedAnchor.BeforeChild(2));
        Assert.AreNotEqual(PreservedAnchor.AfterChild(2), PreservedAnchor.AfterChild(3));
        Assert.AreEqual(PreservedAnchor.ExtensionList, PreservedAnchor.ExtensionList);
    }

    [TestMethod]
    public void Anchor_ToString_IsInvariantAndReadable()
    {
        Assert.AreEqual("BeforeChild(12)", PreservedAnchor.BeforeChild(12).ToString());
        Assert.AreEqual("AfterChild(0)", PreservedAnchor.AfterChild(0).ToString());
        Assert.AreEqual("ExtensionList", PreservedAnchor.ExtensionList.ToString());
    }

    // ---- Anchor shifting rules (pure) ----

    [TestMethod]
    public void AfterChildInserted_AtOne_PayloadsStayWithTheirChild()
    {
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), PreservedAnchor.BeforeChild(0).AfterChildInserted(1));
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), PreservedAnchor.BeforeChild(1).AfterChildInserted(1));
        Assert.AreEqual(PreservedAnchor.BeforeChild(3), PreservedAnchor.BeforeChild(2).AfterChildInserted(1));
        Assert.AreEqual(PreservedAnchor.AfterChild(0), PreservedAnchor.AfterChild(0).AfterChildInserted(1));
        Assert.AreEqual(PreservedAnchor.AfterChild(2), PreservedAnchor.AfterChild(1).AfterChildInserted(1));
        Assert.AreEqual(PreservedAnchor.Attributes, PreservedAnchor.Attributes.AfterChildInserted(1));
        Assert.AreEqual(PreservedAnchor.ExtensionList, PreservedAnchor.ExtensionList.AfterChildInserted(0));
        Assert.AreEqual(PreservedAnchor.PartLevel, PreservedAnchor.PartLevel.AfterChildInserted(0));
    }

    [TestMethod]
    public void AfterChildrenRemoved_OneChildAtOne_ClosesUpAroundTheGap()
    {
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), PreservedAnchor.BeforeChild(0).AfterChildrenRemoved(1, 1));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), PreservedAnchor.BeforeChild(1).AfterChildrenRemoved(1, 1));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), PreservedAnchor.BeforeChild(2).AfterChildrenRemoved(1, 1));
        Assert.AreEqual(PreservedAnchor.AfterChild(0), PreservedAnchor.AfterChild(0).AfterChildrenRemoved(1, 1));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), PreservedAnchor.AfterChild(1).AfterChildrenRemoved(1, 1));
        Assert.AreEqual(PreservedAnchor.AfterChild(1), PreservedAnchor.AfterChild(2).AfterChildrenRemoved(1, 1));
        Assert.AreEqual(PreservedAnchor.Attributes, PreservedAnchor.Attributes.AfterChildrenRemoved(0, 1));
    }

    [TestMethod]
    public void AfterChildrenRemoved_Range_FallsToTheStartOfTheRange()
    {
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), PreservedAnchor.BeforeChild(2).AfterChildrenRemoved(1, 3));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), PreservedAnchor.BeforeChild(4).AfterChildrenRemoved(1, 3));
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), PreservedAnchor.BeforeChild(5).AfterChildrenRemoved(1, 3));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), PreservedAnchor.AfterChild(3).AfterChildrenRemoved(1, 3));
        Assert.AreEqual(PreservedAnchor.AfterChild(1), PreservedAnchor.AfterChild(4).AfterChildrenRemoved(1, 3));
        Assert.AreEqual(PreservedAnchor.AfterChild(0), PreservedAnchor.AfterChild(0).AfterChildrenRemoved(1, 3));
    }

    // ---- Payload creation ----

    [TestMethod]
    public void CreateXml_Element_KeepsEverythingAsGiven()
    {
        const string Text = "<p14:foo xmlns:p14=\"urn:p14\" r:id=\"rId7\"/>";
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.AfterChild(2),
            "urn:p14",
            "foo",
            Text,
            prefix: "p14",
            namespaces: [new PreservedNamespace("r", "urn:r")],
            mce: new PreservedMceContext(ignorable: ["p14"]),
            relationshipReferences: [new PreservedRelationshipReference("r:id", Text.IndexOf("rId7", StringComparison.Ordinal), 4)]);

        Assert.AreEqual(PreservedFormat.Ooxml, payload.Format);
        Assert.AreEqual(PreservedKind.Element, payload.Kind);
        Assert.AreEqual(PreservedAnchor.AfterChild(2), payload.Anchor);
        Assert.AreEqual("urn:p14", payload.NamespaceUri);
        Assert.AreEqual("foo", payload.LocalName);
        Assert.AreEqual("p14", payload.Prefix);
        Assert.AreSame(Text, payload.Text);
        Assert.IsFalse(payload.IsBinary);
        Assert.IsTrue(payload.Data.IsEmpty);
        Assert.AreEqual(new PreservedNamespace("r", "urn:r"), payload.Namespaces[0]);
        Assert.AreEqual("p14", payload.Mce!.Ignorable[0]);
        Assert.AreEqual("rId7", payload.GetRelationshipId(payload.RelationshipReferences[0]));
        Assert.AreEqual(Text.Length, payload.ByteSize);
    }

    [TestMethod]
    public void ByteSize_CountsUtf8Bytes()
    {
        PreservedPayload payload = Element("é", PreservedAnchor.BeforeChild(0));
        string text = payload.Text!;

        Assert.AreEqual(Encoding.UTF8.GetByteCount(text), payload.ByteSize);
        Assert.IsGreaterThan(text.Length, payload.ByteSize);
    }

    [TestMethod]
    public void CreateXml_EmptyNamespaceAndPrefix_AreNormalizedToNull()
    {
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Odf, PreservedKind.Element, PreservedAnchor.PartLevel, string.Empty, "foo", "<foo/>", prefix: string.Empty);

        Assert.IsNull(payload.NamespaceUri);
        Assert.IsNull(payload.Prefix);
    }

    [TestMethod]
    public void CreateXml_Attribute_AllowsEmptyValueAtAttributesAnchor()
    {
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.Attributes, Ns, "flag", string.Empty, prefix: "x");

        Assert.AreEqual(string.Empty, payload.Text);
        Assert.AreEqual(0, payload.ByteSize);
    }

    [TestMethod]
    public void CreateXml_Extension_CarriesItsUri()
    {
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            "urn:a",
            "ext",
            "<a:ext uri=\"{ABC}\"/>",
            extensionUri: "{ABC}");

        Assert.AreEqual("{ABC}", payload.ExtensionUri);
    }

    [TestMethod]
    public void CreateXml_AlternateContent_CarriesTheSelectedChoice()
    {
        var mce = new PreservedMceContext(selectedChoice: PreservedMceContext.FallbackChoice);
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.AlternateContent,
            PreservedAnchor.BeforeChild(1),
            "http://schemas.openxmlformats.org/markup-compatibility/2006",
            "AlternateContent",
            "<mc:AlternateContent/>",
            mce: mce);

        Assert.AreEqual(-1, payload.Mce!.SelectedChoice);
    }

    [TestMethod]
    public void CreateXml_InvalidArguments_Throw()
    {
        var before = PreservedAnchor.BeforeChild(0);

        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ppt, PreservedKind.Element, before, null, "a", "<a/>"));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Record, before, null, "a", "<a/>"));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, before, null, string.Empty, "<a/>"));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, before, null, "a", string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, before, null, "a", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, before, null, null!, "<a/>"));
    }

    [TestMethod]
    public void CreateXml_AnchorDoesNotFitKind_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.Attributes, null, "a", "<a/>"));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.BeforeChild(0), null, "a", "v"));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Extension, PreservedAnchor.PartLevel, null, "ext", "<ext/>"));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateRecord(PreservedAnchor.ExtensionList, "RT_Unknown", [1]));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateRecord(PreservedAnchor.Attributes, "RT_Unknown", [1]));
    }

    [TestMethod]
    public void CreateXml_ExtensionUriOnAnotherKind_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), null, "a", "<a/>", extensionUri: "{X}"));
    }

    [TestMethod]
    public void CreateXml_MceRules_AreEnforced()
    {
        var withChoice = new PreservedMceContext(selectedChoice: 0);
        var withoutChoice = new PreservedMceContext(ignorable: ["x"]);
        var before = PreservedAnchor.BeforeChild(0);

        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.AlternateContent, before, null, "a", "<a/>"));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.AlternateContent, before, null, "a", "<a/>", mce: withoutChoice));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, before, null, "a", "<a/>", mce: withChoice));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Odf, PreservedKind.Element, before, null, "a", "<a/>", mce: withoutChoice));
    }

    [TestMethod]
    public void CreateXml_NamespaceDeclarations_AreValidatedAndCopied()
    {
        var declared = new List<PreservedNamespace> { new("a", "urn:a"), new(string.Empty, "urn:default") };
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), null, "e", "<e/>", namespaces: declared);
        declared.Add(new PreservedNamespace("late", "urn:late"));

        Assert.HasCount(2, payload.Namespaces);
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), null, "e", "<e/>",
            namespaces: [new PreservedNamespace("a", "urn:1"), new PreservedNamespace("a", "urn:2")]));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), null, "e", "<e/>",
            namespaces: [new PreservedNamespace("a", string.Empty)]));
    }

    [TestMethod]
    public void CreateXml_UndeclaringTheDefaultNamespace_IsAllowed()
    {
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), null, "e", "<e/>",
            namespaces: [new PreservedNamespace(string.Empty, string.Empty)]);

        Assert.HasCount(1, payload.Namespaces);
    }

    [TestMethod]
    public void CreateXml_RelationshipReferences_AreValidated()
    {
        const string Text = "<e r:id=\"rId1\" r:embed=\"rId2\"/>";
        var anchor = PreservedAnchor.BeforeChild(0);

        // Valid: ascending, in range, not overlapping.
        var valid = PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, null, "e", Text,
            relationshipReferences: [new PreservedRelationshipReference("r:id", 9, 4), new PreservedRelationshipReference("r:embed", 24, 4)]);
        Assert.AreEqual("rId1", valid.GetRelationshipId(valid.RelationshipReferences[0]));
        Assert.AreEqual("rId2", valid.GetRelationshipId(valid.RelationshipReferences[1]));

        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, null, "e", Text,
            relationshipReferences: [new PreservedRelationshipReference("r:embed", 23, 4), new PreservedRelationshipReference("r:id", 8, 4)]));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, null, "e", Text,
            relationshipReferences: [new PreservedRelationshipReference("r:id", 8, 6), new PreservedRelationshipReference("r:embed", 12, 4)]));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, null, "e", Text,
            relationshipReferences: [new PreservedRelationshipReference("r:id", Text.Length - 2, 4)]));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, null, "e", Text,
            relationshipReferences: [new PreservedRelationshipReference("r:id", 8, 0)]));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, null, "e", Text,
            relationshipReferences: [new PreservedRelationshipReference(string.Empty, 8, 4)]));
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, null, "e", Text,
            relationshipReferences: [new PreservedRelationshipReference("r:id", -1, 4)]));
    }

    [TestMethod]
    public void GetRelationshipId_ReferenceOutsideTheText_Throws()
    {
        PreservedPayload payload = Element("e", PreservedAnchor.BeforeChild(0));

        Assert.ThrowsExactly<ArgumentException>(() => payload.GetRelationshipId(new PreservedRelationshipReference("r:id", 0, 9999)));
    }

    [TestMethod]
    public void CreateRecord_CopiesTheBytesAndIsBinary()
    {
        byte[] bytes = [1, 2, 3, 4];
        var payload = PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, "RT_Unknown", bytes);
        bytes[0] = 99;

        Assert.AreEqual(PreservedFormat.Ppt, payload.Format);
        Assert.AreEqual(PreservedKind.Record, payload.Kind);
        Assert.IsTrue(payload.IsBinary);
        Assert.IsNull(payload.Text);
        Assert.AreEqual("RT_Unknown", payload.LocalName);
        Assert.AreEqual(4, payload.ByteSize);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, payload.Data.ToArray());
        Assert.ThrowsExactly<ArgumentException>(() => payload.GetRelationshipId(new PreservedRelationshipReference("r:id", 0, 1)));
    }

    [TestMethod]
    public void CreateRecord_EmptyName_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, string.Empty, [1]));
        Assert.ThrowsExactly<ArgumentNullException>(() => PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, null!, [1]));
    }

    [TestMethod]
    public void WithAnchor_SameAnchor_ReturnsTheSameInstance()
    {
        PreservedPayload payload = Element("e", PreservedAnchor.BeforeChild(1));

        Assert.AreSame(payload, payload.WithAnchor(PreservedAnchor.BeforeChild(1)));
    }

    [TestMethod]
    public void WithAnchor_OtherAnchor_SharesContentAndValidates()
    {
        PreservedPayload payload = Element("e", PreservedAnchor.BeforeChild(1));

        PreservedPayload moved = payload.WithAnchor(PreservedAnchor.AfterChild(0));

        Assert.AreNotSame(payload, moved);
        Assert.AreEqual(PreservedAnchor.AfterChild(0), moved.Anchor);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), payload.Anchor);
        Assert.AreSame(payload.Text, moved.Text);
        Assert.AreEqual(payload.ByteSize, moved.ByteSize);
        Assert.ThrowsExactly<ArgumentException>(() => payload.WithAnchor(PreservedAnchor.Attributes));
    }

    [TestMethod]
    public void Mce_Tokens_AreValidatedAndCopied()
    {
        var ignorable = new List<string> { "p14", "a16" };
        var mce = new PreservedMceContext(ignorable: ignorable, preserveElements: ["p14:*"]);
        ignorable.Add("late");

        Assert.HasCount(2, mce.Ignorable);
        Assert.AreEqual("p14:*", mce.PreserveElements[0]);
        Assert.IsEmpty(mce.ProcessContent);
        Assert.IsNull(mce.SelectedChoice);
        Assert.ThrowsExactly<ArgumentException>(() => new PreservedMceContext(ignorable: ["a b"]));
        Assert.ThrowsExactly<ArgumentException>(() => new PreservedMceContext(mustUnderstand: [string.Empty]));
        Assert.ThrowsExactly<ArgumentException>(() => new PreservedMceContext(selectedChoice: -3));
    }

    // ---- Lazy allocation ----

    [TestMethod]
    public void Preserved_NewNode_IsNotAllocatedUntilRead()
    {
        var node = new TestNode("a");

        Assert.IsFalse(node.HasPreserved);
        Assert.IsNull(node.PreservedOrNull);

        PreservedContent content = node.Preserved;

        Assert.IsNotNull(node.PreservedOrNull);
        Assert.AreSame(content, node.Preserved);
        Assert.AreSame(node, content.Owner);
        Assert.AreEqual(0, content.Count);
        Assert.IsFalse(node.HasPreserved);
    }

    [TestMethod]
    public void Preserved_ReadConcurrentlyTheFirstTime_PublishesOneInstance()
    {
        for (int round = 0; round < 50; round++)
        {
            var node = new TestNode("a");
            var seen = new PreservedContent[8];

            Parallel.For(0, seen.Length, i => seen[i] = node.Preserved);

            foreach (PreservedContent content in seen)
            {
                Assert.AreSame(seen[0], content);
            }
        }
    }

    [TestMethod]
    public void StructuralChange_OnNodeWithoutPreservedContent_DoesNotAllocateIt()
    {
        TestNode node = NodeWithChildren("c0", "c1");

        node.Children.Insert(1, new TestNode("n"));
        node.Children.RemoveAt(0);
        node.Children.Move(0, 1);
        node.Children.Clear();

        Assert.IsNull(node.PreservedOrNull);
    }

    // ---- Add, enumerate, remove ----

    [TestMethod]
    public void Add_Payloads_AreEnumeratedInOrderAndByAnchor()
    {
        TestNode node = NodeWithChildren("c0", "c1");
        PreservedPayload a = Element("a", PreservedAnchor.BeforeChild(1));
        PreservedPayload b = Element("b", PreservedAnchor.AfterChild(0));
        PreservedPayload c = Element("c", PreservedAnchor.BeforeChild(1));
        var d = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.Attributes, Ns, "d", "v", "x");
        var e = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Extension, PreservedAnchor.ExtensionList, Ns, "ext", "<x:ext/>", "x", extensionUri: "{E}");

        foreach (PreservedPayload payload in new[] { a, b, c, d, e })
        {
            node.Preserved.Add(payload);
        }

        Assert.IsTrue(node.HasPreserved);
        Assert.AreEqual(5, node.Preserved.Count);
        CollectionAssert.AreEqual(new[] { a, b, c, d, e }, new List<PreservedPayload>(node.Preserved));
        CollectionAssert.AreEqual(new[] { a, c }, new List<PreservedPayload>(node.Preserved.GetAt(PreservedAnchor.BeforeChild(1))));
        CollectionAssert.AreEqual(new[] { b }, new List<PreservedPayload>(node.Preserved.GetAt(PreservedAnchor.AfterChild(0))));
        CollectionAssert.AreEqual(new[] { d }, new List<PreservedPayload>(node.Preserved.GetOfKind(PreservedAnchorKind.Attributes)));
        CollectionAssert.AreEqual(new[] { e }, new List<PreservedPayload>(node.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList)));
        Assert.IsEmpty(node.Preserved.GetAt(PreservedAnchor.PartLevel));
        Assert.AreEqual(a.ByteSize + b.ByteSize + c.ByteSize + d.ByteSize + e.ByteSize, node.Preserved.TotalBytes);
    }

    [TestMethod]
    public void GetInGap_ListsAfterPreviousChildFirstThenBeforeNextChild()
    {
        TestNode node = NodeWithChildren("c0", "c1");
        node.Preserved.Add(Element("before1", PreservedAnchor.BeforeChild(1)));
        node.Preserved.Add(Element("after0", PreservedAnchor.AfterChild(0)));
        node.Preserved.Add(Element("tail", PreservedAnchor.BeforeChild(2)));
        node.Preserved.Add(Element("head", PreservedAnchor.BeforeChild(0)));

        Assert.AreEqual("[head] c0 [after0] [before1] c1 [tail]", Render(node));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => node.Preserved.GetInGap(-1));
    }

    [TestMethod]
    public void Add_SamePayloadTwice_Throws()
    {
        var node = new TestNode("a");
        PreservedPayload payload = Element("a", PreservedAnchor.BeforeChild(0));
        node.Preserved.Add(payload);

        Assert.ThrowsExactly<ArgumentException>(() => node.Preserved.Add(payload));
        Assert.ThrowsExactly<ArgumentException>(() => node.Preserved.Add(payload.WithAnchor(PreservedAnchor.BeforeChild(5))));
        Assert.ThrowsExactly<ArgumentNullException>(() => node.Preserved.Add(null!));
    }

    [TestMethod]
    public void SamePayloadOnTwoNodes_IsAllowed()
    {
        var first = new TestNode("a");
        var second = new TestNode("b");
        PreservedPayload payload = Element("shared", PreservedAnchor.BeforeChild(0));

        first.Preserved.Add(payload);
        second.Preserved.Add(payload);

        Assert.AreSame(first.Preserved[0], second.Preserved[0]);
    }

    [TestMethod]
    public void Remove_AndClear_ChangeTheList()
    {
        var node = new TestNode("a");
        PreservedPayload a = Element("a", PreservedAnchor.BeforeChild(0));
        PreservedPayload b = Element("b", PreservedAnchor.BeforeChild(0));
        node.Preserved.Add(a);
        node.Preserved.Add(b);

        Assert.IsTrue(node.Preserved.Remove(a));
        Assert.IsFalse(node.Preserved.Remove(a));
        Assert.AreEqual(1, node.Preserved.Count);
        Assert.IsTrue(node.Preserved.Contains(b));
        Assert.IsFalse(node.Preserved.Contains(a));

        node.Preserved.Clear();

        Assert.AreEqual(0, node.Preserved.Count);
        Assert.IsFalse(node.HasPreserved);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => node.Preserved.RemoveAt(0));
    }

    [TestMethod]
    public void Remove_WithAnOlderCopyAfterTheAnchorShifted_StillFindsThePayload()
    {
        TestNode node = NodeWithChildren("c0", "c1");
        PreservedPayload payload = Element("p", PreservedAnchor.BeforeChild(1));
        node.Preserved.Add(payload);

        node.Children.Insert(0, new TestNode("n"));

        Assert.AreEqual(PreservedAnchor.BeforeChild(2), node.Preserved[0].Anchor);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), payload.Anchor);
        Assert.IsTrue(node.Preserved.Contains(payload));
        Assert.IsTrue(node.Preserved.Remove(payload));
        Assert.AreEqual(0, node.Preserved.Count);
    }

    // ---- Versioning ----

    [TestMethod]
    public void Mutations_OfAnAttachedNode_IncrementTheVersionOnce()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        TestNode page = pages.Add(new TestNode("page"));
        PreservedPayload a = Element("a", PreservedAnchor.BeforeChild(0));
        PreservedPayload b = Element("b", PreservedAnchor.BeforeChild(0));
        long version = presentation.Version;

        page.Preserved.Add(a);
        Assert.AreEqual(version + 1, presentation.Version);
        page.Preserved.Add(b);
        Assert.AreEqual(version + 2, presentation.Version);
        page.Preserved.Remove(a);
        Assert.AreEqual(version + 3, presentation.Version);
        page.Preserved.Clear();
        Assert.AreEqual(version + 4, presentation.Version);
        page.Preserved.Clear();
        Assert.AreEqual(version + 4, presentation.Version);
        Assert.IsFalse(page.Preserved.Remove(a));
        Assert.AreEqual(version + 4, presentation.Version);
    }

    [TestMethod]
    public void Reads_DoNotChangeTheVersion()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        TestNode page = pages.Add(new TestNode("page"));
        page.Preserved.Add(Element("a", PreservedAnchor.BeforeChild(0)));
        long version = presentation.Version;

        _ = page.HasPreserved;
        _ = page.Preserved.GetInGap(0);
        _ = page.Preserved.GetAt(PreservedAnchor.BeforeChild(0));
        _ = page.Preserved.TotalBytes;

        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void ShiftingAnchors_IsPartOfTheStructuralMutation_AndAddsNoVersionOfItsOwn()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        TestNode page = pages.Add(new TestNode("page"));
        page.Children.Add(new TestNode("c0"));
        page.Children.Add(new TestNode("c1"));
        page.Preserved.Add(Element("p", PreservedAnchor.BeforeChild(1)));
        long version = presentation.Version;

        page.Children.Insert(0, new TestNode("n"));
        Assert.AreEqual(version + 1, presentation.Version);
        page.Children.RemoveAt(0);
        Assert.AreEqual(version + 2, presentation.Version);
        page.Children.Move(0, 1);
        Assert.AreEqual(version + 3, presentation.Version);
        page.Children.Clear();
        Assert.AreEqual(version + 4, presentation.Version);
    }

    [TestMethod]
    public void Mutation_OfADetachedNode_IsNotVersionedButWorks()
    {
        var node = new TestNode("detached");

        node.Preserved.Add(Element("a", PreservedAnchor.BeforeChild(0)));

        Assert.AreEqual(1, node.Preserved.Count);
        Assert.IsNull(node.Presentation);
    }

    // ---- Anchors follow known children ----

    [TestMethod]
    public void Insert_KnownChild_PayloadsKeepTheirNeighbours()
    {
        TestNode node = NodeWithChildren("c0", "c1", "c2");
        node.Preserved.Add(Element("head", PreservedAnchor.BeforeChild(0)));
        node.Preserved.Add(Element("a", PreservedAnchor.BeforeChild(1)));
        node.Preserved.Add(Element("b", PreservedAnchor.AfterChild(1)));
        node.Preserved.Add(Element("tail", PreservedAnchor.BeforeChild(3)));
        Assert.AreEqual("[head] c0 [a] c1 [b] c2 [tail]", Render(node));

        node.Children.Insert(1, new TestNode("n1"));
        Assert.AreEqual("[head] c0 n1 [a] c1 [b] c2 [tail]", Render(node));

        node.Children.Insert(3, new TestNode("n2"));
        Assert.AreEqual("[head] c0 n1 [a] c1 [b] n2 c2 [tail]", Render(node));

        node.Children.Insert(0, new TestNode("n0"));
        Assert.AreEqual("n0 [head] c0 n1 [a] c1 [b] n2 c2 [tail]", Render(node));

        node.Children.Add(new TestNode("n3"));
        Assert.AreEqual("n0 [head] c0 n1 [a] c1 [b] n2 c2 n3 [tail]", Render(node));
    }

    [TestMethod]
    public void Insert_IntoAGapBetweenAfterAndBeforePayloads_SplitsThem()
    {
        TestNode node = NodeWithChildren("c0", "c1");
        node.Preserved.Add(Element("after0", PreservedAnchor.AfterChild(0)));
        node.Preserved.Add(Element("before1", PreservedAnchor.BeforeChild(1)));

        node.Children.Insert(1, new TestNode("n"));

        Assert.AreEqual("c0 [after0] n [before1] c1", Render(node));
    }

    [TestMethod]
    public void Remove_KnownChild_PayloadsCloseUpInSourceOrder()
    {
        TestNode node = NodeWithChildren("c0", "c1", "c2");
        node.Preserved.Add(Element("head", PreservedAnchor.BeforeChild(0)));
        node.Preserved.Add(Element("a", PreservedAnchor.BeforeChild(1)));
        node.Preserved.Add(Element("b", PreservedAnchor.AfterChild(1)));
        node.Preserved.Add(Element("tail", PreservedAnchor.BeforeChild(3)));

        node.Children.RemoveAt(1);

        Assert.AreEqual("[head] c0 [a] [b] c2 [tail]", Render(node));
        Assert.AreEqual(4, node.Preserved.Count);
    }

    [TestMethod]
    public void Remove_FirstAndLastChild_KeepsPayloadsAtTheEdges()
    {
        TestNode node = NodeWithChildren("c0", "c1", "c2");
        node.Preserved.Add(Element("head", PreservedAnchor.BeforeChild(0)));
        node.Preserved.Add(Element("a", PreservedAnchor.AfterChild(0)));
        node.Preserved.Add(Element("b", PreservedAnchor.AfterChild(2)));

        node.Children.RemoveAt(0);
        Assert.AreEqual("[head] [a] c1 c2 [b]", Render(node));

        node.Children.RemoveAt(1);
        Assert.AreEqual("[head] [a] c1 [b]", Render(node));

        node.Children.Remove(node.Children[0]);
        Assert.AreEqual("[head] [a] [b]", Render(node));
    }

    [TestMethod]
    public void Clear_KnownChildren_CollapsesPayloadsInOrder()
    {
        TestNode node = NodeWithChildren("c0", "c1", "c2");
        node.Preserved.Add(Element("head", PreservedAnchor.BeforeChild(0)));
        node.Preserved.Add(Element("a", PreservedAnchor.BeforeChild(1)));
        node.Preserved.Add(Element("b", PreservedAnchor.AfterChild(1)));
        node.Preserved.Add(Element("tail", PreservedAnchor.BeforeChild(3)));

        node.Children.Clear();

        Assert.AreEqual("[head] [a] [b] [tail]", Render(node));
    }

    [TestMethod]
    public void Move_KnownChild_IsARemovalAndAnInsertion()
    {
        TestNode node = NodeWithChildren("c0", "c1", "c2");
        node.Preserved.Add(Element("a", PreservedAnchor.BeforeChild(1)));
        node.Preserved.Add(Element("b", PreservedAnchor.BeforeChild(2)));
        node.Preserved.Add(Element("tail", PreservedAnchor.BeforeChild(3)));

        node.Children.Move(0, 2);

        // c0 left its place in front of [a]; [a] stays in front of c1, [b] in front of c2, and the tail stays last.
        Assert.AreEqual("[a] c1 [b] c2 c0 [tail]", Render(node));
    }

    [TestMethod]
    public void Move_ToTheSamePosition_ChangesNothing()
    {
        TestNode node = NodeWithChildren("c0", "c1");
        node.Preserved.Add(Element("a", PreservedAnchor.BeforeChild(1)));

        Assert.IsFalse(node.Children.Move(1, 1));

        Assert.AreEqual("c0 [a] c1", Render(node));
    }

    [TestMethod]
    public void NonChildAnchors_DoNotShift()
    {
        TestNode node = NodeWithChildren("c0");
        var attribute = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.Attributes, Ns, "d", "v", "x");
        var extension = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Extension, PreservedAnchor.ExtensionList, Ns, "ext", "<x:ext/>", "x");
        PreservedPayload part = Element("part", PreservedAnchor.PartLevel);
        node.Preserved.Add(attribute);
        node.Preserved.Add(extension);
        node.Preserved.Add(part);

        node.Children.Insert(0, new TestNode("n"));
        node.Children.Clear();

        Assert.AreSame(attribute, node.Preserved[0]);
        Assert.AreSame(extension, node.Preserved[1]);
        Assert.AreSame(part, node.Preserved[2]);
    }

    [TestMethod]
    public void NodeWithSeveralCollections_PlacesEachCollectionInItsSequence()
    {
        var node = new SplitNode();
        node.First.Add(new TestNode("f0"));
        node.First.Add(new TestNode("f1"));
        node.Second.Add(new TestNode("s0"));
        node.Second.Add(new TestNode("s1"));
        node.Unrelated.Add(new TestNode("u0"));

        // Known children in file order: f0 f1 s0 s1 (positions 0..3).
        node.Preserved.Add(Element("mid", PreservedAnchor.BeforeChild(2)));
        node.Preserved.Add(Element("tail", PreservedAnchor.BeforeChild(4)));

        node.Second.Insert(0, new TestNode("s-new"));
        Assert.AreEqual(PreservedAnchor.BeforeChild(3), node.Preserved[0].Anchor);
        Assert.AreEqual(PreservedAnchor.BeforeChild(5), node.Preserved[1].Anchor);

        node.First.RemoveAt(0);
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), node.Preserved[0].Anchor);
        Assert.AreEqual(PreservedAnchor.BeforeChild(4), node.Preserved[1].Anchor);

        node.Unrelated.Add(new TestNode("u1"));
        node.Unrelated.RemoveAt(0);
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), node.Preserved[0].Anchor);
        Assert.AreEqual(PreservedAnchor.BeforeChild(4), node.Preserved[1].Anchor);

        node.Second.Clear();
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), node.Preserved[0].Anchor);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), node.Preserved[1].Anchor);
    }

    [TestMethod]
    public void DeletingANode_TakesItsPayloadsWithIt()
    {
        TestNode parent = NodeWithChildren("c0", "c1");
        TestNode child = parent.Children[0];
        child.Preserved.Add(Element("own", PreservedAnchor.PartLevel));
        parent.Preserved.Add(Element("parents", PreservedAnchor.BeforeChild(2)));

        parent.Children.Remove(child);

        Assert.AreEqual(1, child.Preserved.Count);
        Assert.AreEqual(1, parent.Preserved.Count);
        Assert.AreEqual("c1 [parents]", Render(parent));
    }

    // ---- Support ----

    /// <summary>A node whose known children are two collections in sequence, plus a collection that takes no part in the anchors.</summary>
    private sealed class SplitNode : ModelNode
    {
        public SplitNode()
        {
            First = new TestNodeCollection(this);
            Second = new TestNodeCollection(this);
            Unrelated = new TestNodeCollection(this);
        }

        public TestNodeCollection First { get; }

        public TestNodeCollection Second { get; }

        public TestNodeCollection Unrelated { get; }

        internal override int PreservedChildBase(object collection)
        {
            if (ReferenceEquals(collection, First))
            {
                return 0;
            }

            if (ReferenceEquals(collection, Second))
            {
                return First.Count;
            }

            return -1;
        }
    }
}
