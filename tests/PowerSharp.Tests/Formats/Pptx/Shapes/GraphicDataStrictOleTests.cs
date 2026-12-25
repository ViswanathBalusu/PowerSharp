// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>The Strict form of the graphic-data URI of an OLE object, as a Strict package saved by PowerPoint 16.0 build 20625 has it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class GraphicDataStrictOleTests
{
    [TestMethod]
    [Requirement("TR-PPTX-009")]
    public void StrictUri_OfAnOleObject_IsTheOneOfPowerPointAndReadsBack()
    {
        const string Strict = "http://purl.oclc.org/ooxml/officeDocument/oleObject";

        Assert.AreEqual(Strict, GraphicDataUriTable.ToStrictUri(GraphicDataUriTable.OleUri));
        Assert.AreEqual(GraphicDataUriTable.OleUri, GraphicDataUriTable.ToTransitionalUri(Strict));
        Assert.AreEqual(GraphicDataUriTable.OleUri, GraphicDataUriTable.ToTransitionalUri("http://purl.oclc.org/ooxml/presentationml/ole"));
    }
}
