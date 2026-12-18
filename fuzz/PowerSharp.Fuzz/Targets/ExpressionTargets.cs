// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Animation.Formulas;
using PowerSharp.Binding.Expressions;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Fuzz.Targets;

/// <summary>Element refs of the agent interface (spec 38 section 4.1): <see cref="RefParser"/>.</summary>
internal sealed class ElementRefTarget : IFuzzTarget
{
    public string Name => "element-ref";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "deck",
        "notesMaster",
        "slide:257/shape:4",
        "slide:257/shape:4/text@10..25",
        "slide:257/shape:6/node:{5A2E7C1B-03F4}",
        "slide:257/comment:3",
        "theme:Office/color:accent1");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "deck", "slide:", "layout:", "master:", "notes:", "notesMaster", "handoutMaster", "section:", "image:", "theme:", "/", ":", "@", "..",
        "shape:", "text", "node:", "comment:", "table", "cell:", "row:", "col:", "point:", "series:", "{", "}", "[", "]", "=", "\"", "0", "1", "257",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        string text = TextInput.Decode(input);
        return RefParser.TryParse(text, text, out ElementRef? result, out RefSyntaxError? error)
            ? new FuzzRunResult(result.Steps.Count, TextInput.Ok, result.ToString())
            : new FuzzRunResult(0, TextInput.SyntaxErrorAt(error.Position));
    }
}

/// <summary>Animation formulas of <c>p:anim</c> (spec 20): <see cref="FormulaParser"/>.</summary>
internal sealed class AnimationFormulaTarget : IFuzzTarget
{
    public string Name => "animation-formula";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "#ppt_x+(cos(-2*pi*(1-$))*-#ppt_w*0.5)",
        " 1\t+\r\n2 *   3 ",
        "max(1,2,3,4)",
        "min(1)",
        "#pi",
        "rand(5)^2/-3",
        "-$*1e3");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "#ppt_x", "#ppt_y", "#ppt_w", "#ppt_h", "#pi", "#e", "$", "+", "-", "*", "/", "^", "%", "(", ")", ",", "abs(", "acos(", "asin(", "atan(",
        "ceil(", "cos(", "cosh(", "deg(", "exp(", "floor(", "ln(", "max(", "min(", "rad(", "rand(", "sin(", "sinh(", "sqrt(", "tan(", "tanh(",
        "pi", "e", ".", "e+", "E-",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        string text = TextInput.Decode(input);
        if (FormulaParser.TryParse(text, AnimationFormula.DefaultMaxDepth, out FormulaNode? root, out bool hasUnknownName, out FormulaParseError error))
        {
            return new FuzzRunResult(1, hasUnknownName ? "unknown-name" : TextInput.Ok, root.ToString());
        }

        return new FuzzRunResult(0, error.IsLimitExceeded ? TextInput.LimitExceeded : TextInput.SyntaxErrorAt(error.Position));
    }
}

/// <summary>Motion paths of animation behaviours (spec 20): <see cref="MotionPathParser"/>.</summary>
internal sealed class MotionPathTarget : IFuzzTarget
{
    public string Name => "motion-path";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "M0 0   L 0.2500 0 E",
        "M 0 0 l 0.25 0 E",
        "M 0 0 L 0.25 0.1 E",
        "M 0 0 C 0.1 0.2 0.3 0.4 0.5 0.6 Z",
        "m -0.5 -0.5 c 1e-3 2 3 4 5 6 z e");

    public IReadOnlyList<string> Dictionary { get; } = ["M", "m", "L", "l", "C", "c", "Z", "z", "E", "e", " ", ",", "-", ".", "0", "1", "1e5", "-0.25"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        string text = TextInput.Decode(input);
        if (MotionPathParser.TryParse(text, MotionPath.DefaultMaxPoints, out MotionPath? path, out MotionPathParseError error))
        {
            return new FuzzRunResult(path.PointCount, TextInput.Ok, path.ToCanonicalString());
        }

        return new FuzzRunResult(0, error.IsLimitExceeded ? TextInput.LimitExceeded : TextInput.SyntaxErrorAt(error.Position));
    }
}

/// <summary>
/// Data-binding templates (spec 40): <see cref="BindingParser"/>. A malformed template is a <c>BindingSyntaxException</c> and too deep a
/// nesting a <c>ResourceLimitExceededException</c>, both <c>PowerSharpException</c>s that the oracle accepts.
/// </summary>
internal sealed class BindingTemplateTarget : IFuzzTarget
{
    public string Name => "binding-template";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "{{a | upper | truncate(2)}}",
        "{{a}}",
        "Hello, world! } { }} single { brace",
        "{{#each items}}{{name}}{{else}}none{{/each}}",
        "{{#if a.b[0]}}yes{{else}}no{{/if}}");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "{{", "}}", "{{#each ", "{{#if ", "{{else}}", "{{/each}}", "{{/if}}", "|", "(", ")", ",", ".", "[", "]", "\"", "'", "upper", "lower",
        "truncate(", "format(", "this", "@index", "a", "0", "-1",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse(TextInput.Decode(input));
        return new FuzzRunResult(nodes.Count, TextInput.Ok, BindingParser.Format(nodes));
    }
}

/// <summary>Number format codes of chart and table data (spec 16): <see cref="NumberFormatParser"/>, which never throws.</summary>
internal sealed class NumberFormatTarget : IFuzzTarget
{
    public string Name => "number-format";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "General",
        "#,##0.00;[Red]-#,##0.00;\"zero\";@",
        "0.0%",
        "yyyy-mm-dd hh:mm:ss.000 AM/PM",
        "[$-409]d mmmm yyyy;@",
        "# ?/?",
        "0.00E+00",
        "[h]:mm:ss",
        "_(* #,##0_);_(* (#,##0);_(* \"-\"??_);_(@_)");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "General", "0", "#", "?", ".", ",", "%", "E+", "E-", "e+", "/", ";", "@", "\"", "\\", "_", "*", "[", "]", "[Red]", "[Color10]", "[<0]",
        "[>=100]", "[$-409]", "[$\u20AC-2]", "[h]", "[mm]", "[ss]", "y", "yyyy", "m", "mmmm", "d", "dddd", "h", "hh", "s", ".000", "AM/PM", "A/P",
        "b", "e", "g", "B2",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        NumberFormatCode code = NumberFormatParser.Parse(TextInput.Decode(input));
        string outcome = code.Errors.Count > 0 ? TextInput.SyntaxError
            : code.IsGeneral ? "general"
            : code.IsDateTime ? "date-time"
            : code.IsText ? "text"
            : code.IsPercent ? "percent"
            : TextInput.Ok;
        return new FuzzRunResult(code.Sections.Count, outcome, string.Join('\u0001', code.Errors) + "\u0002" + code.ToString());
    }
}

/// <summary>Shape guide formulas (ECMA-376 Part 1, 20.1.9.11): the public <see cref="GuideFormula.TryParse"/>.</summary>
internal sealed class GuideFormulaTarget : IFuzzTarget
{
    public string Name => "guide-formula";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "*/ -5400000 3cd4 +7",
        "val -1",
        "val 1099511627776",
        "+- w h adj1",
        "?: x1 x2 x3",
        "pin 0 adj 50000",
        "at2 w h");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "*/", "+-", "+/", "?:", "abs", "at2", "cat2", "cos", "max", "min", "mod", "pin", "sat2", "sin", "sqrt", "tan", "val", " ", "w", "h",
        "wd2", "hd2", "ss", "ls", "l", "t", "r", "b", "cd4", "3cd4", "adj", "adj1", "-", "+",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return GuideFormula.TryParse(TextInput.Decode(input), out GuideFormula? formula)
            ? new FuzzRunResult(formula.OperandCount, TextInput.Ok, formula.ToString())
            : new FuzzRunResult(0, TextInput.SyntaxError);
    }
}
