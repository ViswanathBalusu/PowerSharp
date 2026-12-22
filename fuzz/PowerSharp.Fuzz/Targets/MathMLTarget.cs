// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The MathML reader and importer, <see cref="MathMLImporter"/> (T19.10.01, FR-MTH-232): any text either gives an equation that can be
/// written as MathML and as LaTeX and read again, or a <see cref="MathParseException"/>.
/// </summary>
internal sealed class MathMLTarget : IFuzzTarget
{
    public string Name => "mathml";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "<math><mfrac><mi>a</mi><mn>2</mn></mfrac><mroot><mi>x</mi><mn>3</mn></mroot><msqrt><mi>y</mi></msqrt></math>",
        "<math display=\"block\"><munderover><mo>&sum;</mo><mi>i</mi><mi>n</mi></munderover><mrow><mo>(</mo><mi>i</mi><mo>)</mo></mrow></math>",
        "<math><mtable columnalign=\"left\"><mtr><mtd><mi>a</mi></mtd></mtr></mtable><mmultiscripts><mi>x</mi><mi>a</mi><none/><mprescripts/><mi>b</mi><mi>c</mi></mmultiscripts></math>",
        "<math><mover accent=\"true\"><mi>z</mi><mo>&rarr;</mo></mover><menclose notation=\"box\"><mphantom><mi>a</mi></mphantom></menclose><mfenced><mi>a</mi><mi>b</mi></mfenced></math>",
        "<math><semantics><mstyle mathvariant=\"bold\"><mi>v</mi></mstyle><annotation-xml><apply><plus/></apply></annotation-xml></semantics><mtext>a&nbsp;b</mtext></math>");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<math>", "</math>", "<mrow>", "</mrow>", "<mi>", "</mi>", "<mo>", "</mo>", "<mn>", "</mn>", "<msub>", "<msup>", "<msubsup>", "<munder>", "<mover>",
        "<munderover>", "<mfrac>", "<mtable>", "<mtr>", "<mtd>", "<mmultiscripts>", "<mprescripts/>", "<none/>", "<maligngroup/>", "<mpadded width=\"0\">",
        "<menclose notation=\"", "<mfenced separators=\"", "linethickness=\"0\"", "display=\"block\"", "&alpha;", "&ApplyFunction;", "\u2211", "\u2061",
        "<!DOCTYPE math [", "<![CDATA[", "]]>", "<!--", "-->", "/>",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        try
        {
            MathContent content = MathMLImporter.Import(TextInput.Decode(input), MathLimits.MaxMathMLLength, out _);
            string latex = MathConverter.ToLatex(content);
            string written = MathConverter.ToMathML(content);
            return new FuzzRunResult(latex.Length, TextInput.Ok, written);
        }
        catch (MathParseException error)
        {
            return new FuzzRunResult(0, TextInput.SyntaxErrorAt(error.Position));
        }
    }
}
