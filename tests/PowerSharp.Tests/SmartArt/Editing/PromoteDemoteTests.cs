// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt.Editing;

/// <summary>Promoting and demoting nodes (T18.09.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-046")]
[Requirement("FR-SMA-047")]
public sealed class PromoteDemoteTests
{
    // The first rows are the examples of spec 18 section 6.2.
    [TestMethod]
    [DataRow("A{B C D}", "C", true, "A{B} C{D}")]
    [DataRow("A B{X} C", "C", false, "A B{X C}")]
    [DataRow("A{B C{X} D E} F", "C", true, "A{B} C{X D E} F")]
    [DataRow("A{B{C D}}", "C", true, "A{B C{D}}")]
    [DataRow("A B{Y}", "B", false, "A{B{Y}}")]
    public void PromoteAndDemote_FollowOutlineSemantics(string outline, string node, bool promote, string expected)
    {
        SmartArtDiagram diagram = EditingDeck.Load(outline, out Presentation presentation);
        using (presentation)
        {
            SmartArtNode target = diagram.FindNodeByModelId(node)!;
            SmartArtNodeKey key = target.Key;
            long version = presentation.Version;

            if (promote)
            {
                target.Promote();
            }
            else
            {
                target.Demote();
            }

            Assert.AreEqual(expected, EditingDeck.Outline(diagram));
            Assert.AreEqual(key, target.Key);
            Assert.AreEqual(version + 1, presentation.Version);
            Assert.AreEqual(string.Empty, EditingDeck.Violations(diagram));
        }
    }

    [TestMethod]
    public void InvalidCases_Throw_WithTheReason_AndChangeNothing()
    {
        SmartArtDiagram diagram = EditingDeck.Load("A{B} C", out Presentation presentation);
        using (presentation)
        {
            string before = EditingDeck.Xml(diagram);

            InvalidOperationException top = Assert.ThrowsExactly<InvalidOperationException>(() => diagram.Nodes[1].Promote());
            InvalidOperationException first = Assert.ThrowsExactly<InvalidOperationException>(() => diagram.Nodes[0].Children[0].Demote());
            Assert.ThrowsExactly<InvalidOperationException>(() => diagram.Document.Promote());
            Assert.ThrowsExactly<InvalidOperationException>(() => diagram.Document.Demote());

            Assert.Contains("top level", top.Message);
            Assert.Contains("previous sibling", first.Message);
            Assert.AreEqual(before, EditingDeck.Xml(diagram));
        }
    }
}
