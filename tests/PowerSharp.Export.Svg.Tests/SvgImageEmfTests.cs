// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Svg.Tests.Emf;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Svg;
using PowerSharp.Pictures;
using PowerSharp.Text;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>SVG pictures as EMF files (T14.20.05, FR-IMG-572): ten pictures of the team, read back by both record sets.</summary>
[TestClass]
public sealed class SvgImageEmfTests
{
    private const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" ";

    /// <summary>The pictures by name.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Pictures = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["house"] = Open + """
            width="96" height="96" viewBox="0 0 24 24"><path fill="#1f5fa8" d="M12 3 2 12h3v8h5v-6h4v6h5v-8h3z"/><rect x="16" y="4.5" width="2" height="4" fill="#c0392b"/></svg>
            """,
        ["gear"] = Open + """
            width="96" height="96" viewBox="0 0 100 100"><g fill="#455a64"><g id="t"><rect x="43" y="5" width="14" height="90" rx="3"/><rect x="5" y="43" width="90" height="14" rx="3"/></g>
            <use xlink:href="#t" transform="rotate(45 50 50)"/><circle cx="50" cy="50" r="33"/></g><circle cx="50" cy="50" r="14" fill="#fff"/></svg>
            """,
        ["ring"] = Open + """
            width="120" height="80"><path fill="#7b1fa2" fill-rule="nonzero" d="M10 10h60v60h-60z M25 25v30h30v-30z M50 20h55v40h-55z"/></svg>
            """,
        ["chart"] = Open + """
            width="200" height="120"><g stroke="#90a4ae" stroke-width="1"><path d="M20 10V100H190" fill="none"/><path d="M20 70H190M20 40H190" stroke-dasharray="4 3"/></g>
            <g fill="#1e88e5"><rect x="35" y="60" width="24" height="40"/><rect x="75" y="35" width="24" height="65"/><rect x="115" y="48" width="24" height="52"/><rect x="155" y="20" width="24" height="80"/></g>
            <polyline points="47,50 87,28 127,40 167,12" fill="none" stroke="#e53935" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"/></svg>
            """,
        ["sunset"] = Open + """
            width="160" height="100"><defs><linearGradient id="s" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#1a237e"/><stop offset=".6" stop-color="#ff7043"/><stop offset="1" stop-color="#ffe082"/></linearGradient>
            <radialGradient id="r"><stop offset="0" stop-color="#fffde7"/><stop offset="1" stop-color="#ffb300"/></radialGradient></defs>
            <rect width="160" height="100" fill="url(#s)"/><circle cx="80" cy="62" r="18" fill="url(#r)"/><path d="M0 80Q40 60 80 80T160 78V100H0z" fill="#263238"/></svg>
            """,
        ["overlap"] = Open + """
            width="140" height="90"><rect y="35" width="140" height="20" fill="#cfd8dc"/><g opacity=".5"><circle cx="50" cy="45" r="35" fill="#e53935"/><circle cx="90" cy="45" r="35" fill="#1e88e5"/></g></svg>
            """,
        ["badge"] = Open + """
            width="180" height="60"><rect x="2" y="2" width="176" height="56" rx="28" fill="#00695c" stroke="#80cbc4" stroke-width="3"/>
            <text x="90" y="37" text-anchor="middle" font-family="Arial" font-size="20" fill="#fff">Save <tspan font-weight="bold" fill="#ffeb3b">40%</tspan> today</text></svg>
            """,
        ["arrow"] = Open + """
            width="120" height="60"><defs><marker id="m" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="5" markerHeight="5" orient="auto"><path d="M0 0 10 5 0 10z" fill="#37474f"/></marker></defs>
            <path d="M10 45C40 -5 70 65 108 15" fill="none" stroke="#37474f" stroke-width="4" marker-end="url(#m)"/></svg>
            """,
        ["clipped"] = Open + """
            width="100" height="100"><clipPath id="c"><circle cx="50" cy="50" r="40"/></clipPath><g clip-path="url(#c)"><rect width="100" height="100" fill="#ffb74d"/>
            <path d="M0 100 100 0V30L30 100zM0 55 55 0H25L0 25z" fill="#5d4037"/></g><circle cx="50" cy="50" r="40" fill="none" stroke="#3e2723" stroke-width="4"/></svg>
            """,
        ["label"] = Open + """
            width="200" height="80"><g font-family="Georgia" fill="#263238"><text x="10" y="28" font-size="22">Quarterly review</text><text x="10" y="52" font-size="13" font-style="italic" fill="#607d8b">Numbers, plans, people</text>
            <text x="190" y="72" font-size="11" text-anchor="end" text-decoration="underline">page 3</text></g></svg>
            """,
    };

    public static IEnumerable<object[]> Names => Pictures.Keys.Select(static k => new object[] { k });

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void WriteAsEmf_LooksLikeThePicture(string name)
    {
        var image = SvgImage.FromText(Pictures[name]);
        using var output = new MemoryStream();
        EmfExportResult result = image.WriteAsEmf(output);
        VectorImage expected = SvgDocument.Load(Encoding.UTF8.GetBytes(Pictures[name]), new SvgLoadOptions()).Interpret(new SvgInterpretOptions { Fonts = PowerSharpTextDefaults.FontProvider });
        var file = new EmfFile(output.ToArray());
        double plus = EmfScene.Compare(expected.Content, file.Bytes, gdi: false, null, name: "svg-" + name);
        double gdi = EmfScene.Compare(expected.Content, file.Bytes, gdi: true, null, name: "svg-" + name);
        TestContext.WriteLine(FormattableString.Invariant($"{name}: EMF+ {plus:F4}, GDI {gdi:F4}, {file.Bytes.Length} bytes, {result.RasterIslands} islands."));
        Assert.IsGreaterThanOrEqualTo(0.97, plus);
        Assert.IsGreaterThanOrEqualTo(0.95, gdi);
    }

    [TestMethod]
    public void WriteAsEmf_HasTheSizeOfThePicture()
    {
        using var output = new MemoryStream();
        _ = SvgImage.FromText(Pictures["chart"]).WriteAsEmf(output);

        // 200 x 120 pixels of 1/96 inch in 0.01 mm.
        EmfFileRecord header = new EmfFile(output.ToArray()).Records[0];
        Assert.AreEqual(5292, header.I32(24));
        Assert.AreEqual(3175, header.I32(28));
    }

    [TestMethod]
    public void WriteAsEmf_ChecksItsArguments()
    {
        var image = SvgImage.FromText(Pictures["ring"]);
        using var output = new MemoryStream();
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgImageEmfExtensions.WriteAsEmf(null!, output));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => image.WriteAsEmf(null!));
        _ = Assert.Throws<ArgumentException>(() => image.WriteAsEmf(output, new EmfExportOptions { JpegQuality = 0 }));
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => image.WriteAsEmf(output, ct: new CancellationToken(true)));
        Assert.AreEqual(0L, output.Length);
    }
}
