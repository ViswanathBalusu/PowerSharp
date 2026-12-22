// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The UnicodeMath reader, <see cref="UnicodeMathReader"/> (T19.10.04): any text either gives an equation that can be written as
/// UnicodeMath and as LaTeX, or a <see cref="MathParseException"/>.
/// </summary>
internal sealed class UnicodeMathTarget : IFuzzTarget
{
    public string Name => "unicodemath";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "a/(b+c)=\u221A(n&x^2_1)", "\u2211_(k=0)^n\u2592\u3016a_k b\u3017", "(\u25A0(1&0@0&1))\u2588(a&=b@c&&d&=e)",
        "sin\u2061x+lim\u252C(n\u2192\u221E)\u2061a_n", "|x|\u251C]a\u2524[\u00AF(x)\u25AD(5&y)\u27E1(3&z)\u23DE(a+b)\u2534k", "(_c^b)a \"text\" x\u0302\u2032");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "(", ")", "|", "\u2016", "/", "_", "^", "&", "@", "\"", "\\", "\u2592", "\u2061", "\u252C", "\u2534", "\u251C", "\u2524", "\u2502",
        "\u2551", "\u25A0(", "\u2588(", "\u221A", "\u25A1", "\u25AD(", "\u00AF", "\u3016", "\u3017", "\u2211", "\u222B", "\u23DE", "\u2032", "\u0302",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        try
        {
            MathContent content = UnicodeMathReader.Read(TextInput.Decode(input), display: false);
            string latex = MathConverter.ToLatex(content);
            return new FuzzRunResult(latex.Length, TextInput.Ok, MathConverter.ToUnicodeMath(content));
        }
        catch (MathParseException error)
        {
            return new FuzzRunResult(0, TextInput.SyntaxErrorAt(error.Position));
        }
    }
}
