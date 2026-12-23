// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Data;

[TestClass]
public sealed class ExternalWorkbookTests
{
    private static readonly Uri s_target = new("data/sales.xlsx", UriKind.Relative);

    private static byte[] Linked()
    {
        Chart chart = DataCharts.Small();
        chart.Data.LinkExternalWorkbook(s_target, new ExternalWorkbookLinkOptions { UpdateChartData = false, AutoUpdate = true });
        return ChartDeck.Save(chart.Presentation!);
    }

    private static byte[] Target()
    {
        Chart other = DataCharts.Small();
        other.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(50.0);
        using var bytes = new MemoryStream();
        other.Data.CopyWorkbookTo(bytes);
        return bytes.ToArray();
    }

    private static Chart Load(byte[] deck, IResourceResolver? resolver, CollectingDiagnosticsSink sink)
    {
        var options = new LoadOptions { Resources = resolver, Diagnostics = new DiagnosticsOptions { Sink = sink } };
        return ChartDeck.FrameOf(Presentation.Load(new MemoryStream(deck), options)).Chart;
    }

    [TestMethod]
    public void ALinkIsWrittenAsAnExternalRelationshipWithoutAnEmbeddedWorkbook()
    {
        byte[] saved = Linked();

        Assert.AreEqual(string.Empty, ChartDeck.Parts(saved, "ppt/embeddings/"));
        Chart chart = Load(saved, null, new CollectingDiagnosticsSink());
        Assert.AreEqual(ChartDataSourceKind.ExternalWorkbook, chart.Data.SourceKind);
        Assert.AreEqual(s_target.OriginalString, chart.Data.ExternalWorkbook!.OriginalString);
        Assert.IsTrue(chart.Data.AutoUpdate);
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
    }

    [TestMethod]
    public void WithoutAResolverNothingIsOpenedAndTheCachesStay()
    {
        var sink = new CollectingDiagnosticsSink();
        Chart chart = Load(Linked(), null, sink);

        ChartRefreshResult result = chart.Data.Refresh();
        _ = chart.Data.Refresh();

        Assert.AreEqual(0, result.ReferenceCount);
        Assert.AreEqual(1, sink.Diagnostics.Count(static one => one.Code.ToString() == "PS1609"));
        ChartWorkbookException error = Assert.ThrowsExactly<ChartWorkbookException>(() => chart.Data.GetWorkbook());
        Assert.AreEqual("PS1609", error.Code.ToString());
    }

    [TestMethod]
    public void TheResolverGivesAReadOnlyWorkbook()
    {
        var resolver = new Resolver(Target());
        Chart chart = Load(Linked(), resolver, new CollectingDiagnosticsSink());

        _ = chart.Data.Refresh();

        Assert.AreEqual("North 50,2 / South 3,4", DataCharts.Values(chart));
        Assert.AreEqual(s_target.OriginalString, resolver.Asked);
        ChartWorkbookException error = Assert.ThrowsExactly<ChartWorkbookException>(() => chart.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(1.0));
        Assert.AreEqual("PS1608", error.Code.ToString());
    }

    [TestMethod]
    public void EmbedTakesTheBytesOfTheResolverUnchanged()
    {
        byte[] target = Target();
        Chart chart = Load(Linked(), new Resolver(target), new CollectingDiagnosticsSink());

        chart.Data.EmbedWorkbook();
        byte[] saved = ChartDeck.Save(chart.Presentation!);

        Assert.AreEqual(ChartDataSourceKind.EmbeddedWorkbook, chart.Data.SourceKind);
        CollectionAssert.AreEqual(target, ChartDeck.Bytes(saved, "ppt/embeddings/" + ChartDeck.Parts(saved, "ppt/embeddings/")));
    }

    [TestMethod]
    public void EmbedWithoutTheTargetBuildsTheWorkbookFromTheCaches()
    {
        var sink = new CollectingDiagnosticsSink();
        Chart chart = Load(Linked(), null, sink);

        chart.Data.EmbedWorkbook();
        Chart reloaded = DataCharts.Reload(chart);

        Assert.AreEqual(ChartDataSourceKind.EmbeddedWorkbook, reloaded.Data.SourceKind);
        Assert.AreEqual(1, reloaded.Data.GetWorkbook().Worksheets[0][1, 1].Value.Number);
        Assert.IsTrue(sink.Diagnostics.Any(static one => one.Code.ToString() == "PS1609"));
    }

    private sealed class Resolver(byte[] content) : IResourceResolver
    {
        public string? Asked { get; private set; }

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Asked = request.Target;
            return ValueTask.FromResult<ResourceResolution>(new ResourceResolution.Provided(ResourceContent.FromBytes(content, "application/octet-stream")));
        }
    }
}
