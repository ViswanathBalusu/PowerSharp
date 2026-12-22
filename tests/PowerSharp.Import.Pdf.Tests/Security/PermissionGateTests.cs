// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Security;

/// <summary>Tests of <see cref="PermissionGate"/> (T31.05.05): what each mode needs, the rights of the owner password, and the entry of the import report.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-087")]
[Requirement("FR-IMP-088")]
public sealed class PermissionGateTests
{
    // ISO 32000-2 table 22: bit 3 is print, bit 5 is copy; the bits count from 1.
    private const int PrintOnly = 0b0_0100;
    private const int CopyOnly = 0b1_0000;
    private const int Nothing = 0;

    private readonly CollectingDiagnosticsSink _sink = new();

    private IReadOnlyList<string> Check(PdfSecurity? security, PdfImportMode mode, PdfPermissionPolicy policy = PdfPermissionPolicy.Honor)
    {
        return PermissionGate.Check(security, mode, policy, new DiagnosticsReporter(_sink));
    }

    private static PdfSecurity Security(int permissions, PdfAccess access = PdfAccess.User)
    {
        return new PdfSecurity(4, 4, 128, permissions, access, PdfCryptMethod.AesV2);
    }

    [TestMethod]
    [DataRow(nameof(PdfImportMode.Editable), CopyOnly, PrintOnly, "copy")]
    [DataRow(nameof(PdfImportMode.PictureWithText), CopyOnly, PrintOnly, "copy")]
    [DataRow(nameof(PdfImportMode.Auto), CopyOnly, PrintOnly, "copy")]
    [DataRow(nameof(PdfImportMode.Picture), PrintOnly, CopyOnly, "print")]
    public void EachMode_NeedsItsPermission(string modeName, int enough, int notEnough, string permission)
    {
        PdfImportMode mode = System.Enum.Parse<PdfImportMode>(modeName);
        Assert.IsEmpty(Check(Security(enough), mode));
        Assert.AreEqual(0, _sink.Count);

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => Check(Security(notEnough), mode));
        Assert.AreEqual("PS3118", exception.Code.ToString());
        Assert.Contains("'" + permission + "'", exception.Message);
        Assert.AreEqual("PS3118", _sink.Diagnostics.Single().Code.ToString());

        Assert.IsEmpty(Check(Security(enough), mode, PdfPermissionPolicy.Ignore));
        CollectionAssert.AreEqual(new[] { permission }, Check(Security(notEnough), mode, PdfPermissionPolicy.Ignore).ToArray());
        Assert.AreEqual(1, _sink.Count, "An overridden permission is in the report, not in a diagnostic.");
    }

    [TestMethod]
    public void OwnerPasswordAndPlainFiles_HaveEveryPermission()
    {
        Assert.IsEmpty(Check(Security(Nothing, PdfAccess.Owner), PdfImportMode.Editable));
        Assert.IsEmpty(Check(Security(Nothing, PdfAccess.Owner), PdfImportMode.Picture, PdfPermissionPolicy.Ignore));
        Assert.IsEmpty(Check(null, PdfImportMode.Editable));
        Assert.AreEqual(0, _sink.Count);
    }

    [TestMethod]
    public void OverriddenPermissions_AreInTheReport()
    {
        IReadOnlyList<string> overridden = Check(Security(PrintOnly), PdfImportMode.Editable, PdfPermissionPolicy.Ignore);
        var report = new ImportReport(ImportSourceKind.Pdf, [], [], new Dictionary<string, int>()) { OverriddenPermissions = overridden };

        Assert.Contains("\"overriddenPermissions\":[\"copy\"]", report.ToJson());
        Assert.AreEqual("copy", ImportReport.FromJson(report.ToJson()).OverriddenPermissions.Single());
    }
}
