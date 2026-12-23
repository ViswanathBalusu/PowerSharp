// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Media;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media;

/// <summary>T15.20.02: PS1501 to PS1512 are registered with severities and remediation text (FR-MED-301).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-301")]
public sealed class MediaDiagnosticsTests
{
    [TestMethod]
    public void TheTwelveCodes_AreRegisteredInOrder()
    {
        CollectionAssert.AreEqual(
            Enumerable.Range(1501, 12).Select(static number => "PS" + number.ToString(CultureInfo.InvariantCulture)).ToList(),
            MediaDiagnostics.All.Select(static descriptor => descriptor.Code.ToString()).ToList());
    }

    [TestMethod]
    public void EachCode_HasASeverityAndARemediation()
    {
        foreach (DiagnosticDescriptor descriptor in MediaDiagnostics.All)
        {
            Assert.AreEqual(string.CompareOrdinal(descriptor.Code.ToString(), "PS1510") >= 0 ? DiagnosticSeverity.Info : DiagnosticSeverity.Warning, descriptor.DefaultSeverity, descriptor.Code.ToString());
            Assert.IsTrue(CodeCatalog.TryGet(descriptor.Code, out CodeInfo? info), descriptor.Code.ToString());
            Assert.IsGreaterThan(39, info.Remediation?.Length ?? 0, descriptor.Code.ToString());
        }
    }
}
