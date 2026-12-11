// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>The source masker that the security scans rely on to ignore comments and literals (T35.11.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-171")]
public sealed class CodeMaskerTests
{
    [TestMethod]
    [DataRow("// new XmlReaderSettings", "code();\n")]
    [DataRow("/* new XmlReaderSettings */", "code();\n")]
    [DataRow("/// <see cref=\"ZipArchive\"/>", "code();\n")]
    [DataRow("var s = \"new XmlReaderSettings\";", "code();\n")]
    [DataRow("var s = @\"a \"\"ZipArchive\"\" b\";", "code();\n")]
    [DataRow("var s = $\"{x} ZipFile.Open\";", "code();\n")]
    [DataRow("var s = \"\"\"\n    ZipArchive \"quoted\" \n    \"\"\";", "code();\n")]
    [DataRow("var c = 'Z'; var q = '\"'; var t = \"ZipArchive\\\"ZipFile.\";", "code();\n")]
    public void Mask_CommentsAndLiterals_AreBlankedAndCodeStays(string commented, string code)
    {
        string text = commented + "\n" + code;

        string masked = CodeMasker.Mask(text);

        Assert.AreEqual(text.Length, masked.Length);
        Assert.DoesNotContain("XmlReaderSettings", masked);
        Assert.DoesNotContain("ZipArchive", masked);
        Assert.DoesNotContain("ZipFile", masked);
        Assert.EndsWith("\ncode();\n", masked);
    }

    [TestMethod]
    public void Mask_Code_IsUnchanged()
    {
        const string Code = "var s = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };\n";

        Assert.AreEqual(Code, CodeMasker.Mask(Code));
    }

    [TestMethod]
    public void Mask_MultilineComment_KeepsTheLineBreaks()
    {
        const string Text = "a\n/* one\n two\n three */\nb\n";

        string masked = CodeMasker.Mask(Text);

        Assert.AreEqual(Text.Count(static c => c == '\n'), masked.Count(static c => c == '\n'));
        Assert.AreEqual(5, CodeMasker.LineOf(masked, masked.IndexOf('b', StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("var s = \"open")]
    [DataRow("/* open")]
    [DataRow("var s = @\"open")]
    [DataRow("var c = '")]
    [DataRow("var s = \"\"\"open")]
    public void Mask_UnterminatedLiterals_DoNotThrowAndKeepTheLength(string text)
    {
        Assert.AreEqual(text.Length, CodeMasker.Mask(text).Length);
    }

    [TestMethod]
    public void LineOf_Offsets_AreOneBased()
    {
        const string Text = "a\nb\nc";

        Assert.AreEqual(1, CodeMasker.LineOf(Text, 0));
        Assert.AreEqual(2, CodeMasker.LineOf(Text, 2));
        Assert.AreEqual(3, CodeMasker.LineOf(Text, 4));
    }
}
