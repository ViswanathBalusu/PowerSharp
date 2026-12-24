// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The LaTeX reader, <see cref="LatexParser"/> and the mapper behind it, and the LaTeX writer (T19.22.03, FR-MTH-231, FR-MTH-233): any text either gives an equation that can be written and read again, or a
/// <see cref="MathParseException"/>, and the work grows with the length of the text.
/// </summary>
/// <remarks>
/// The growth is measured in allocated bytes, which do not depend on the load of the machine: the text many times in a row may take that many times the bytes, with a margin. Work that allocates nothing shows in the
/// time of the long text, which has up to 64 KB: it is a finding when none of three runs stays below fifty times the 20 ms of NFR-MTH-001.
/// </remarks>
internal sealed class LatexTarget : IFuzzTarget
{
    private const int Repeats = 16;
    private const int Margin = 2;

    private const int Runs = 3;

    private static readonly TimeSpan s_longest = TimeSpan.FromSeconds(1);

    // Buffers that are there once and lists that double say nothing about growth.
    private const long FixedBytes = 256 * 1024;

    public string Name => "latex";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        @"\frac{a+b}{\sqrt[3]{c}}\cdot\left(x_{1}^{2}\middle|y\right]", @"\sum\limits_{k=0}^n\binom{n}{k}a^kb^{n-k}\quad\int_0^\infty e^{-st}\,dt",
        @"\begin{pmatrix}1&0\\0&1\end{pmatrix}\begin{cases}x&x>0\\-x&\text{otherwise}\end{cases}", @"\begin{aligned}a&=b+c\\&=d\end{aligned}",
        @"\hat{x}\vec{ab}\overbrace{a+b}^{n}\underset{k}{\operatorname*{arg\,max}}\lim_{n\to\infty}a_n", @"\mathbf{v}\mathbb{R}\mathcal{L}\textbf{bold} \textit{it}\color{red}{x}\textcolor[HTML]{00FF00}{y}",
        @"\prescript{a}{b}{X}\boxed{E=mc^2}\phantom{x}\cancel{y}\xrightarrow[u]{v}\not=\alpha'' % end");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "{", "}", "[", "]", "_", "^", "&", @"\\", "'", "%", "~", "$", "$$", @"\(", @"\)", @"\frac", @"\sqrt[", @"\binom", @"\genfrac", @"\left", @"\middle", @"\right", @"\left.", @"\right.", @"\sum", @"\int",
        @"\limits", @"\nolimits", @"\begin{matrix}", @"\end{matrix}", @"\begin{array}{c|c}", @"\end{array}", @"\begin{align*}", @"\end{align*}", @"\hline", @"\text{", @"\textbf{", @"\textit{", @"\mathbf{",
        @"\mathrm{", @"\hat", @"\overline", @"\underbrace", @"\overset", @"\operatorname*{", @"\lim", @"\not", @"\color{", @"\textcolor[rgb]{", @"\displaystyle", @"\def", @"\newcommand", @"\let", @"\,", @"\quad",
        @"\over", @"\choose", @"\prescript", @"\smash[b]", @"\char", "\u2211", "\u03B1", "\U0001D400",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string text = TextInput.Decode(input);
        CheckGrowth(text);
        MathContent content;
        try
        {
            content = Read(text);
        }
        catch (MathParseException error)
        {
            return new FuzzRunResult(0, TextInput.SyntaxErrorAt(error.Position));
        }

        string latex = MathConverter.ToLatex(content);
        try
        {
            _ = Read(latex);
        }
        catch (MathParseException error) when (error.Code != LatexErrorCodes.Limit)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The LaTeX that the writer made cannot be read: {error.Code}."), error);
        }
        catch (MathParseException)
        {
            // The equation is longer or has more groups in the form that the writer gives it.
        }

        return new FuzzRunResult(latex.Length, TextInput.Ok, latex);
    }

    private static MathContent Read(string text)
    {
        return MathConverter.ParseLatex(text, display: true, new LatexReadOptions { AllowUnknownCommandsAsText = true });
    }

    private static void CheckGrowth(string text)
    {
        int repeats = Math.Min(Repeats, MathLimits.MaxLatexLength / Math.Max(text.Length, 1));
        if (text.Length == 0 || repeats < Repeats)
        {
            return;
        }

        string repeated = string.Concat(Enumerable.Repeat(text, repeats));
        long once = Measure(text).Bytes;
        (long many, TimeSpan time) = Measure(repeated);
        for (int run = 1; run < Runs && time > s_longest; run++)
        {
            time = Measure(repeated).Time;
        }

        if (time > s_longest)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The parser takes more than {s_longest.TotalMilliseconds} ms for {repeated.Length} characters."));
        }

        if (many > (once * repeats * Margin) + FixedBytes)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The parser allocates more than its input grows: {once} bytes for the text and {many} for {repeats} times the text."));
        }
    }

    private static (long Bytes, TimeSpan Time) Measure(string text)
    {
        long start = Stopwatch.GetTimestamp();
        long before = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            _ = LatexStructureMapper.Map(LatexParser.Parse(text, true), text);
        }
        catch (MathParseException)
        {
            // How far the parser came counts all the same.
        }

        return (GC.GetAllocatedBytesForCurrentThread() - before, Stopwatch.GetElapsedTime(start));
    }
}
