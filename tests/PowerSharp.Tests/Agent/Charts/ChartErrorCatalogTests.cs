// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-431")]
public sealed class ChartErrorCatalogTests
{
    [TestMethod]
    public void EveryChartCode_HasARemediation()
    {
        var codes = Enumerable.Range(1601, 21).Select(static number => "PSA" + number.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();

        foreach (string code in codes)
        {
            Assert.IsFalse(string.IsNullOrEmpty(PsaCodes.Get(code).Remediation), code);
        }
    }
}
