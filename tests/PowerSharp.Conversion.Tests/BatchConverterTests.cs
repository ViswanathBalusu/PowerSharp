// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-032")]
public sealed class BatchConverterTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void Batch_GoesOnAfterInputsThatFail(int parallel)
    {
        string folder = Directory.CreateDirectory(Path.Combine(TestContext.TestRunDirectory!, "batch-" + Guid.NewGuid().ToString("N"))).FullName;
        string good = Save(folder, "good.pptx");
        string last = Save(folder, "last.pptx");
        string locked = Save(folder, "locked.pptx", "open sesame");
        string corrupt = Path.Combine(folder, "corrupt.pptx");
        File.WriteAllBytes(corrupt, [1, 2, 3, 4]);
        string again = Save(Directory.CreateDirectory(Path.Combine(folder, "other")).FullName, "GOOD.pptx");
        string missing = Path.Combine(folder, "missing.pptx");
        string output = Path.Combine(folder, "out");
        var sink = new CollectingDiagnosticsSink();

        BatchConversionResult result = Converter.ConvertBatch(
            [good, corrupt, locked, missing, again, last], output, new ConvertOptions { Format = ExportFormat.Pdf, MaxDegreeOfParallelism = parallel, Diagnostics = sink }, TestContext.CancellationToken);

        CollectionAssert.AreEqual((string[])[good, corrupt, locked, missing, again, last], result.Items.Select(static item => item.InputPath).ToArray());
        CollectionAssert.AreEqual((bool[])[true, false, false, false, false, true], result.Items.Select(static item => item.Succeeded).ToArray());
        foreach (BatchItemResult failed in result.Items.Where(static item => !item.Succeeded))
        {
            Assert.IsNull(failed.Result);
            Assert.StartsWith("PS", failed.ErrorCode!);
            Assert.IsGreaterThan(0, failed.ErrorMessage!.Length);
        }

        Assert.AreNotEqual("PS3405", result.Items[1].ErrorCode, "The library's own error keeps its code.");
        Assert.AreEqual("PS3405", result.Items[4].ErrorCode);
        CollectionAssert.AreEquivalent((string[])["good.pdf", "last.pdf"], Directory.GetFiles(output).Select(Path.GetFileName).ToArray());
        Assert.AreEqual(4, sink.Diagnostics.Count(static item => item.Code.ToString() == "PS3405"));
    }

    [TestMethod]
    public void WrongCalls_AreRefusedBeforeAnythingRuns()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => Converter.ConvertBatch(["a.pptx"], "out", new ConvertOptions()));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Converter.ConvertBatch(["a.pptx", ""], "out", new ConvertOptions { Format = ExportFormat.Pdf }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Converter.ConvertBatch(new string[Converter.MaxBatchInputs + 1], "out", new ConvertOptions { Format = ExportFormat.Pdf }));
        _ = Assert.Throws<OperationCanceledException>(() => Converter.ConvertBatch(["a.pptx"], "out", new ConvertOptions { Format = ExportFormat.Pdf }, new CancellationToken(canceled: true)));
        Assert.IsEmpty(Converter.ConvertBatch([], "out", new ConvertOptions { Format = ExportFormat.Pdf }).Items);
    }

    private static string Save(string folder, string name, string? password = null)
    {
        string path = Path.Combine(folder, name);
        using Presentation presentation = FormatDispatchTests.Deck(1);
        if (password is not null)
        {
            presentation.Security.SetPassword(PowerSharp.Security.SecretValue.FromChars(password));
        }

        presentation.Save(path);
        return path;
    }
}
