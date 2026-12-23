// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Objects;
using PowerSharp.Tests.Agent.Lint.Media;
using PowerSharp.Tests.Agent.Operations.Objects;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media;

/// <summary>T15.20.03: extraction streams a payload without reading it whole, counted by the blob store (FR-MED-303).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-303")]
public sealed class MediaExtractionStreamTests
{
    [TestMethod]
    public void ReadingTheStartOfAnEmbeddedObject_DoesNotReadItAll()
    {
        var deck = new ObjectFixture();
        OleObjectFrame frame = deck.Slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(new byte[8 * 1024 * 1024], "large.bin"), MediaLintDecks.Box);
        Presentation presentation = deck.Presentation;
        long before = presentation.Blobs.Metrics.TotalBytesRead;

        using Stream data = ((EmbeddedOle)frame.Source).Data.OpenNativeData();
        data.ReadExactly(new byte[1024]);

        Assert.IsLessThan(1024L * 1024, presentation.Blobs.Metrics.TotalBytesRead - before);
    }
}
