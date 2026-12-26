// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Import;

/// <summary>Tests of the import operations for hosts (T39.04.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-104")]
[Requirement("FR-IMP-470")]
public sealed class ImportOperationsTests
{
    private const string Content = "1 0 0 rg 10 10 60 30 re f";

    private static readonly byte[] s_pdf = Encoding.ASCII.GetBytes(
        "%PDF-1.7\n1 0 obj << /Pages 2 0 R >> endobj 2 0 obj << /Kids [3 0 R] /MediaBox [0 0 200 100] >> endobj 3 0 obj << /Type /Page /Contents 4 0 R >> endobj "
        + $"4 0 obj << /Length {Content.Length} >> stream\n{Content}\nendstream endobj trailer << /Root 1 0 R >>");

    [TestMethod]
    public void Registry_HasTheCoreAndTheImportPackages()
    {
        string[] added = ["importHtml", "importHtmlSlides", "importPdfPages"];
        string[] core = [.. OperationRegistry.Core.Operations.Select(static operation => operation.Name)];
        CollectionAssert.AreEquivalent(core.Concat(added).ToArray(), ImportOperations.Registry.Operations.Select(static operation => operation.Name).ToArray());
        CollectionAssert.AreEquivalent(added, ImportOperations.AddTo(new OperationRegistryBuilder()).Build().Operations.Select(static operation => operation.Name).ToArray());

        OperationRegistry first = ImportOperations.Registry;
        OperationRegistry second = ImportOperations.Registry;
        Assert.AreSame(first, second);

        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => ImportOperations.AddTo(null!));
    }

    [TestMethod]
    public void ImportPdfPages_DrawsPagesAsPictures()
    {
        using var presentation = Presentation.Create();
        ApplyResult result = new OperationEngine(ImportOperations.Registry).ApplyJson(
            presentation, "{\"ops\":[{\"op\":\"importPdfPages\",\"mode\":\"picture\",\"source\":{\"dataUri\":\"data:application/pdf;base64," + Convert.ToBase64String(s_pdf) + "\"}}]}");
        Assert.AreEqual(ApplyStatus.Applied, result.Status, result.ToJson(ImportOperations.Registry));
        Assert.IsTrue(presentation.Slides[^1].Shapes.Shapes.OfType<PictureFrame>().Any());
    }

    [TestMethod]
    public void DescribePdf_GivesThePages_AndLeavesTheStreamOpen()
    {
        using var stream = new MemoryStream(s_pdf);
        var json = JsonElement.Parse(ImportOperations.DescribePdf(stream, CancellationToken.None));
        Assert.AreEqual(1, json.GetProperty("pageCount").GetInt32());
        Assert.IsTrue(stream.CanRead);
    }
}
