// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Export.Requests;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Export;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-481")]
public sealed class ExportRequestSchemaTests
{
    private const string Full = """
        {"format":"pdf","slides":["slide:256"],"includeHidden":true,"layout":{"kind":"handout","handout":{"slidesPerPage":3,"order":"vertical","frameSlides":true,"slideNumbers":false},"notes":{"position":"truncated"},"comments":{"position":"right","includeNoAuthor":true}},"slideFrame":true,"output":{"target":"a.pdf","overwrite":true},"ifMatchVersion":4,"dryRun":false,"pdf":{"compliance":"pdfa-2b"}}
        """;

    [TestMethod]
    public void FullRequest_ComesBackAsItWas()
    {
        ExportRequest request = Read(Full);
        Assert.AreEqual(ExportHandoutOrder.Vertical, request.Layout!.Handout!.Order);
        Assert.AreEqual(ExportCommentsPosition.Right, request.Layout.Comments!.Position);
        Assert.AreEqual(4, request.IfMatchVersion);
        Assert.AreEqual(Full.Trim(), JsonSerializer.Serialize(request, ExportJsonContext.Default.ExportRequest));
    }

    [TestMethod]
    public void ShortRequest_HasOnlyWhatItSays()
    {
        Assert.AreEqual("""{"format":"png"}""", JsonSerializer.Serialize(Read("""{"format":"png"}"""), ExportJsonContext.Default.ExportRequest));
    }

    [TestMethod]
    [DataRow("pdf")]
    [DataRow("xps")]
    [DataRow("svg")]
    [DataRow("emf")]
    [DataRow("png")]
    [DataRow("jpeg")]
    [DataRow("tiff")]
    [DataRow("gif")]
    [DataRow("html")]
    [DataRow("html5")]
    [DataRow("markdown")]
    [DataRow("xaml")]
    [DataRow("frames")]
    public void EveryFormat_HasAMemberWithItsName(string format)
    {
        string json = "{\"format\":\"" + format + "\",\"" + format + "\":{}}";
        ExportRequest request = Read(json);
        Assert.AreEqual(json, JsonSerializer.Serialize(request, ExportJsonContext.Default.ExportRequest));
        Assert.AreEqual(format, request.FormatOptions.Single(static item => item.Options is not null).Format);
    }

    [TestMethod]
    [DataRow("""{"format":"pdf","color":1}""", "/color")]
    [DataRow("""{"format":"pdf","output":{"target":"a","path":"b"}}""", "/output/path")]
    [DataRow("""{"format":"pdf","layout":{"kind":"poster"}}""", "/layout/kind")]
    [DataRow("""{"format":"pdf","layout":{"handout":{"columns":2}}}""", "/layout/handout/columns")]
    [DataRow("""{"format":"pdf","dryRun":"yes"}""", "/dryRun")]
    [DataRow("""{"slides":"1"}""", "")]
    public void WrongMember_IsRefusedWithItsPlace(string json, string place)
    {
        Assert.IsFalse(ExportRequestJson.TryRead(JsonElement.Parse(json), ExportJsonContext.Default.ExportRequest, string.Empty, out _, out OpError? error));
        Assert.AreEqual(PsaCodes.SchemaViolation, error.Code);
        Assert.AreEqual(place, error.JsonPointer, error.ToString());
    }

    [TestMethod]
    public void Layout_BecomesTheOptionsOfTheExporters()
    {
        var errors = new List<OpError>();
        var handout = (HandoutPageLayout)ExportLayoutMapper.ToLayout(Read(Full).Layout! with { Notes = null }, errors);
        Assert.IsEmpty(errors);
        Assert.IsTrue(handout.FrameSlides);
        Assert.IsInstanceOfType<SlidePageLayout>(ExportLayoutMapper.ToLayout(null, errors));
        Assert.IsInstanceOfType<NotesPageLayout>(ExportLayoutMapper.ToLayout(Read("""{"format":"pdf","layout":{"kind":"notes"}}""").Layout, errors));
        Assert.IsEmpty(errors);

        _ = ExportLayoutMapper.ToLayout(Read(Full).Layout, errors);
        Assert.AreEqual("/layout/notes", errors.Single().JsonPointer);
        errors.Clear();
        _ = ExportLayoutMapper.ToLayout(Read("""{"format":"pdf","layout":{"kind":"handout","handout":{"slidesPerPage":5}}}""").Layout, errors);
        Assert.AreEqual(PsaCodes.SchemaViolation, errors.Single().Code);
        Assert.AreEqual("/layout/handout/slidesPerPage", errors.Single().JsonPointer);
    }

    private static ExportRequest Read(string json)
    {
        Assert.IsTrue(ExportRequestJson.TryRead(JsonElement.Parse(json), ExportJsonContext.Default.ExportRequest, string.Empty, out ExportRequest? request, out OpError? error), error?.ToString());
        return request!;
    }
}
