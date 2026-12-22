// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Security code performs no network I/O and runs no transforms of a document (T32.13.05, FR-SEC-234, FR-SEC-236, NFR-SEC-005): no network or
/// XSLT API is named, a certificate chain is never built with downloads or online revocation, and no XML signature transform that executes content
/// is referred to. The security code is what lies in a <c>Security</c> or <c>Crypto</c> folder under <c>src/</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-234")]
[Requirement("FR-SEC-236")]
[Requirement("NFR-SEC-005")]
public sealed class SecurityNoNetworkTests
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    private static readonly Regex s_forbidden = new(
        @"\bSystem\s*\.\s*Net\b|\b(HttpClient|HttpWebRequest|WebRequest|WebClient|TcpClient|UdpClient|Socket|Dns|FtpWebRequest)\b"
        + @"|\b(XslCompiledTransform|XslTransform|XmlDsigXsltTransform|XmlDsigXPathTransform|XmlDsigEnvelopedSignatureTransform|XmlUrlResolver)\b"
        + @"|\bDisableCertificateDownloads\s*=\s*false\b|\bRevocationMode\s*=\s*X509RevocationMode\s*\.\s*Online\b",
        RegexOptions.CultureInvariant,
        s_timeout);

    private static readonly Regex s_chain = new(@"\bnew\s+X509Chain\b|\bX509Chain\s+\w+\s*=\s*new\b", RegexOptions.CultureInvariant, s_timeout);

    private static readonly Regex s_noDownloads = new(@"\bDisableCertificateDownloads\s*=\s*true\b", RegexOptions.CultureInvariant, s_timeout);

    private static List<string> Check(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        List<string> violations = [];
        foreach (Match match in s_forbidden.Matches(code))
        {
            violations.Add($"{path}:{code.AsSpan(0, match.Index).Count('\n') + 1}: names {match.Value}; security code does no network I/O and runs no transforms.");
        }

        if (s_chain.IsMatch(code) && !s_noDownloads.IsMatch(code))
        {
            violations.Add($"{path}: builds a certificate chain without DisableCertificateDownloads = true.");
        }

        return violations;
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void SecuritySources_NameNoNetworkOrTransformApi()
    {
        string root = RepositoryReader.Root;
        List<string> violations = [];
        int files = 0;
        foreach (string path in SourceScans.EnumerateCSharpFiles(root, "src"))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Security/", StringComparison.Ordinal) || normalized.Contains("/Crypto/", StringComparison.Ordinal))
            {
                files++;
                violations.AddRange(Check(normalized, File.ReadAllText(Path.Combine(root, path))));
            }
        }

        Assert.IsGreaterThan(20, files, "The scan no longer sees the security sources.");
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("using System.Net;")]
    [DataRow("var c = new HttpClient();")]
    [DataRow("var t = new XslCompiledTransform();")]
    [DataRow("signedXml.AddReference(new XmlDsigXsltTransform());")]
    [DataRow("policy.RevocationMode = X509RevocationMode.Online;")]
    [DataRow("policy.DisableCertificateDownloads = false;")]
    [DataRow("using var chain = new X509Chain();")]
    public void Violations_AreFound(string code)
    {
        Assert.IsNotEmpty(Check("p.cs", code));
    }

    [TestMethod]
    [DataRow("policy.DisableCertificateDownloads = true; var chain = new X509Chain();")]
    [DataRow("if (policy.RevocationMode == X509RevocationMode.Online) { }")]
    [DataRow("// System.Net is not used\nstring s = \"XmlDsigXsltTransform\";")]
    public void CompliantCode_Passes(string code)
    {
        Assert.IsEmpty(Check("p.cs", code));
    }
}
