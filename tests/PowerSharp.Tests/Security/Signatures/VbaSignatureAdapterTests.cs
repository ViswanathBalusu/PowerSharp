// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="VbaSignatureAdapter"/> (T32.09.04, FR-SEC-174) on results built here: the verification of VBA signatures (T33.07.02) that
/// would read a signed PPTM does not exist yet.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-174")]
public sealed class VbaSignatureAdapterTests
{
    [TestMethod]
    public void AResult_AppearsInTheSignatureListWithItsValidity()
    {
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.VbaSignatures = () => [new VbaSignatureResult(SignatureValidity.Unverified, [SignatureProblemKind.RevocationUnknown])];

        DigitalSignature signature = presentation.Security.Signatures.Single();

        Assert.AreEqual(SignatureKind.VbaProject, signature.Kind);
        Assert.AreEqual(SignatureValidity.Unverified, signature.Validity);
        Assert.AreEqual(SignatureProblemKind.RevocationUnknown, signature.Problems.Single().Kind);
    }

    [TestMethod]
    public void AValidityBetterThanTheProblems_IsLowered()
    {
        DigitalSignature signature = VbaSignatureAdapter.ToSignature(new VbaSignatureResult(SignatureValidity.Valid, [SignatureProblemKind.ContentChanged]));

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
    }
}
