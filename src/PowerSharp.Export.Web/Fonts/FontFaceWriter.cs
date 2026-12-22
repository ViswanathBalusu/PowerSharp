// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Web.Html;
using PowerSharp.Graphics.Text;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Web.Fonts;

/// <summary>Writes <c>@font-face</c> rules and font files (T30.05.01, T30.05.02, FR-WEB-070, FR-WEB-071).</summary>
internal sealed class FontFaceWriter
{
    private const string EotMediaType = "application/vnd.ms-fontobject";

    // The highest Brotli quality takes seconds for a font of several megabytes and gains a few percent there.
    private const int LargeProgram = 1 << 20;
    private const int LargeProgramQuality = 5;

    private readonly HtmlExportSession _session;
    private readonly Dictionary<SvgFontFace, WebResource[]> _files = [];
    private readonly Dictionary<FontFaceIdentity, WebResource[]> _reserved = [];
    private readonly HashSet<WebResource> _linked = [];

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public FontFaceWriter(HtmlExportSession session)
    {
        _session = session;
    }

    /// <summary>Gets the rules of a page. In an export without files the fonts are data URLs, so every slide must have been written.</summary>
    /// <param name="faces">The faces.</param>
    /// <param name="pagePath">The path of the page.</param>
    /// <returns>The rules.</returns>
    public string GetRules(IReadOnlyList<SvgFontFace> faces, string pagePath)
    {
        var css = new StringBuilder();
        foreach ((string family, IReadOnlyList<(string Url, string Format)> sources) in GetSources(faces, pagePath))
        {
            _ = css.Append("@font-face{font-family:\"").Append(family).Append("\";src:");
            _ = css.AppendJoin(',', sources.Select(static source => "url(" + (source.Url.StartsWith("data:", StringComparison.Ordinal) ? source.Url : SvgFontFaces.CssString(source.Url, '"')) + ") format(\"" + source.Format + "\")"));
            _ = css.Append(";font-weight:normal;font-style:normal;font-display:block}\n");
        }

        return css.ToString();
    }

    /// <summary>Gets the families of a page, each with the addresses and formats that its rule lists.</summary>
    public IEnumerable<(string Family, IReadOnlyList<(string Url, string Format)> Sources)> GetSources(IReadOnlyList<SvgFontFace> faces, string pagePath)
    {
        foreach (SvgFontFace face in faces)
        {
            var sources = new List<(string Url, string Format)>();
            ReadOnlyMemory<byte> program = default;
            foreach (WebResource file in GetFiles(face))
            {
                HtmlResourceDecision decision = _session.Policy.Decide(file);
                string? url;
                if (decision.Kind == HtmlResourceDecisionKind.Ignore)
                {
                    continue;
                }

                if (decision.Url is null && (decision.Kind == HtmlResourceDecisionKind.Embed || !_session.Registry.CanLink))
                {
                    program = program.IsEmpty ? BuildProgram(face) : program;
                    byte[] data = Encode(program.Span, file.MediaType);
                    _session.Policy.RequireEmbeddable(file, data.Length);
                    url = "data:" + file.MediaType + ";base64," + Convert.ToBase64String(data);
                }
                else
                {
                    url = decision.Url ?? _session.Policy.GetFileUrl(file, pagePath);
                    if (decision.Url is null && url is not null)
                    {
                        _ = _linked.Add(file);
                    }
                }

                if (url is not null)
                {
                    _session.Csp.AllowUrl(CspDirective.Font, url);
                    sources.Add((url, GetFormat(file.MediaType)));
                }
            }

            if (sources.Count > 0)
            {
                yield return (face.Family, sources);
            }
        }
    }

    /// <summary>Writes the files that the rules refer to.</summary>
    public void WriteFiles(CancellationToken ct)
    {
        foreach ((SvgFontFace face, WebResource[] files) in _files)
        {
            ct.ThrowIfCancellationRequested();
            WebResource[] linked = Array.FindAll(files, _linked.Contains);
            if (linked.Length == 0)
            {
                continue;
            }

            ReadOnlyMemory<byte> program = BuildProgram(face);
            foreach (WebResource file in linked)
            {
                _session.Registry.Complete(file, Encode(program.Span, file.MediaType));
                _ = _session.Registry.EnsureWritten(file, ct);
            }
        }
    }

    /// <summary>Tells whether the resource policy leaves out every file of a face.</summary>
    public bool IsIgnored(FontFace face)
    {
        if (!_session.Policy.HasPolicy)
        {
            return false;
        }

        WebResource[] files = Reserve(face);
        _reserved[((IFontFaceRef)face).Identity] = files;
        return Array.TrueForAll(files, file => _session.Policy.Decide(file).Kind == HtmlResourceDecisionKind.Ignore);
    }

    private WebResource[] Reserve(FontFace face)
    {
        return Array.ConvertAll(GetMediaTypes(face), type => _session.Registry.Reserve(WebResourceKind.Font, type, face.FullName));
    }

    private WebResource[] GetFiles(SvgFontFace face)
    {
        if (!_files.TryGetValue(face, out WebResource[]? files))
        {
            // The files grow until the last slide, so their addresses come before their content.
            files = _reserved.Remove(((IFontFaceRef)face.Face).Identity, out WebResource[]? reserved) ? reserved : Reserve(face.Face);
            _files.Add(face, files);
        }

        return files;
    }

    private string[] GetMediaTypes(FontFace face)
    {
        return _session.Options.Fonts.Embedding switch
        {
            HtmlFontEmbedding.Woff => [SvgFontEmbedder.WoffMediaType],

            // The browsers that read this format read TrueType outlines only.
            HtmlFontEmbedding.Eot when face.OutlineFormat == FontOutlineFormat.TrueType => [EotMediaType, SvgFontEmbedder.Woff2MediaType],
            _ => [SvgFontEmbedder.Woff2MediaType],
        };
    }

    private static string GetFormat(string mediaType)
    {
        return mediaType switch
        {
            SvgFontEmbedder.WoffMediaType => "woff",
            EotMediaType => "embedded-opentype",
            _ => "woff2",
        };
    }

    private byte[] Encode(ReadOnlySpan<byte> program, string mediaType)
    {
        return mediaType switch
        {
            SvgFontEmbedder.WoffMediaType => WoffCodec.Encode(program),
            EotMediaType => EotCodec.Encode(program, new EotEncodeOptions { IsSubset = _session.Options.Fonts.Subset }),
            _ => Woff2Codec.Encode(program, program.Length > LargeProgram ? new Woff2EncodeOptions { Quality = LargeProgramQuality } : null),
        };
    }

    private ReadOnlyMemory<byte> BuildProgram(SvgFontFace font)
    {
        bool subset = _session.Options.Fonts.Subset;
        bool layout = !subset || font.NeedsLayout;
        var request = new SubsetRequest(
            subset ? font.CodePoints : GetAllCharacters(font.Face),
            LayoutClosure: layout,
            KeepLayoutTables: layout,
            Names: _session.Options.Fonts.Embedding == HtmlFontEmbedding.Eot || !subset ? SubsetNameTable.Keep : SubsetNameTable.Minimal);

        // The same permissions as when the SVG text was planned, so the answer is never "do not embed".
        FontSubset result = EmbeddingPolicy.Embed(font.Face, request, EmbeddingTarget.Svg, _session.Reporter)
            ?? throw new InvalidOperationException("The license of the font does not allow embedding, so no text is written with it.");
        return result.FontProgram;
    }

    private static SortedSet<int> GetAllCharacters(FontFace face)
    {
        var characters = new SortedSet<int>();
        for (int value = 0; value <= 0x10FFFF; value++)
        {
            if (value is not (>= 0xD800 and <= 0xDFFF) && face.TryGetGlyph(value, out ushort glyph) && glyph != 0)
            {
                _ = characters.Add(value);
            }
        }

        return characters;
    }
}
