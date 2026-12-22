// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Text;
using PowerSharp.RichText;
using PowerSharp.Tests.Formats.Pptx.Text;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Numbering;

[TestClass]
[Requirement("FR-TXT-070")]
public sealed class UnknownSchemeTests
{
    [TestMethod]
    public void UnknownScheme_NumbersLikeArabicPeriod()
    {
        Assert.AreEqual("7.", AutoNumberFormatter.Format(AutoNumberScheme.Unknown, 7));
    }

    [TestMethod]
    public void UnknownToken_IsReportedWithPS1109OncePerToken()
    {
        static string Bulleted(string token)
        {
            return "<a:pPr><a:buAutoNum type=\"" + token + "\"/></a:pPr>";
        }

        using TextReadHarness harness = new(Bulleted("klingonPeriod") + Bulleted("klingonPeriod") + Bulleted("elvishPlain"));

        for (int i = 0; i < 3; i++)
        {
            var target = new ParagraphProperties();
            ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
            Assert.AreEqual(AutoNumberScheme.Unknown, ((Bullet.AutoNumber)target.Bullet!).Scheme);
            _ = harness.Reader.Read();
        }

        harness.Sink.AssertCount("PS1109", 2);
    }
}
