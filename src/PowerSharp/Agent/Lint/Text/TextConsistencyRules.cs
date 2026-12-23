// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Writing;

// PSL1108: a run whose language cannot write its letters.
internal sealed class LanguageMismatchRule : ILintRule
{
    // A few Greek or other letters are symbols of a formula or a unit, not text of another language.
    private const int FewestLetters = 4;

    public LintRuleDescriptor Descriptor { get; } = new("PSL1108", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach ((_, TextBody body) in TextRules.Bodies(context))
        {
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                foreach (InlineItem item in paragraph.Items)
                {
                    if (item is Run run && run.Properties.Language is { } language && Script(run.Text) is { } script
                        && !Writes(language, script)
                        && !(script != UnicodeScript.Latin && run.Properties.AlternateLanguage is { } other && Writes(other, script)))
                    {
                        var reference = ElementRef.Of(run);
                        context.Report(
                            reference,
                            FormattableString.Invariant($"The language is {language} and the text is {script}."),
                            suggestedOps: [new SetLanguageOperation { Target = reference.ToString(), Language = LanguageOf(script) }]);
                    }
                }
            }
        }
    }

    // The script of most letters of a text, among the scripts that the rule knows a language for.
    private static UnicodeScript? Script(string text)
    {
        var counts = new Dictionary<UnicodeScript, int>();
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (Rune.IsLetter(rune))
            {
                UnicodeScript script = CoreUnicode.GetScript(rune.Value);
                script = script == UnicodeScript.Katakana ? UnicodeScript.Hiragana : script;
                counts[script] = counts.GetValueOrDefault(script) + 1;
            }
        }

        UnicodeScript? best = null;
        int most = FewestLetters - 1;
        foreach ((UnicodeScript script, int count) in counts)
        {
            if (count > most && LanguageOf(script) is not null)
            {
                (best, most) = (script, count);
            }
        }

        return best;
    }

    private static string? LanguageOf(UnicodeScript script)
    {
        return script switch
        {
            UnicodeScript.Latin => "en-US",
            UnicodeScript.Cyrillic => "ru-RU",
            UnicodeScript.Greek => "el-GR",
            UnicodeScript.Hebrew => "he-IL",
            UnicodeScript.Arabic => "ar-SA",
            UnicodeScript.Devanagari => "hi-IN",
            UnicodeScript.Thai => "th-TH",
            UnicodeScript.Hangul => "ko-KR",
            UnicodeScript.Hiragana => "ja-JP",
            UnicodeScript.Han => "zh-CN",
            _ => null,
        };
    }

    // Languages that the table does not name, or that are written in more than one script, are never a mismatch.
    private static bool Writes(string language, UnicodeScript script)
    {
        int dash = language.IndexOf('-', StringComparison.Ordinal);
        string primary = dash < 0 ? language : language[..dash];
        return primary.ToUpperInvariant() switch
        {
            "EN" or "DE" or "FR" or "ES" or "IT" or "PT" or "NL" or "SV" or "DA" or "NB" or "NN" or "FI" or "PL" or "CS" or "SK" or "HU" or "RO" or "TR" or "ID" or "VI" => script == UnicodeScript.Latin,
            "RU" or "UK" or "BG" or "BE" or "MK" => script == UnicodeScript.Cyrillic,
            "EL" => script == UnicodeScript.Greek,
            "HE" or "YI" => script == UnicodeScript.Hebrew,
            "AR" or "FA" or "UR" => script == UnicodeScript.Arabic,
            "HI" or "MR" or "NE" => script == UnicodeScript.Devanagari,
            "TH" => script == UnicodeScript.Thai,
            "KO" => script is UnicodeScript.Hangul or UnicodeScript.Han,
            "JA" => script is UnicodeScript.Hiragana or UnicodeScript.Han,
            "ZH" => script == UnicodeScript.Han,
            _ => true,
        };
    }
}

// PSL1109: titles of one layout of which some keep the look of the layout and some do not.
internal sealed class TitleOverrideRule : ILintRule
{
    private static readonly string[] s_properties = ["size", "font", "color"];

    public LintRuleDescriptor Descriptor { get; } = new("PSL1109", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        if (Title(context.Slide) is not { TextBody: { } body })
        {
            return;
        }

        bool[] mine = Overrides(body);
        if (!Array.Exists(mine, static value => value))
        {
            return;
        }

        var differing = new List<string>(s_properties.Length);
        foreach (Slide other in context.Presentation.Slides)
        {
            if (other != context.Slide && other.Layout == context.Slide.Layout && Title(other) is { TextBody: { } title })
            {
                bool[] theirs = Overrides(title);
                for (int i = 0; i < s_properties.Length; i++)
                {
                    if (mine[i] && !theirs[i] && !differing.Contains(s_properties[i]))
                    {
                        differing.Add(s_properties[i]);
                    }
                }
            }
        }

        if (differing.Count > 0)
        {
            var reference = ElementRef.Of(body);
            context.Report(
                reference,
                "It sets " + string.Join(", ", differing) + " where titles of other slides of its layout do not.",
                suggestedOps: [new FormatTextOperation { Target = reference.ToString(), Format = new RunFormatJson { Clear = differing } }]);
        }
    }

    private static AutoShape? Title(Slide slide)
    {
        foreach (Shape shape in slide.Shapes.Shapes)
        {
            if (shape is AutoShape { Placeholder.Type: PlaceholderType.Title or PlaceholderType.CenteredTitle, IsHidden: false } title)
            {
                return title;
            }
        }

        return null;
    }

    private static bool[] Overrides(TextBody body)
    {
        bool[] result = new bool[s_properties.Length];
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (InlineItem item in paragraph.Items)
            {
                if (item is Run run)
                {
                    result[0] |= run.Properties.Size is not null;
                    result[1] |= run.Properties.Latin is not null;
                    result[2] |= run.Properties.Fill is not null;
                }
            }
        }

        return result;
    }
}
