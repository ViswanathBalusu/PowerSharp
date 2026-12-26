// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Security.Signatures;

namespace PowerSharp.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guide/security.md</c> (T32.16.01) and checks that the page is in step with it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class SecurityGuideSnippetTests
{
    [TestMethod]
    public void GuideProgram_Runs()
    {
        using var presentation = Presentation.Create();
        X509Certificate2 certificate = TestSignatureBuilder.RsaCertificate;
        string passwordText = "Canary-Phrase-41";
        using var writePassword = SecretValue.FromChars("Other-Canary-52");
        var labelId = new Guid("2f1c4b0e-9a51-4d9e-8d3b-6f1f9a7b2c10");
        var siteId = new Guid("7a0d6c52-3f6e-4a2a-9b7a-52c1d8e4f901");

        using var password = SecretValue.FromChars(passwordText);
        presentation.Security.SetPassword(password);
        using var encrypted = new MemoryStream();
        presentation.Save(encrypted, DocumentFormat.Pptx);
        using var opened = Presentation.Load(encrypted.ToArray(), new LoadOptions { Password = password });
        EncryptionInfo? encryption = opened.Security.Encryption;
        opened.Security.RemovePassword();
        presentation.Security.RemovePassword();
        var strong = new SaveOptions { Security = new SecuritySaveOptions { RequireStrongEncryption = true } };
        presentation.Security.SetWriteProtection(writePassword, new WriteProtectionSettings { SpinCount = 200_000 });
        bool accepted = presentation.Security.VerifyWriteProtectionPassword(writePassword);
        WriteProtection? protection = presentation.Security.WriteProtection;
        presentation.Security.RemoveWriteProtection();
        presentation.Security.Signatures.Add(new SignatureRequest(certificate) { Comments = "Approved" });
        using var signed = new MemoryStream();
        presentation.Save(signed, DocumentFormat.Pptx);
        using var loaded = Presentation.Load(signed.ToArray());
        IReadOnlyList<DigitalSignature> results = loaded.Security.Signatures.Verify();
        foreach (DigitalSignature signature in results)
        {
            Console.WriteLine($"{signature.Kind} {signature.Validity} {signature.CoversDocument}");
        }
        var keepSignatures = new SaveOptions { Security = new SecuritySaveOptions { Signatures = SignatureSavePolicy.Fail } };
        SensitivityLabel label = presentation.Security.SensitivityLabels.Set(labelId, siteId, LabelAssignmentMethod.Privileged, ContentMarkings.Footer);
        bool present = presentation.Security.SensitivityLabels.Contains(labelId);
        bool removed = presentation.Security.SensitivityLabels.Remove(labelId);
        SecurityRiskSummary risks = presentation.Security.GetRiskSummary();
        Console.WriteLine($"{risks.Flags}, {risks.Objects.Count} objects");

        Assert.IsNotNull(encryption);
        Assert.IsTrue(strong.Security.RequireStrongEncryption);
        Assert.IsTrue(accepted);
        Assert.IsNotNull(protection);
        Assert.AreEqual(1, results.Count);
        Assert.AreEqual(SignatureSavePolicy.Fail, keepSignatures.Security.Signatures);
        Assert.AreEqual(labelId, label.Id);
        Assert.IsTrue(present && removed);
        Assert.AreEqual(0, risks.Objects.Count);
    }

    [TestMethod]
    public void GuideCode_IsTheCodeThatThisTestCompiles()
    {
        var compiled = File.ReadAllLines(RepositoryFiles.Path("tests/PowerSharp.Tests/Docs/SecurityGuideSnippetTests.cs")).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string[] blocks = [.. CodeBlock().Matches(Guide()).Select(static match => match.Groups[1].Value)];

        Assert.AreNotEqual(0, blocks.Length);
        foreach (string line in blocks.SelectMany(static block => block.Split('\n')).Select(static line => line.Trim()))
        {
            Assert.IsTrue(line.Length == 0 || compiled.Contains(line), "The guide has a line that the test does not compile: " + line);
        }
    }

    private static string Guide()
    {
        return File.ReadAllText(RepositoryFiles.Path("docs/guide/security.md"));
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();
}
