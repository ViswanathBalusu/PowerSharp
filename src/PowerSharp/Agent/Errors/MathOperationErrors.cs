// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Equations;

/// <summary>The error codes of the math operations (spec 19 section 12.3, FR-MTH-406) and their reports: each says what to do next.</summary>
internal static class MathOperationErrors
{
    public const string LatexSyntaxCode = "PSA1901";

    public const string LatexUnsupportedCode = "PSA1902";

    public const string MathMLCode = "PSA1903";

    public const string OmmlCode = "PSA1904";

    public const string NotMathCode = "PSA1905";

    public const string LimitCode = "PSA1906";

    public const string NoMathAllowedCode = "PSA1907";

    // The refs that an error lists.
    private const int MaxListed = 20;

    public static IReadOnlyList<string> Codes { get; } = [LatexSyntaxCode, LatexUnsupportedCode, MathMLCode, OmmlCode, NotMathCode, LimitCode, NoMathAllowedCode];

    /// <summary>Reports what a parser refused; the exception has the code, the place and what was expected there.</summary>
    public static void Parse(ValidationContext context, string pointer, MathParseException exception)
    {
        string code = exception.Code.ToString();
        string place = TextOperationErrors.Say($"at offset {exception.Position}");
        string hint = code switch
        {
            LimitCode => LimitHint(),
            LatexUnsupportedCode when exception.Suggestions.Count > 0 => "Use " + string.Join(" or ", exception.Suggestions) + " instead of " + exception.Found + " " + place + ".",
            LatexUnsupportedCode => "Write the formula " + place + " with supported commands: macro definitions are not read, and \\text{...} holds plain words.",
            _ when exception.Expected is { } expected => "Write " + expected + " " + place + ", where " + exception.Found + " stands.",
            _ => "Correct the formula " + place + ", where " + exception.Found + " stands.",
        };
        string[]? wanted = exception.Suggestions.Count > 0 ? [.. exception.Suggestions] : exception.Expected is { } one ? [one] : null;
        context.Report(code, pointer, PsaCodes.Format(code, exception.Message), null, wanted, exception.Found, hint);
    }

    public static void Omml(ValidationContext context, string pointer, string detail, string? expected)
    {
        context.Report(
            OmmlCode, pointer, PsaCodes.Format(OmmlCode, detail), null, [expected ?? "one m:oMath or m:oMathPara element of ECMA-376-1 section 22.1"], null,
            "Correct the first schema error: " + detail + " Or give the formula as latex, which needs no XML.");
    }

    public static void Limit(ValidationContext context, string pointer, string detail)
    {
        context.Report(LimitCode, pointer, PsaCodes.Format(LimitCode, detail), null, null, null, LimitHint());
    }

    /// <summary>Reports a target that is no equation, with the refs of the equations of its paragraph or text.</summary>
    public static void NotMath(ValidationContext context, string pointer, object node, string wanted)
    {
        string? reference = ElementRef.TryOf(node, out ElementRef? found) ? found.ToString() : null;
        IEnumerable<Paragraph> near = node switch
        {
            Paragraph paragraph => [paragraph],
            InlineItem { Parent: Paragraph owner } => [owner],
            TextBody body => body.Paragraphs,
            ITextBodyOwner { TextBody: { } text } => text.Paragraphs,
            _ => [],
        };
        string[] refs = [.. near.SelectMany(static paragraph => paragraph.Items).OfType<MathItem>().Take(MaxListed).Select(static item => ElementRef.Of(item).ToString())];
        context.Report(
            NotMathCode,
            pointer,
            PsaCodes.Format(NotMathCode, null),
            reference,
            refs.Length > 0 ? refs : [wanted],
            node.GetType().Name,
            refs.Length > 0
                ? "Use " + string.Join(" or ", refs) + "."
                : "There is no equation at the target. The math array of a paragraph in the deck view has the refs, such as slide:257/shape:4/text/para:0/math:0; insertMath adds an equation.");
    }

    public static void NoMathAllowed(ValidationContext context, string pointer, string? target, string kind)
    {
        context.Report(
            NoMathAllowedCode, pointer, PsaCodes.Format(NoMathAllowedCode, null), target, ["the text of a shape, a text box, a table cell or the notes"], kind,
            "Insert the equation into the text of a shape or a table cell; add a text box with addShape when there is none, or write the formula as plain text here.");
    }

    private static string LimitHint()
    {
        return TextOperationErrors.Say(
            $"Split the equation: it may have {MathLimits.MaxNestingDepth} levels of nesting (MathMaxNestingDepth), {MathLimits.MaxNodesPerItem} nodes (MathMaxNodesPerItem) and {MathLimits.MaxLatexLength} characters of LaTeX (MathMaxLatexLength).");
    }
}
