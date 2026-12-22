// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.RichText;

/// <summary>
/// The fill, outline, effects and underline formatting that run properties declare. <see cref="RunProperties"/> keeps them as preserved XML until T11.28.01 gives them typed members; this class is the one place
/// that reads them, so that task replaces <see cref="Of"/> only.
/// </summary>
/// <remarks>
/// A relationship of the part means nothing here, so a picture fill, and effects that name a picture, count as not declared. So do an explicit line and fill of the underline, which have no typed form yet. The same holds for damaged XML.
/// </remarks>
internal sealed record DeclaredRunFormat(Fill? Fill, LineProperties? Outline, EffectProperties? Effects, UnderlineLine? UnderlineLine, UnderlineFill? UnderlineFill)
{
    private const string SourceName = "text formatting";
    private static readonly DeclaredRunFormat s_none = new(null, null, null, null, null);
    private static readonly EffectiveGroup<RunProperties, DeclaredRunFormat> s_group = new("DeclaredRunFormat", Compute);

    /// <summary>Gets what a set of run properties declares.</summary>
    internal static DeclaredRunFormat Of(RunProperties properties)
    {
        return properties.PreservedOrNull is { Count: > 0 } ? s_group.Get(properties) : s_none;
    }

    private static DeclaredRunFormat Compute(RunProperties properties)
    {
        DeclaredRunFormat result = s_none;
        if (properties.PreservedOrNull is not { } preserved)
        {
            return result;
        }

        for (int i = 0; i < preserved.Count; i++)
        {
            PreservedPayload payload = preserved[i];
            if (payload.Kind != PreservedKind.Element || payload.Text is not { } text || !string.Equals(payload.NamespaceUri, PptxNames.DrawingMl, StringComparison.Ordinal))
            {
                continue;
            }

            result = payload.LocalName switch
            {
                "uLnTx" => result with { UnderlineLine = TextDefaults.UnderlineLine },
                "uFillTx" => result with { UnderlineFill = TextDefaults.UnderlineFill },
                "ln" or "noFill" or "solidFill" or "gradFill" or "blipFill" or "pattFill" or "grpFill" or "effectLst" or "effectDag" => Read(payload, text, result),
                _ => result,
            };
        }

        return result;
    }

    private static DeclaredRunFormat Read(PreservedPayload payload, string text, DeclaredRunFormat known)
    {
        try
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(Wrap(payload, text))), SourceName, ownsStream: true);
            if (!MoveToContent(reader))
            {
                return known;
            }

            if (FillReader.IsFillChoice(reader))
            {
                Fill? fill = FillReader.Read(context, reader, NoTargets.Instance).Fill;
                return fill is null or PictureFill || known.Fill is not null ? known : known with { Fill = fill };
            }

            if (LineReader.IsLine(reader))
            {
                return known.Outline is null ? known with { Outline = LineReader.Read(context, reader).Line } : known;
            }

            if (known.Effects is not null || payload.RelationshipReferences.Count > 0)
            {
                return known;
            }

            return EffectListReader.IsEffectList(reader)
                ? known with { Effects = EffectListReader.Read(context, reader, NoTargets.Instance).List }
                : EffectDagMapping.IsEffectDag(reader) ? known with { Effects = EffectDagMapping.Read(context, reader, NoTargets.Instance) } : known;
        }
        catch (Exception exception) when (exception is XmlException or PowerSharpException)
        {
            return known;
        }
    }

    // The wrapper declares the prefixes that the element takes from outside.
    private static string Wrap(PreservedPayload payload, string text)
    {
        var builder = new StringBuilder(text.Length + 256);
        builder.Append("<text");
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            if (declaration.Prefix is not ("xml" or "xmlns") && declaration.NamespaceUri.Length > 0)
            {
                builder.Append(declaration.Prefix.Length == 0 ? " xmlns" : " xmlns:")
                    .Append(declaration.Prefix)
                    .Append("=\"")
                    .Append(SecurityElement.Escape(declaration.NamespaceUri))
                    .Append('"');
            }
        }

        return builder.Append('>').Append(text).Append("</text>").ToString();
    }

    private static bool MoveToContent(PptxPartReader reader)
    {
        int elements = 0;
        while (elements < 2 && reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                elements++;
            }
        }

        return elements == 2;
    }

    private sealed class NoTargets : IBlipReadHost
    {
        internal static NoTargets Instance { get; } = new();

        public Relationship? GetRelationship(string id)
        {
            return null;
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            image = default;
            return false;
        }
    }
}
