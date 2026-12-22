// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-152")]
public sealed class LegacyDiagramConvertTests
{
    private const string Diagram =
        "<v:group id=\"_x0000_s1026\" editas=\"orgchart\" coordsize=\"4000,2000\"><v:rect style=\"left:0;top:0;width:4000;height:2000\"><v:textbox><div>Text</div></v:textbox></v:rect></v:group>";

    [TestMethod]
    public void ConvertToGroup_ReplacesTheFrameInItsPlace()
    {
        Presentation presentation = ObjectDecks.Load(LegacyDiagramMappingTests.Deck(Diagram));
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        int index = shapes.IndexOf(shapes.OfType<LegacyDiagramFrame>().Single());

        GroupShape group = shapes.OfType<LegacyDiagramFrame>().Single().ConvertToGroup();

        Assert.AreEqual((index, "Chart of the team", "Who"), (shapes.IndexOf(group), group.Name, group.AltText));
        Assert.AreEqual("Before,Chart of the team,After", string.Join(',', shapes.Where(static shape => shape.Name is "Before" or "After" or "Chart of the team").Select(static shape => shape.Name)));
        Presentation loaded = ObjectDecks.Load(ObjectDecks.Save(presentation));
        GroupShape read = loaded.Slides[0].Shapes.Shapes.OfType<GroupShape>().Single();
        Assert.AreEqual("Text", ((AutoShape)read.Shapes[0]).TextBody!.Paragraphs[0].Runs.Single().Text);
        Assert.AreEqual(1_000_000, read.Transform!.Offset!.Value.X.Emu);
        Assert.IsEmpty(loaded.Slides[0].Shapes.Shapes.OfType<LegacyDiagramFrame>());
    }

    [TestMethod]
    public void NothingToConvert_LeavesTheSlideAsItWas()
    {
        Presentation presentation = ObjectDecks.Load(LegacyDiagramMappingTests.Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"/>"));
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        int count = shapes.Count;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => shapes.OfType<LegacyDiagramFrame>().Single().ConvertToGroup());

        Assert.AreEqual(count, shapes.Count);
    }
}
