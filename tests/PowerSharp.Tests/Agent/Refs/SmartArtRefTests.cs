// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using PowerSharp.Tests.SmartArt.Editing;

namespace PowerSharp.Tests.Agent.Refs;

[TestClass]
public sealed class SmartArtRefTests
{
    [TestMethod]
    public void NodeRefs_RoundTrip()
    {
        SmartArtDiagram diagram = EditingDeck.Load("10 11{12}", out Presentation presentation);
        using (presentation)
        {
            foreach (SmartArtNode node in diagram.GetAllNodes())
            {
                var reference = ElementRef.Of(node);

                Assert.EndsWith("/node:" + node.ModelId, reference.ToString());
                Assert.AreSame(node, ElementRef.Parse(reference.ToString()).Resolve(presentation).Node);
            }
        }
    }

    [TestMethod]
    public void TextSteps_AndRanges_AddressTheNodeText()
    {
        SmartArtDiagram diagram = EditingDeck.Load("10 11", out Presentation presentation);
        using (presentation)
        {
            SmartArtNode node = diagram.Nodes[1];
            node.SetText("Build it");
            string reference = ElementRef.Of(node) + "/text";

            Assert.IsTrue(TextRefResolver.TryResolveBody(presentation, ElementRef.Parse(reference), out TextBody? body, out RefError? error), error?.Message);
            Assert.AreEqual(reference, ElementRef.Of(body).ToString());
            Assert.IsTrue(TextRefResolver.TryResolveParagraph(presentation, ElementRef.Parse(reference + "/para:0"), out Paragraph? paragraph, out error), error?.Message);
            Assert.AreEqual(reference + "/para:0", ElementRef.Of(paragraph).ToString());
            Assert.IsTrue(TextRefResolver.TryResolve(presentation, ElementRef.Parse(reference + "/para:0@0..5"), out TextRefTarget? target, out error), error?.Message);
            Assert.AreEqual(TextRefKind.Paragraph, target.Kind);
        }
    }

    [TestMethod]
    public void NodeWithoutText_HasATextRefThatAcceptsText()
    {
        SmartArtDiagram diagram = EditingDeck.Load("10", out Presentation presentation);
        using (presentation)
        {
            string reference = ElementRef.Of(diagram.Nodes[0]) + "/text";

            Assert.IsTrue(TextRefResolver.TryResolveBody(presentation, ElementRef.Parse(reference), out TextBody? body, out RefError? error), error?.Message);
            _ = body.Paragraphs[0].AppendRun("new");

            Assert.AreEqual("new", diagram.Nodes[0].Point.TextBody!.Paragraphs[0].Items.OfType<Run>().Single().Text);
            Assert.AreEqual(reference, ElementRef.Of(body).ToString());
        }
    }

    [TestMethod]
    public void UnknownNode_NamesTheFrameAsNearestAncestor()
    {
        SmartArtDiagram diagram = EditingDeck.Load("10", out Presentation presentation);
        using (presentation)
        {
            string node = ElementRef.Of(diagram.Nodes[0]).ToString();
            string frame = node[..node.LastIndexOf('/')];
            foreach (string key in new[] { "99", "010", "{AB}" })
            {
                RefResolution result = ElementRef.Parse(frame + "/node:" + key + "/text").Resolve(presentation);

                Assert.IsNull(result.Node);
                Assert.AreEqual(RefErrorReason.NotFound, result.Error!.Reason);
                Assert.AreEqual(frame, result.Error.NearestAncestor.ToString());
            }
        }
    }

    [TestMethod]
    public void Ref_StaysValid_AcrossMovePromoteAndReload()
    {
        SmartArtDiagram diagram = EditingDeck.Load("10 11{12 13}", out Presentation presentation);
        using (presentation)
        {
            SmartArtNode node = diagram.FindNodeByModelId("13")!;
            var reference = ElementRef.Of(node);

            node.MoveTo(diagram.FindNodeByModelId("10"), 0);
            node.Promote();

            Assert.AreEqual("13", ((SmartArtNode)reference.Resolve(presentation).Node!).ModelId);
            Assert.AreEqual(reference, ElementRef.Of(diagram.FindNodeByModelId("13")!));

            using Presentation again = SmartArtDeck.Reload(presentation);

            Assert.AreEqual("13", ((SmartArtNode)reference.Resolve(again).Node!).ModelId);
        }
    }
}
