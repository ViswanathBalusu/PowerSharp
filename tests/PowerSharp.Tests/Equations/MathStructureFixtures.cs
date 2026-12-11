// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.RichText;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Fixtures of the structure tests: an equation inside a paragraph of a versioned text body, so that a test can check that a mutation
/// increases the presentation version once and marks the body layout-dirty (FR-MTH-010), and a payload of preserved content.
/// </summary>
internal static class MathStructureFixtures
{
    /// <summary>Creates a presentation whose text body holds a paragraph with an inline equation, and returns the equation's zone.</summary>
    /// <returns>The presentation, the body (layout clean) and the zone.</returns>
    internal static (Presentation Presentation, TextBody Body, MathZone Zone) NewAttachedZone()
    {
        var presentation = new Presentation();
        var hosts = new HostCollection(presentation);
        Host host = hosts.Add(new Host());
        var body = new TextBody();
        host.SetBody(body);
        var zone = new MathZone();
        body.Paragraphs[0].InsertItem(0, MathItem.FromContent(zone));
        body.MarkLayoutClean();
        return (presentation, body, zone);
    }

    /// <summary>Runs <paramref name="action"/> and checks that it recorded exactly one change and marked the body layout-dirty.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="body">The text body.</param>
    /// <param name="action">The mutation.</param>
    internal static void AssertOneChange(Presentation presentation, TextBody body, Action action)
    {
        body.MarkLayoutClean();
        long version = presentation.Version;

        action();

        Assert.AreEqual(version + 1, presentation.Version, "The call must record exactly one change.");
        Assert.IsTrue(body.IsLayoutDirty, "The call must mark the text body layout-dirty.");
    }

    /// <summary>Runs <paramref name="action"/> and checks that it recorded nothing and left the body layout-clean.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="body">The text body.</param>
    /// <param name="action">The call that must change nothing.</param>
    internal static void AssertNoChange(Presentation presentation, TextBody body, Action action)
    {
        body.MarkLayoutClean();
        long version = presentation.Version;

        action();

        Assert.AreEqual(version, presentation.Version, "The call must record nothing.");
        Assert.IsFalse(body.IsLayoutDirty, "The call must not mark the text body layout-dirty.");
    }

    /// <summary>Creates a payload of preserved content that any model node can hold.</summary>
    /// <param name="name">The element name.</param>
    /// <returns>The payload.</returns>
    internal static PreservedPayload Payload(string name)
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

    /// <summary>A node that holds one text body, standing in for a shape.</summary>
    private sealed class Host : ModelNode
    {
        private TextBody? _body;

        public void SetBody(TextBody body)
        {
            SetChild(ref _body, body);
        }
    }

    /// <summary>The hosts of a presentation, so that the bodies they hold are versioned.</summary>
    private sealed class HostCollection : ModelCollection<Host>
    {
        public HostCollection(Presentation owner)
            : base(owner)
        {
        }

        public Host Add(Host host)
        {
            AttachLast(host);
            return host;
        }
    }
}
