// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-001")]
[Requirement("FR-SMA-006")]
[Requirement("IR-SMA-001")]
public sealed class SmartArtFrameTests
{
    private static PreservedPayload Payload()
    {
        return PreservedPayload.CreateRecord(default, "x", "x"u8);
    }

    [TestMethod]
    public void Frame_OwnsOneDiagram()
    {
        var frame = new SmartArtFrame();

        Assert.AreSame(frame, frame.Diagram.Parent);
        Assert.AreEqual(SmartArtDrawingState.Absent, frame.Diagram.DrawingState);
        Assert.IsTrue(typeof(GraphicFrame).IsAssignableFrom(typeof(SmartArtFrame)) && typeof(SmartArtFrame).IsSealed);
        Assert.AreEqual(ShapeKind.SmartArt, frame.Kind);
        Assert.AreEqual("http://schemas.openxmlformats.org/drawingml/2006/diagram", frame.GraphicDataUri);
    }

    [TestMethod]
    [DataRow(true, SmartArtDrawingState.Fresh, SmartArtDrawingState.Stale)]
    [DataRow(false, SmartArtDrawingState.Absent, SmartArtDrawingState.Absent)]
    public void DrawingState_FollowsTheDrawingAndMarkStale(bool drawing, SmartArtDrawingState loaded, SmartArtDrawingState marked)
    {
        var frame = new SmartArtFrame();
        frame.Diagram.Load(Payload(), Payload(), Payload(), Payload(), drawing ? Payload() : null);
        Assert.AreEqual(loaded, frame.Diagram.DrawingState);

        frame.Diagram.MarkStale(SmartArtStaleReason.NodeTree);

        Assert.AreEqual(marked, frame.Diagram.DrawingState);
        SmartArtFrame copy = frame.Copy(static payload => payload);
        Assert.AreEqual(marked, copy.Diagram.DrawingState);
        Assert.AreNotSame(frame.Diagram, copy.Diagram);
    }
}
