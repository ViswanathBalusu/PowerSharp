// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The SVG loader and interpreter (spec 14 TR-IMG-017, FR-IMG-703, T14.27.02) with the XML mutator, under the limits of the <c>Untrusted</c>
/// preset: any bytes give a drawing or a PowerSharp exception. The seeds nest elements, chain and cycle <c>use</c> references and put an SVG
/// inside an SVG, so the depth and expansion limits are exercised.
/// </summary>
internal sealed class SvgTarget : IFuzzTarget
{
    private const string Ns = "xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink'";

    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "svg";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<svg", "<g>", "</g>", "<use href='#a'/>", "<symbol id='a'>", "<defs>", "<pattern id='p'>", "<mask id='m'>", "<clipPath id='c'>", "<marker id='k'>",
        "<linearGradient id='l'>", "<radialGradient>", "<stop offset='0'/>", "<filter id='f'>", "<feGaussianBlur stdDeviation='9'/>", "<text>", "<textPath href='#a'>",
        "<image href='data:image/svg+xml,'/>", "url(#a)", "href='#a'", "transform='scale(1e9)'", "viewBox='0 0 0 0'", "width='100%'", "<style>", "*{fill:url(#p)}",
        "<!DOCTYPE svg [<!ENTITY e \"&e;\">]>", "&e;", "<switch>", "A1 1 0 0 1 9 9", "1e308",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var sink = new CollectingDiagnosticsSink();
        var limits = ImageLimits.From(scope.Limits);
        var document = SvgDocument.Load(input, new SvgLoadOptions { Limits = limits, Diagnostics = sink }, scope.Cancellation);
        VectorImage image = document.Interpret(new SvgInterpretOptions { Limits = limits, Diagnostics = sink }, scope.Cancellation);
        string text = DisplayListTextWriter.ToText(image.Content);
        string digest = string.Create(
            CultureInfo.InvariantCulture, $"{image.Size.Width:R}x{image.Size.Height:R} {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))}");
        string[] codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()).Distinct().Order(StringComparer.Ordinal)];
        return new FuzzRunResult(image.Content.Commands.Length, codes.Length == 0 ? TextInput.Ok : string.Join(" ", codes), digest);
    }

    private static ReadOnlyMemory<byte>[] CreateSeeds()
    {
        var chain = new StringBuilder($"<svg {Ns} width='20' height='20'><defs><rect id='u0' width='1' height='1'/>");
        for (int i = 1; i <= 16; i++)
        {
            _ = chain.Append(CultureInfo.InvariantCulture, $"<g id='u{i}'><use href='#u{i - 1}'/><use href='#u{i - 1}' x='1'/></g>");
        }

        _ = chain.Append("</defs><use href='#u16'/></svg>");
        string deep = $"<svg {Ns} width='20' height='20'>" + string.Concat(Enumerable.Repeat("<g transform='translate(1)'>", 80))
            + "<rect width='2' height='2'/>" + string.Concat(Enumerable.Repeat("</g>", 80)) + "</svg>";
        string inner = $"<svg {Ns} width='4' height='4'><rect width='4' height='4' fill='red'/></svg>";
        string[] documents =
        [
            $"<svg {Ns} viewBox='0 0 100 100'><defs><linearGradient id='g'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient>"
                + "<pattern id='p' width='9' height='9' patternUnits='userSpaceOnUse'><circle r='4' fill='url(#g)'/></pattern><clipPath id='c'><rect width='80' height='80'/></clipPath>"
                + "<mask id='m'><rect width='90' height='90' fill='white'/></mask><marker id='k' markerWidth='4' markerHeight='4'><path d='M0 0L4 2L0 4z'/></marker></defs>"
                + "<style>.a{fill:url(#p);stroke:green;stroke-dasharray:4 2}</style><g clip-path='url(#c)' mask='url(#m)' opacity='0.5'>"
                + "<path class='a' d='M10 10C20 0 40 0 50 10S80 30 60 60A20 10 30 1 1 10 40Z' marker-end='url(#k)' marker-mid='url(#k)'/>"
                + "<text x='5' y='90' font-size='10'>Ab <tspan dx='2' fill='url(#g)'>cd</tspan></text></g></svg>",
            chain.ToString(),
            deep,
            $"<svg {Ns} width='20' height='20'><g id='a'><use href='#b'/></g><g id='b'><use href='#a'/></g><pattern id='p' href='#p'/><rect width='5' height='5' fill='url(#p)'/></svg>",
            $"<svg {Ns} width='20' height='20'><image width='20' height='20' href='data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(inner))}'/>"
                + "<filter id='f'><feGaussianBlur stdDeviation='2'/></filter><circle cx='9' cy='9' r='5' filter='url(#f)'/></svg>",
        ];
        return [.. documents.Select(static document => (ReadOnlyMemory<byte>)Encoding.UTF8.GetBytes(document))];
    }
}
