// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of the containers of the math model: <see cref="MathItem"/> holding a paragraph or a zone, <see cref="MathParagraph"/>,
/// <see cref="MathZone"/> and <see cref="MathArgument"/>, with single ownership, <c>Clone</c>, argument sizes, the last-zone rule,
/// version increments and layout-dirty marking (T19.01.02, FR-MTH-001, FR-MTH-002, FR-MTH-004, FR-MTH-005, FR-MTH-009, FR-MTH-010,
/// IR-MTH-002, chapter 19 sections 3.2 and 3.3).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-001")]
[Requirement("FR-MTH-002")]
[Requirement("FR-MTH-004")]
[Requirement("FR-MTH-005")]
[Requirement("FR-MTH-009")]
[Requirement("FR-MTH-010")]
[Requirement("IR-MTH-002")]
public sealed class MathContainerTests
{
    // ---- Fixtures ----

    private static (Presentation Presentation, TextBody Body, Paragraph Paragraph) NewAttached()
    {
        var presentation = new Presentation();
        var hosts = new TextHostCollection(presentation);
        TextHost host = hosts.Add(new TextHost());
        var body = new TextBody();
        host.SetBody(body);
        body.MarkLayoutClean();
        return (presentation, body, body.Paragraphs[0]);
    }

    // An equation in a paragraph of a presentation: the item holds the zone, as the reader of an a14:m element will build it.
    private static (Presentation Presentation, TextBody Body, MathItem Item, MathZone Zone) NewAttachedZone()
    {
        (Presentation presentation, TextBody body, Paragraph paragraph) = NewAttached();
        var zone = new MathZone();
        var item = MathItem.FromContent(zone);
        paragraph.InsertItem(0, item);
        body.MarkLayoutClean();
        return (presentation, body, item, zone);
    }

    private static (Presentation Presentation, TextBody Body, MathItem Item, MathParagraph Display) NewAttachedDisplay()
    {
        (Presentation presentation, TextBody body, Paragraph paragraph) = NewAttached();
        var display = new MathParagraph();
        var item = MathItem.FromContent(display);
        paragraph.InsertItem(0, item);
        body.MarkLayoutClean();
        return (presentation, body, item, display);
    }

    private static PreservedPayload Payload(string name)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "urn:example:math",
            name,
            "<x:" + name + " xmlns:x=\"urn:example:math\"/>",
            prefix: "x");
    }

    // ---- MathItem (FR-MTH-001) ----

    [TestMethod]
    public void MathItem_HoldsAZone_AsInlineMath()
    {
        var zone = new MathZone();

        var item = MathItem.FromContent(zone);

        Assert.AreSame(zone, item.Content);
        Assert.IsFalse(item.IsDisplay);
        Assert.AreSame(item, zone.Parent, "The item owns its content.");
        Assert.AreEqual("PowerSharp.Equations", typeof(MathItem).Namespace);
    }

    [TestMethod]
    public void MathItem_HoldsAParagraph_AsDisplayMath()
    {
        var display = new MathParagraph();

        var item = MathItem.FromContent(display);

        Assert.AreSame(display, item.Content);
        Assert.IsTrue(item.IsDisplay);
        Assert.AreSame(item, display.Parent);
    }

    [TestMethod]
    public void MathItem_RefusesNullAndOwnedContent()
    {
        var owner = MathItem.FromContent(new MathZone());

        Assert.ThrowsExactly<ArgumentNullException>(() => MathItem.FromContent(null!));
        InvalidOperationException owned = Assert.ThrowsExactly<InvalidOperationException>(() => MathItem.FromContent(owner.Content));
        StringAssert.Contains(owned.Message, "MathItem");
        Assert.AreSame(owner, owner.Content.Parent, "A refused insertion leaves the owner as it was.");
    }

    [TestMethod]
    public void MathItem_ReadFromXml_HoldsAnEmptyZoneUntilTheReaderFillsIt()
    {
        var xml = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "http://schemas.microsoft.com/office/drawing/2010/main",
            "m",
            "<a14:m><m:oMath/></a14:m>",
            prefix: "a14");

        var item = new MathItem(xml);

        Assert.AreSame(xml, item.Xml);
        Assert.IsFalse(item.IsDisplay);
        MathZone zone = Assert.IsInstanceOfType<MathZone>(item.Content);
        Assert.IsEmpty(zone.Nodes);

        item.SetContent(new MathParagraph());

        Assert.IsNull(item.Xml, "The content is authoritative once it is set.");
        Assert.IsTrue(item.IsDisplay);
    }

    [TestMethod]
    public void SetContent_ReplacesTheContent_AndRecordsOneChange()
    {
        (Presentation presentation, TextBody body, MathItem item, MathZone zone) = NewAttachedZone();
        var display = new MathParagraph();
        long version = presentation.Version;

        item.SetContent(display);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
        Assert.AreSame(display, item.Content);
        Assert.IsTrue(item.IsDisplay);
        Assert.AreSame(item, display.Parent);
        Assert.IsNull(zone.Parent, "The former content is detached.");
        Assert.IsNull(zone.Presentation);
    }

    [TestMethod]
    public void SetContent_WithTheSameContent_ChangesNothing()
    {
        (Presentation presentation, TextBody body, MathItem item, MathZone zone) = NewAttachedZone();
        long version = presentation.Version;

        item.SetContent(zone);

        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    [TestMethod]
    public void SetContent_RefusesNullAndOwnedContent_AndChangesNothing()
    {
        (Presentation presentation, TextBody body, MathItem item, MathZone zone) = NewAttachedZone();
        var other = MathItem.FromContent(new MathZone());
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentNullException>(() => item.SetContent(null!));
        InvalidOperationException owned = Assert.ThrowsExactly<InvalidOperationException>(() => item.SetContent(other.Content));

        StringAssert.Contains(owned.Message, "MathItem");
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
        Assert.AreSame(zone, item.Content);
        Assert.AreSame(other, other.Content.Parent);
    }

    [TestMethod]
    public void SetContent_OfADetachedItem_RecordsNothingAndDoesNotThrow()
    {
        var item = MathItem.FromContent(new MathZone());
        var display = new MathParagraph();

        item.SetContent(display);

        Assert.AreSame(display, item.Content);
    }

    // ---- MathParagraph (FR-MTH-002) ----

    [TestMethod]
    public void MathParagraph_StartsWithOneEmptyZoneAndNoJustification()
    {
        var display = new MathParagraph();

        Assert.HasCount(1, display.Zones);
        Assert.IsEmpty(display.Zones[0].Nodes);
        Assert.AreSame(display, display.Zones[0].Parent);
        Assert.IsNull(display.Justification);
        Assert.IsNull(display.JustificationToken);
    }

    [TestMethod]
    public void AddZone_AndInsertZone_KeepTheOrder()
    {
        var display = new MathParagraph();
        MathZone first = display.Zones[0];
        var added = new MathZone();
        var inserted = new MathZone();

        display.AddZone(added);
        display.InsertZone(1, inserted);

        CollectionAssert.AreEqual(new[] { first, inserted, added }, display.Zones.ToArray());
        Assert.IsTrue(display.Zones.All(zone => ReferenceEquals(zone.Parent, display)));
    }

    [TestMethod]
    public void InsertZone_RefusesNullOwnedAndOutOfRange_AndChangesNothing()
    {
        (Presentation presentation, TextBody body, MathItem item, MathParagraph display) = NewAttachedDisplay();
        MathParagraph other = new();
        MathZone owned = other.Zones[0];
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentNullException>(() => display.AddZone(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => display.InsertZone(-1, new MathZone()));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => display.InsertZone(2, new MathZone()));
        InvalidOperationException ownedException = Assert.ThrowsExactly<InvalidOperationException>(() => display.AddZone(owned));

        StringAssert.Contains(ownedException.Message, "MathParagraph");
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
        Assert.HasCount(1, display.Zones);
        Assert.AreSame(other, owned.Parent);
        Assert.AreSame(item, display.Parent);
    }

    [TestMethod]
    public void RemoveZoneAt_DetachesTheZone_WhenOthersRemain()
    {
        (Presentation presentation, TextBody body, _, MathParagraph display) = NewAttachedDisplay();
        MathZone first = display.Zones[0];
        var second = new MathZone();
        display.AddZone(second);
        body.MarkLayoutClean();
        long version = presentation.Version;

        display.RemoveZoneAt(0);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
        CollectionAssert.AreEqual(new[] { second }, display.Zones.ToArray());
        Assert.IsNull(first.Parent);
    }

    [TestMethod]
    public void RemoveZoneAt_OfTheLastZone_LeavesOneEmptyZone()
    {
        (Presentation presentation, TextBody body, _, MathParagraph display) = NewAttachedDisplay();
        MathZone only = display.Zones[0];
        var node = new ProbeNode("x");
        only.Add(node);
        body.MarkLayoutClean();
        long version = presentation.Version;

        display.RemoveZoneAt(0);

        Assert.AreEqual(version + 1, presentation.Version, "The replacement is one change.");
        Assert.IsTrue(body.IsLayoutDirty);
        Assert.HasCount(1, display.Zones);
        Assert.AreNotSame(only, display.Zones[0]);
        Assert.IsEmpty(display.Zones[0].Nodes);
        Assert.AreSame(display, display.Zones[0].Parent);
        Assert.IsNull(only.Parent, "The removed zone is detached and keeps its nodes.");
        CollectionAssert.AreEqual(new[] { node }, only.Nodes.ToArray());
    }

    [TestMethod]
    public void RemoveZoneAt_RefusesAnIndexOutOfRange()
    {
        var display = new MathParagraph();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => display.RemoveZoneAt(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => display.RemoveZoneAt(1));
        Assert.HasCount(1, display.Zones);
    }

    [TestMethod]
    public void Justification_IsDeclaredAndClearedWithOneChangeEach()
    {
        (Presentation presentation, TextBody body, _, MathParagraph display) = NewAttachedDisplay();
        long version = presentation.Version;

        display.Justification = MathJustification.Right;

        Assert.AreEqual(MathJustification.Right, display.Justification);
        Assert.AreEqual("right", display.JustificationToken);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);

        display.Justification = MathJustification.Right;
        Assert.AreEqual(version + 1, presentation.Version, "Assigning the held value changes nothing.");

        display.Justification = null;
        Assert.IsNull(display.Justification);
        Assert.IsNull(display.JustificationToken);
        Assert.AreEqual(version + 2, presentation.Version);
    }

    [TestMethod]
    public void Justification_KeepsAnUnknownTokenAsRead_AndRefusesUnknownOtherwise()
    {
        var display = new MathParagraph();

        ArgumentException refused = Assert.ThrowsExactly<ArgumentException>(() => display.Justification = MathJustification.Unknown);
        StringAssert.Contains(refused.Message, "Unknown");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => display.Justification = (MathJustification)99);
        Assert.IsNull(display.Justification);

        display.SetJustificationFromToken("distributed");

        Assert.AreEqual(MathJustification.Unknown, display.Justification);
        Assert.AreEqual("distributed", display.JustificationToken);
        display.Justification = MathJustification.Unknown;
        Assert.AreEqual("distributed", display.JustificationToken, "Writing the read value back keeps the token.");

        display.SetJustificationFromToken("centerGroup");
        Assert.AreEqual(MathJustification.CenterGroup, display.Justification);
        Assert.AreEqual("centerGroup", display.JustificationToken);
        Assert.ThrowsExactly<ArgumentNullException>(() => display.SetJustificationFromToken(null!));
        Assert.ThrowsExactly<ArgumentException>(() => display.SetJustificationFromToken(string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => display.SetJustificationFromToken("a\u0001b"));
    }

    // ---- MathArgument (FR-MTH-005) ----

    [TestMethod]
    public void ArgumentSize_AcceptsMinusTwoToTwoAndNull()
    {
        var argument = new MathArgument();
        Assert.IsNull(argument.ArgumentSize);

        for (int size = -2; size <= 2; size++)
        {
            argument.ArgumentSize = size;
            Assert.AreEqual(size, argument.ArgumentSize);
        }

        argument.ArgumentSize = null;
        Assert.IsNull(argument.ArgumentSize);
        Assert.AreEqual(-2, MathArgument.MinimumArgumentSize);
        Assert.AreEqual(2, MathArgument.MaximumArgumentSize);
    }

    [TestMethod]
    public void ArgumentSize_RefusesOtherValues_AndChangesNothing()
    {
        var argument = new MathArgument { ArgumentSize = 1 };

        foreach (int size in new[] { -3, 3, int.MinValue, int.MaxValue })
        {
            ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => argument.ArgumentSize = size);
            Assert.AreEqual("value", exception.ParamName);
        }

        Assert.AreEqual(1, argument.ArgumentSize);
    }

    [TestMethod]
    public void ArgumentSize_RecordsOneChangeAndMarksTheBodyDirty()
    {
        (Presentation presentation, TextBody body, _, MathZone zone) = NewAttachedZone();
        var probe = new ProbeNode("p");
        zone.Add(probe);
        body.MarkLayoutClean();
        long version = presentation.Version;

        probe.Body.ArgumentSize = -1;

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);

        body.MarkLayoutClean();
        probe.Body.ArgumentSize = -1;
        Assert.AreEqual(version + 1, presentation.Version, "Assigning the held value changes nothing.");
        Assert.IsFalse(body.IsLayoutDirty);
    }

    // ---- Zone and argument node lists (FR-MTH-009, FR-MTH-010) ----

    [TestMethod]
    public void Zone_AddInsertAndRemove_KeepOrderOwnershipAndRecordOneChangeEach()
    {
        (Presentation presentation, TextBody body, _, MathZone zone) = NewAttachedZone();
        ProbeNode a = new("a");
        ProbeNode b = new("b");
        ProbeNode c = new("c");

        long version = presentation.Version;
        zone.Add(a);
        Assert.AreEqual(version + 1, presentation.Version);
        zone.Add(c);
        zone.Insert(1, b);
        Assert.AreEqual(version + 3, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
        CollectionAssert.AreEqual(new[] { a, b, c }, zone.Nodes.ToArray());
        Assert.IsTrue(zone.Nodes.All(node => ReferenceEquals(node.Parent, zone)));

        body.MarkLayoutClean();
        zone.RemoveAt(1);

        Assert.AreEqual(version + 4, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
        CollectionAssert.AreEqual(new[] { a, c }, zone.Nodes.ToArray());
        Assert.IsNull(b.Parent);
        Assert.IsNull(b.Presentation);
    }

    [TestMethod]
    public void Zone_Clear_RemovesEveryNodeAsOneChange_AndDoesNothingWhenEmpty()
    {
        (Presentation presentation, TextBody body, _, MathZone zone) = NewAttachedZone();
        ProbeNode a = new("a");
        ProbeNode b = new("b");
        zone.Add(a);
        zone.Add(b);
        body.MarkLayoutClean();
        long version = presentation.Version;

        zone.Clear();

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
        Assert.IsEmpty(zone.Nodes);
        Assert.IsNull(a.Parent);
        Assert.IsNull(b.Parent);

        body.MarkLayoutClean();
        zone.Clear();
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    [TestMethod]
    public void Zone_RefusesNullOwnedNodesAndBadIndexes_AndChangesNothing()
    {
        (Presentation presentation, TextBody body, _, MathZone zone) = NewAttachedZone();
        var held = new ProbeNode("held");
        zone.Add(held);
        var other = new MathZone();
        var owned = new ProbeNode("owned");
        other.Add(owned);
        body.MarkLayoutClean();
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentNullException>(() => zone.Add(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => zone.Insert(0, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => zone.Insert(-1, new ProbeNode("n")));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => zone.Insert(2, new ProbeNode("n")));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => zone.RemoveAt(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => zone.RemoveAt(1));
        InvalidOperationException elsewhere = Assert.ThrowsExactly<InvalidOperationException>(() => zone.Add(owned));
        StringAssert.Contains(elsewhere.Message, "MathZone");
        InvalidOperationException twice = Assert.ThrowsExactly<InvalidOperationException>(() => zone.Add(held));
        StringAssert.Contains(twice.Message, "already");

        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
        CollectionAssert.AreEqual(new[] { held }, zone.Nodes.ToArray());
        Assert.AreSame(other, owned.Parent);
    }

    [TestMethod]
    public void Argument_RefusesTheNodeThatOwnsIt_AsACycle()
    {
        // A node cannot be added to the argument it owns: the model would become a cycle.
        var probe = new ProbeNode("p");

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => probe.Body.Add(probe));

        StringAssert.Contains(exception.Message, "cycle");
        Assert.IsEmpty(probe.Body.Nodes);
    }

    [TestMethod]
    public void Argument_AddInsertRemoveAndClear_FollowTheSameRulesAsAZone()
    {
        (Presentation presentation, TextBody body, _, MathZone zone) = NewAttachedZone();
        var host = new ProbeNode("host");
        zone.Add(host);
        MathArgument argument = host.Body;
        ProbeNode a = new("a");
        ProbeNode b = new("b");
        ProbeNode c = new("c");
        body.MarkLayoutClean();
        long version = presentation.Version;

        argument.Add(a);
        argument.Add(c);
        argument.Insert(1, b);

        Assert.AreEqual(version + 3, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
        CollectionAssert.AreEqual(new[] { a, b, c }, argument.Nodes.ToArray());
        Assert.IsTrue(argument.Nodes.All(node => ReferenceEquals(node.Parent, argument)));
        Assert.ThrowsExactly<ArgumentNullException>(() => argument.Add(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => argument.Insert(4, new ProbeNode("n")));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => argument.RemoveAt(3));
        Assert.ThrowsExactly<InvalidOperationException>(() => argument.Add(a));
        Assert.AreEqual(version + 3, presentation.Version);

        argument.RemoveAt(0);
        Assert.AreEqual(version + 4, presentation.Version);
        Assert.IsNull(a.Parent);

        argument.Clear();
        Assert.AreEqual(version + 5, presentation.Version);
        Assert.IsEmpty(argument.Nodes);
        argument.Clear();
        Assert.AreEqual(version + 5, presentation.Version);
    }

    [TestMethod]
    public void Mutations_DeepInTheTree_MarkTheBodyLayoutDirty()
    {
        (Presentation _, TextBody body, MathItem item, MathZone zone) = NewAttachedZone();
        var outer = new ProbeNode("outer");
        var inner = new ProbeNode("inner");
        zone.Add(outer);
        outer.Body.Add(inner);
        body.MarkLayoutClean();

        inner.Body.Add(new ProbeNode("leaf"));

        Assert.IsTrue(body.IsLayoutDirty);
        Assert.AreSame(item, zone.Item);

        body.MarkLayoutClean();
        inner.Body.ArgumentSize = 2;
        Assert.IsTrue(body.IsLayoutDirty);

        body.MarkLayoutClean();
        item.SetContent(new MathParagraph());
        Assert.IsTrue(body.IsLayoutDirty);
    }

    [TestMethod]
    public void Mutations_OfDetachedMath_RecordNothingAndMarkNoBody()
    {
        var zone = new MathZone();
        var argumentHost = new ProbeNode("h");

        zone.Add(argumentHost);
        argumentHost.Body.Add(new ProbeNode("x"));
        argumentHost.Body.ArgumentSize = 1;
        zone.RemoveAt(0);

        Assert.IsNull(zone.Presentation);
        Assert.IsEmpty(zone.Nodes);
    }

    // ---- Join (FR-MTH-074) ----

    [TestMethod]
    public void Join_MovesTheNodesOfADetachedZone_AsOneChange()
    {
        (Presentation presentation, TextBody body, _, MathZone zone) = NewAttachedZone();
        ProbeNode a = new("a");
        zone.Add(a);
        var other = new MathZone();
        ProbeNode b = new("b");
        ProbeNode c = new("c");
        other.Add(b);
        other.Add(c);
        body.MarkLayoutClean();
        long version = presentation.Version;

        MathZone result = zone.Join(other);

        Assert.AreSame(zone, result);
        Assert.AreEqual(version + 1, presentation.Version, "Joining many nodes is one change.");
        Assert.IsTrue(body.IsLayoutDirty);
        CollectionAssert.AreEqual(new[] { a, b, c }, zone.Nodes.ToArray());
        Assert.IsTrue(zone.Nodes.All(node => ReferenceEquals(node.Parent, zone)));
        Assert.IsEmpty(other.Nodes);
        Assert.IsNull(other.Parent);
    }

    [TestMethod]
    public void Join_ChainsAndAcceptsAnEmptyZone()
    {
        var zone = new MathZone();
        var first = new MathZone();
        first.Add(new ProbeNode("1"));
        var second = new MathZone();
        second.Add(new ProbeNode("2"));

        zone.Join(first).Join(second).Join(new MathZone());

        Assert.AreEqual(2, zone.Nodes.Count);
        Assert.AreEqual("1", ((ProbeNode)zone.Nodes[0]).Name);
        Assert.AreEqual("2", ((ProbeNode)zone.Nodes[1]).Name);
    }

    [TestMethod]
    public void Join_RefusesNullItselfAndOwnedZones_AndChangesNothing()
    {
        (Presentation presentation, TextBody body, _, MathZone zone) = NewAttachedZone();
        var owner = new MathParagraph();
        MathZone owned = owner.Zones[0];
        owned.Add(new ProbeNode("o"));
        body.MarkLayoutClean();
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentNullException>(() => zone.Join(null!));
        Assert.ThrowsExactly<InvalidOperationException>(() => zone.Join(zone));
        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => zone.Join(owned));

        StringAssert.Contains(exception.Message, "MathParagraph");
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
        Assert.IsEmpty(zone.Nodes);
        Assert.HasCount(1, owned.Nodes);
    }

    // ---- Clone (FR-MTH-009) ----

    [TestMethod]
    public void Zone_Clone_IsADeepDetachedCopy()
    {
        (Presentation _, TextBody _, _, MathZone zone) = NewAttachedZone();
        var host = new ProbeNode("host");
        host.Body.ArgumentSize = -2;
        host.Body.Add(new ProbeNode("inner"));
        zone.Add(host);
        zone.Add(new ProbeNode("tail"));
        zone.Preserved.Add(Payload("keep"));

        MathZone copy = zone.Clone();

        Assert.AreNotSame(zone, copy);
        Assert.IsNull(copy.Parent);
        Assert.IsNull(copy.Presentation);
        Assert.AreEqual(2, copy.Nodes.Count);
        var copiedHost = (ProbeNode)copy.Nodes[0];
        Assert.AreNotSame(host, copiedHost);
        Assert.AreSame(copy, copiedHost.Parent);
        Assert.AreEqual("host", copiedHost.Name);
        Assert.AreEqual(-2, copiedHost.Body.ArgumentSize);
        Assert.AreEqual("inner", ((ProbeNode)copiedHost.Body.Nodes[0]).Name);
        Assert.AreNotSame(host.Body.Nodes[0], copiedHost.Body.Nodes[0]);
        Assert.AreEqual(1, copy.Preserved.Count);
        Assert.AreSame(zone.Preserved[0], copy.Preserved[0], "Payloads are immutable, so the copy shares them.");

        copy.Add(new ProbeNode("extra"));
        copiedHost.Body.ArgumentSize = 2;
        Assert.AreEqual(2, zone.Nodes.Count);
        Assert.AreEqual(-2, host.Body.ArgumentSize);
    }

    [TestMethod]
    public void Paragraph_Clone_CopiesJustificationUnknownTokenZonesAndPreservedContent()
    {
        var display = new MathParagraph();
        display.SetJustificationFromToken("odd");
        display.Zones[0].Add(new ProbeNode("one"));
        var second = new MathZone();
        second.Add(new ProbeNode("two"));
        display.AddZone(second);
        display.Preserved.Add(Payload("keep"));
        var item = MathItem.FromContent(display);

        var copy = (MathParagraph)item.Content.Clone();

        Assert.AreNotSame(display, copy);
        Assert.IsNull(copy.Parent);
        Assert.AreEqual(MathJustification.Unknown, copy.Justification);
        Assert.AreEqual("odd", copy.JustificationToken);
        Assert.HasCount(2, copy.Zones);
        Assert.AreNotSame(display.Zones[0], copy.Zones[0]);
        Assert.AreSame(copy, copy.Zones[1].Parent);
        Assert.AreEqual("two", ((ProbeNode)copy.Zones[1].Nodes[0]).Name);
        Assert.AreEqual(1, copy.Preserved.Count);

        copy.Justification = MathJustification.Left;
        Assert.AreEqual("odd", display.JustificationToken);
    }

    [TestMethod]
    public void Paragraph_Clone_OfADefaultParagraph_HasOneEmptyZone()
    {
        MathParagraph copy = new MathParagraph().Clone();

        Assert.HasCount(1, copy.Zones);
        Assert.IsEmpty(copy.Zones[0].Nodes);
        Assert.IsNull(copy.Justification);
    }

    [TestMethod]
    public void Argument_Clone_CopiesSizeNodesAndPreservedContent()
    {
        var host = new ProbeNode("host");
        MathArgument argument = host.Body;
        argument.ArgumentSize = 2;
        argument.Add(new ProbeNode("a"));
        argument.Preserved.Add(Payload("keep"));

        MathArgument copy = argument.Clone();

        Assert.AreNotSame(argument, copy);
        Assert.IsNull(copy.Parent);
        Assert.AreEqual(2, copy.ArgumentSize);
        Assert.HasCount(1, copy.Nodes);
        Assert.AreNotSame(argument.Nodes[0], copy.Nodes[0]);
        Assert.AreSame(copy, copy.Nodes[0].Parent);
        Assert.AreEqual(1, copy.Preserved.Count);
    }

    [TestMethod]
    public void Argument_CopyFrom_RefusesAFilledArgument()
    {
        var host = new ProbeNode("host");
        host.Body.Add(new ProbeNode("a"));

        Assert.ThrowsExactly<InvalidOperationException>(() => host.Body.CopyFrom(new MathArgument()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MathArgument().CopyFrom(null!));
    }

    [TestMethod]
    public void Clone_OfAnAttachedNode_RecordsNothing()
    {
        (Presentation presentation, TextBody body, _, MathZone zone) = NewAttachedZone();
        zone.Add(new ProbeNode("a"));
        body.MarkLayoutClean();
        long version = presentation.Version;

        _ = zone.Clone();
        _ = zone.Nodes[0].Clone();

        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    // ---- Closed hierarchy and layering (FR-MTH-003, IR-MTH-002) ----

    [TestMethod]
    public void MathContent_IsClosedToTheParagraphAndTheZone()
    {
        Type[] kinds =
        [
            .. typeof(MathContent).Assembly.GetTypes()
                .Where(static type => type != typeof(MathContent) && typeof(MathContent).IsAssignableFrom(type))
                .OrderBy(static type => type.Name, StringComparer.Ordinal),
        ];

        CollectionAssert.AreEqual(new[] { typeof(MathParagraph), typeof(MathZone) }, kinds);
        Assert.IsTrue(kinds.All(static type => type.IsSealed));
        Assert.IsTrue(typeof(MathContent).IsAbstract);
        Assert.IsFalse(HasConstructorVisibleOutside(typeof(MathContent)), "Only the assembly can derive from MathContent.");
        Assert.IsFalse(HasConstructorVisibleOutside(typeof(MathNode)), "Only the assembly can derive from MathNode.");
        Assert.IsFalse(HasConstructorVisibleOutside(typeof(MathArgument)), "Structures create their arguments; callers cannot.");
        Assert.IsEmpty(typeof(MathItem).GetConstructors());
    }

    [TestMethod]
    public void TheMathModel_ReferencesNeitherTheTextNorTheRenderingAssemblies()
    {
        string[] references = [.. typeof(MathItem).Assembly.GetReferencedAssemblies().Select(static name => name.Name ?? string.Empty)];

        Assert.IsFalse(references.Any(static name => name.Contains("Rendering", StringComparison.Ordinal)), string.Join(", ", references));
        Assert.IsFalse(references.Any(static name => string.Equals(name, "PowerSharp.Text", StringComparison.Ordinal)), string.Join(", ", references));
    }

    private static bool HasConstructorVisibleOutside(Type type)
    {
        return type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Any(static constructor => constructor.IsPublic || constructor.IsFamily || constructor.IsFamilyOrAssembly);
    }

    // ---- Test nodes ----

    /// <summary>A stand-in for a structure: a math node that owns one argument, as every structure owns its arguments.</summary>
    private sealed class ProbeNode : MathNode
    {
        internal ProbeNode(string name)
        {
            Name = name;
            Body = Adopt(new MathArgument());
        }

        internal string Name { get; }

        internal MathArgument Body { get; }

        internal override string DiagnosticName => "ProbeNode(" + Name + ")";

        internal override void CollectArguments(List<MathArgument> arguments)
        {
            arguments.Add(Body);
        }

        public override MathNode Clone()
        {
            var copy = new ProbeNode(Name);
            copy.Body.CopyFrom(Body);
            MathCloning.CopyPreserved(this, copy);
            return copy;
        }
    }

    /// <summary>A node that holds one text body, standing in for a shape.</summary>
    private sealed class TextHost : ModelNode
    {
        private TextBody? _body;

        public void SetBody(TextBody body)
        {
            SetChild(ref _body, body);
        }
    }

    /// <summary>The hosts of a presentation, so that the bodies they hold are versioned.</summary>
    private sealed class TextHostCollection : ModelCollection<TextHost>
    {
        public TextHostCollection(Presentation owner)
            : base(owner)
        {
        }

        public TextHost Add(TextHost host)
        {
            AttachLast(host);
            return host;
        }
    }
}
