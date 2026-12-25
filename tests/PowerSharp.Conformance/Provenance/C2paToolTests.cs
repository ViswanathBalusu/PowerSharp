// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Provenance.Verification;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Provenance;

/// <summary>
/// Produces the files that the reference tool of C2PA verifies in a nightly job (T40.22.06, TR-ENH-007): signed JPEG, PNG and PDF files and a file with a sidecar. <c>POWERSHARP_C2PA_OUTPUTS</c>
/// names the directory that gets them together with the root certificate; without it only the own verifier looks at them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-ENH-007")]
public sealed class C2paToolTests
{
    public const string OutputsVariable = "POWERSHARP_C2PA_OUTPUTS";

    [TestMethod]
    public void Outputs_AreValid_AndAreWrittenForTheReferenceTool()
    {
        (byte[] svg, byte[] sidecar) = C2paOutputs.Svg();
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["signed.png"] = C2paOutputs.Png(),
            ["signed-twice.png"] = C2paOutputs.PngTwice(),
            ["signed.jpg"] = C2paOutputs.Jpeg(),
            ["signed.pdf"] = C2paOutputs.Pdf(),
        };

        foreach ((string name, byte[] content) in files)
        {
            VerificationResult result = ProvenanceVerifier.Verify(content);
            Assert.AreEqual(ManifestStatus.Valid, result.Status, name + ": " + result.Reason);
        }

        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.VerifySidecar(svg, sidecar).Status);
        if (Environment.GetEnvironmentVariable(OutputsVariable) is not { Length: > 0 } folder)
        {
            return;
        }

        _ = Directory.CreateDirectory(folder);
        files.Add("beside.svg", svg);
        files.Add("beside.c2pa", sidecar);
        foreach ((string name, byte[] content) in files)
        {
            File.WriteAllBytes(Path.Combine(folder, name), content);
        }

        File.WriteAllText(Path.Combine(folder, "root.pem"), C2paOutputs.RootPem);
    }
}
