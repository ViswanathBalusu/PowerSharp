// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.RichText;
using static PowerSharp.Tests.RichText.EditFixture;

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

[TestClass]
[Requirement("TR-TXT-010")]
public sealed class RunNormalizerPropertyTests
{
    private static readonly string[] s_attributes = [string.Empty, "b=\"1\"", "b=\"0\"", "sz=\"1800\"", "sz=\"2000\" i=\"1\"", "dirty=\"0\"", "lang=\"de-DE\""];

    private static readonly string[] s_texts = [string.Empty, "a", "bc", " ", "d e"];

    [TestMethod]
    [Timeout(120000, CooperativeCancellation = true)]
    public void NormalizationKeepsTextAndLookAndIsIdempotent()
    {
        // A fixed seed: a failure names its case and repeats.
        var random = new Random(20261222);
        for (int test = 0; test < 10_000; test++)
        {
            string[] paragraphs = new string[1 + random.Next(2)];
            for (int p = 0; p < paragraphs.Length; p++)
            {
                var items = new List<string>();
                for (int i = random.Next(6); i > 0; i--)
                {
                    items.Add(random.Next(8) == 0 ? "<a:br/>" : R(s_texts[random.Next(s_texts.Length)], s_attributes[random.Next(s_attributes.Length)]));
                }

                paragraphs[p] = P([.. items]);
            }

            TextBody body = Read(string.Concat(paragraphs));
            string text = string.Join('\n', body.Paragraphs.Select(static paragraph => paragraph.Text));
            string look = Look(body);

            _ = body.NormalizeRuns();

            Assert.AreEqual(text, string.Join('\n', body.Paragraphs.Select(static paragraph => paragraph.Text)), "case " + test.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(look, Look(body), "case " + test.ToString(System.Globalization.CultureInfo.InvariantCulture));
            string once = Write(body);
            Assert.AreEqual(new RunNormalizationResult(0, 0), body.NormalizeRuns(), "case " + test.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(once, Write(body));
        }
    }

    // What every character looks like, one entry per code unit.
    private static string Look(TextBody body)
    {
        var look = new StringBuilder();
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>())
        {
            EffectiveRunProperties values = run.GetEffective();
            foreach (char c in run.Text)
            {
                _ = look.Append(c).Append(values.Size.Emu).Append(values.Bold).Append(values.Italic).Append(values.Language).Append(';');
            }
        }

        return look.ToString();
    }
}
