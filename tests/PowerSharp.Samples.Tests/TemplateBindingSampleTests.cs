// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Samples.TemplateBinding;

namespace PowerSharp.Samples.Tests;

/// <summary>The sample of template binding (T40.39.02).</summary>
[TestClass]
public sealed class TemplateBindingSampleTests
{
    [TestMethod]
    public void TheReport_HasTheDataInTheTemplate()
    {
        (byte[] file, string[] texts, string[] unresolved) = Report.Make(ReportTemplate.Create(), ReportTemplate.Data);

        Assert.AreSequenceEqual(
            [
                "QUARTERLY REPORT; 1 October 2026",
                "Order = Amount; Alpha = 1,200.50; Beta = 310.00",
                "North (0); North: note 0; North: note 1",
                "South (1); South: note 0",
            ],
            texts);
        Assert.IsEmpty(unresolved);
        using var reloaded = Presentation.Load(file);
        Assert.AreSequenceEqual(texts, [.. ReportTemplate.Texts(reloaded)]);
    }

    [TestMethod]
    public void TheSchema_NamesTheDataAndRefusesWhatIsNotComplete()
    {
        byte[] template = ReportTemplate.Create();

        Assert.AreSequenceEqual(["title", "date", "orders", "sales", "regions"], Report.RequiredNames(template));
        Assert.IsEmpty(Report.Check(template, ReportTemplate.Data));
        string[] errors = Report.Check(template, """{ "title": "Without the rest" }""");
        Assert.IsNotEmpty(errors);
        Assert.IsTrue(errors.All(static error => error.StartsWith("PSA4003 ", StringComparison.Ordinal)));
    }
}
