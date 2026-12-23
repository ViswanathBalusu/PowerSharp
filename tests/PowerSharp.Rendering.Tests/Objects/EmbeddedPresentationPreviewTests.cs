// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Objects;

/// <summary>The preview of an embedded presentation (T15.16.03, FR-MED-097).</summary>
[TestClass]
public sealed class EmbeddedPresentationPreviewTests
{
    [TestMethod]
    public void Create_RendersTheFirstSlide()
    {
        using var source = new TestSceneEnvironment(slides: 1);
        _ = TestSceneEnvironment.AddBox(source.Presentation.Slides[0].Shapes.Shapes, "box");
        using var bytes = new MemoryStream();
        source.Presentation.Save(bytes, PowerSharp.DocumentFormat.Pptx);
        using var host = new TestSceneEnvironment(slides: 1);

        PictureFill preview = EmbeddedPresentationPreview.Create(host.Presentation, bytes.ToArray());

        Assert.IsNotNull(preview.Blip.Image);
        Assert.HasCount(1, host.Presentation.Images);
    }
}
