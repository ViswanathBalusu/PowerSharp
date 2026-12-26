// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Lint.Writing;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Equations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Equations;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Equations;

/// <summary>
/// The rules about equations that need no layout (spec 19 section 12.4, FR-MTH-407): PSL1902 an equation in a font that is not one for math, PSL1903 a picture that shows an equation
/// and PSL1905 LaTeX between <c>$</c> signs in text.
/// </summary>
internal static class CoreMathRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new MathTypefaceRule(), new EquationPictureRule(), new LatexTextRule()]);

    /// <summary>The equations in the visible text of a slide, with the body that holds each.</summary>
    internal static IEnumerable<(TextBody Body, MathItem Item)> Equations(LintContext context)
    {
        foreach ((_, TextBody body) in TextRules.Bodies(context))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                foreach (InlineItem item in paragraph.Items)
                {
                    if (item is MathItem math)
                    {
                        yield return (body, math);
                    }
                }
            }
        }
    }

    // PSL1902. A run of ordinary text in an equation (m:nor) may have any font, and a reference to a font of the theme counts as none, as in the layout.
    private sealed class MathTypefaceRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1902", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((_, MathItem item) in Equations(context))
            {
                string[] fonts =
                [
                    .. MathViewBuilder.Walk(item.Content).OfType<MathRun>()
                        .Where(static run => !run.DeclaredProperties.EffectiveNormalText)
                        .Select(static run => run.DeclaredDrawingProperties?.Latin?.Typeface)
                        .OfType<string>()
                        .Where(static font => font.Length > 0 && font[0] != '+' && !MathDefaults.IsMathFont(font))
                        .Distinct(StringComparer.OrdinalIgnoreCase),
                ];
                if (fonts.Length > 0)
                {
                    var reference = ElementRef.Of(item);
                    context.Report(
                        reference,
                        "Fonts: {fonts}.",
                        [new LintValue("fonts", string.Join(", ", fonts))],
                        [new SetMathFormatOperation { Target = reference.ToString(), Font = MathDefaults.MathFont }]);
                }
            }
        }
    }

    // PSL1903. A picture has no text that could take the equation, so a text box in its place does.
    private sealed class EquationPictureRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1903", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach (PictureFrame picture in ContentRules.Shapes(context.Slide).OfType<PictureFrame>())
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                if (picture is MediaFrame or CameraFeedFrame || (EquationText.Find(picture.AltText) ?? EquationText.Find(picture.Name)) is not { } latex)
                {
                    continue;
                }

                var reference = ElementRef.Of(picture);
                string alias = FormattableString.Invariant($"equation{context.Slide.Id}x{picture.Id}");
                Rect2D bounds = picture.GetSlideBounds(BoundsKind.Frame);
                context.Report(
                    reference,
                    "LaTeX: {latex}.",
                    [new LintValue("latex", latex)],
                    [
                        new AddShapeOperation
                        {
                            Parent = ElementRef.Of(context.Slide).ToString(),
                            Kind = AddShapeKind.TextBox,
                            Bounds = BoundsJson.Create(
                                LengthJson.FromEmu(bounds.X.Emu), LengthJson.FromEmu(bounds.Y.Emu), LengthJson.FromEmu(bounds.Width.Emu), LengthJson.FromEmu(bounds.Height.Emu)),
                            As = alias,
                        },
                        new InsertMathOperation { Target = "$" + alias, Latex = latex },
                        new DeleteElementOperation { Targets = [reference.ToString()] },
                    ]);
            }
        }
    }

    // PSL1905. One finding for each text: display math splits its paragraph, which moves the paragraphs behind it.
    private sealed class LatexTextRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1905", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((_, TextBody body) in TextRules.Bodies(context))
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                int count = body.Paragraphs.Count(static paragraph => LatexTextConverter.HasSpan(paragraph, LatexTextOptions.Default));
                if (count > 0)
                {
                    var reference = ElementRef.Of(body);
                    context.Report(
                        reference,
                        "Paragraphs with such spans: {count}.",
                        [new LintValue("count", count)],
                        [new ConvertLatexTextOperation { Target = reference.ToString() }]);
                }
            }
        }
    }
}

/// <summary>Tells LaTeX from the other texts that a picture has as its alternative text or name. Nearly every text is LaTeX to a parser, which reads words as products of variables.</summary>
internal static class EquationText
{
    // The names and descriptions of files are short; a longer text is a document.
    private const int MaxLength = 4_096;

    // From this length on, letters between spaces are a word and not a product of variables, as "mgh" is.
    private const int WordLength = 4;

    private static readonly (string Open, string Close)[] s_delimiters = [("$$", "$$"), ("$", "$"), (@"\[", @"\]"), (@"\(", @"\)")];

    /// <summary>Returns the LaTeX without its delimiters, or <see langword="null"/> for a text that is not clearly an equation.</summary>
    public static string? Find(string? text)
    {
        string latex = text?.Trim() ?? string.Empty;
        if (latex.Length is 0 or > MaxLength)
        {
            return null;
        }

        bool isDelimited = false;
        foreach ((string open, string close) in s_delimiters)
        {
            if (latex.Length > open.Length + close.Length && latex.StartsWith(open, StringComparison.Ordinal) && latex.EndsWith(close, StringComparison.Ordinal))
            {
                latex = latex[open.Length..^close.Length].Trim();
                isDelimited = true;
                break;
            }
        }

        return (isDelimited || HasMathMark(latex)) && !HasWords(latex) && Parses(latex) ? latex : null;
    }

    // A command or a superscript. A subscript alone is not enough: file names have underscores.
    private static bool HasMathMark(string text)
    {
        for (int i = 0; i + 1 < text.Length; i++)
        {
            if (text[i] == '^' || (text[i] == '\\' && char.IsAsciiLetter(text[i + 1])) || (text[i] == '_' && (text[i + 1] == '{' || text.Contains('=', StringComparison.Ordinal))))
            {
                return true;
            }
        }

        return false;
    }

    // Whether the text has words outside \text{...} and the like, as in "The curve of x^2".
    private static bool HasWords(string text)
    {
        bool wasShort = false;
        foreach (string part in WithoutTextArguments(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            string word = part.Trim('.', ',', ';', ':', '!', '?', '(', ')', '"', '\'');
            bool isWord = word.Length > 1 && word.All(char.IsLetter);
            if (isWord && (word.Length >= WordLength || wasShort))
            {
                return true;
            }

            wasShort = isWord;
        }

        return false;
    }

    private static string WithoutTextArguments(string text)
    {
        var rest = new StringBuilder(text.Length);
        int at = 0;
        while (at < text.Length)
        {
            int end = at + 1;
            if (text[at] == '\\')
            {
                while (end < text.Length && char.IsAsciiLetter(text[end]))
                {
                    end++;
                }

                ReadOnlySpan<char> name = text.AsSpan(at + 1, end - at - 1);
                if (end < text.Length && text[end] == '{'
                    && (name.StartsWith("text", StringComparison.Ordinal) || name.StartsWith("math", StringComparison.Ordinal) || name is "operatorname" or "mbox"))
                {
                    int depth = 0;
                    do
                    {
                        depth += text[end] == '{' ? 1 : text[end] == '}' ? -1 : 0;
                        end++;
                    }
                    while (end < text.Length && depth > 0);
                }
            }

            _ = rest.Append(text, at, text[at] == '\\' ? 1 : end - at);
            at = end;
        }

        return rest.ToString();
    }

    private static bool Parses(string latex)
    {
        try
        {
            return MathNodeCount.Of(MathConverter.ParseLatex(latex, display: true)) > 0;
        }
        catch (MathParseException)
        {
            return false;
        }
    }
}
