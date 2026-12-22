// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The URIs of chart extensions (T16.11.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-080")]
public sealed class ChartExtensionUriTests
{
    // Copied from [MS-ODRAWXML] revision 35.0, sections 2.2.1 and 2.24.
    [TestMethod]
    [DataRow(ChartExtensionUris.InvertedFill, "{6F2FDCE9-48DA-4B69-8628-5D25D57E5C99}")]
    [DataRow(ChartExtensionUris.PivotOptions, "{781A3756-C4B2-4CAC-9D66-4F8BD8637D16}")]
    [DataRow(ChartExtensionUris.Filtering, "{02D57815-91ED-43cb-92C2-25804820EDAC}")]
    [DataRow(ChartExtensionUris.DataLabels, "{CE6537A1-D6FC-4f65-9D91-7224C49458BB}")]
    [DataRow(ChartExtensionUris.PivotSource, "{723BEF56-08C2-4564-9609-F4CBC75E7E54}")]
    [DataRow(ChartExtensionUris.AxisNumberFormat, "{F40574EE-89B7-4290-83BB-5DA773EAF853}")]
    [DataRow(ChartExtensionUris.AutomaticCategories, "{E218EAE0-A670-482B-9A64-EF95B99D9540}")]
    [DataRow(ChartExtensionUris.UniqueId, "{C3380CC4-5D6E-409C-BE32-E72D297353CC}")]
    [DataRow(ChartExtensionUris.PivotOptions16, "{E28EC0CA-F0BB-4C9C-879D-F8772B89E7AC}")]
    [DataRow(ChartExtensionUris.DataDisplayOptions, "{56B9EC1D-385E-4148-901F-78D8002777C0}")]
    public void Constants_AreThoseOfTheSpecification(string constant, string expected)
    {
        Assert.AreEqual(expected, constant);
    }

    [TestMethod]
    [DataRow("02d57815-91ed-43CB-92c2-25804820edac", true)]
    [DataRow("{02D57815-91ED-43CB-92C2-25804820EDAC}", true)]
    [DataRow("{02D57815-91ED-43cb-92C2-25804820EDAD}", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void Comparison_IgnoresCaseAndBraces(string? uri, bool expected)
    {
        Assert.AreEqual(expected, ChartExtensionUris.AreSame(uri, ChartExtensionUris.Filtering));
        Assert.AreEqual(expected, ChartExtensionRegistry.Find("ser", uri) is not null);
    }
}
