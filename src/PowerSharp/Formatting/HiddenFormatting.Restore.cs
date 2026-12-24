// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formatting;

/// <content>Switching hidden formatting on again (FR-FMT-005).</content>
public sealed partial class HiddenFormatting
{
    private const string PartName = "hidden formatting";
    private const string DrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly XmlReaderSettings s_settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    /// <summary>
    /// Makes the hidden formatting the declared formatting of the shape again, as PowerPoint does when the user switches a fill, a line or an effect back on: each kind that the shape
    /// keeps replaces the declared one, and its extensions are removed. All of it is one change.
    /// </summary>
    /// <returns><see langword="true"/> when anything was restored.</returns>
    /// <remarks>
    /// <para>
    /// A kind stays hidden, with the declared formatting as it is, when its element is empty, cannot be read, or needs a picture that the file does not have. Of a kind
    /// that the file holds twice, the first one counts.
    /// </para>
    /// <para>The method looks at the formatting as it is now: what was removed since <see cref="ShapeFormat.Hidden"/> was read is not restored.</para>
    /// <para>Maps to the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</para>
    /// </remarks>
    public bool Restore()
    {
        if (Find(_owner) is not { } hidden)
        {
            return false;
        }

        bool restored = false;
        using var batch = ChangeBatch.Begin(_owner);
        for (HiddenKind kind = HiddenKind.Fill; kind <= HiddenKind.Shape3D; kind++)
        {
            if (hidden.Get(kind) is not { } payload || !TryRestore(kind, payload))
            {
                continue;
            }

            foreach (PreservedPayload other in hidden._payloads.Where(other => HiddenExtensionScanner.Classify(other) == kind))
            {
                _ = _owner.Preserved.Remove(other);
            }

            restored = true;
        }

        return restored;
    }

    private PreservedPayload? Get(HiddenKind kind)
    {
        return kind switch
        {
            HiddenKind.Fill => _fill,
            HiddenKind.Line => _line,
            HiddenKind.Effects => _effects,
            HiddenKind.Scene3D => _scene3D,
            _ => _shape3D,
        };
    }

    private bool TryRestore(HiddenKind kind, PreservedPayload payload)
    {
        PptxSourcePackage? package = SourceOf(out Presentation? presentation);
        var images = new ImageHost(presentation, package, _owner);
        try
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            var context = new PptxReadContext(
                scope,
                mceOptions: PptxUnderstoodNamespaces.MceOptions with { Understood = PptxUnderstoodNamespaces.Default.With(Namespace) },
                conformance: package?.Package.Conformance ?? ConformanceClass.Transitional);
            string? name = kind switch
            {
                HiddenKind.Line => "ln",
                HiddenKind.Scene3D => "scene3d",
                HiddenKind.Shape3D => "sp3d",
                _ => null,
            };
            string? text = name is null ? payload.Text : GetDrawingElement(payload, name);
            if (text is null)
            {
                return false;
            }

            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(Wrap(payload, text))), PartName, ownsStream: true);
            return MoveToElement(reader, name is null ? 3 : 2) && Read(kind, context, reader, images) is { } apply && !images.IsMissing && Apply(apply);
        }
        catch (Exception exception) when (exception is XmlException or PowerSharpException)
        {
            return false;
        }

        static bool Apply(Action apply)
        {
            apply();
            return true;
        }
    }

    // Reads the element; nothing of the shape changes before all of it was read.
    private Action? Read(HiddenKind kind, PptxReadContext context, PptxPartReader reader, IBlipReadHost images)
    {
        if (kind is HiddenKind.Fill or HiddenKind.Effects && (reader.IsEmptyElement || !FillReader.NextChild(reader, reader.Depth)))
        {
            return null;
        }

        switch (kind)
        {
            case HiddenKind.Fill when FillReader.IsFillChoice(reader):
                FillReadResult fill = FillReader.Read(context, reader, images);
                return fill.Fill is null ? null : () =>
                {
                    _owner.Fill = fill.Fill;
                    _owner.SetReadDetails(_owner.ReadDetails with { Fill = fill.Details });
                };
            case HiddenKind.Effects when EffectDagMapping.IsEffectDag(reader):
                EffectDag graph = EffectDagMapping.Read(context, reader, images);
                return () => _owner.Effects = graph;
            case HiddenKind.Effects when EffectListReader.IsEffectList(reader):
                EffectListReadResult effects = EffectListReader.Read(context, reader, images);
                return () =>
                {
                    _owner.Effects = effects.List;
                    _owner.SetReadDetails(_owner.ReadDetails with { Effects = effects.Details });
                };
            case HiddenKind.Line:
                LineReadResult line = LineReader.Read(context, reader, images);
                return () =>
                {
                    _owner.Line = line.Line;
                    _owner.SetReadDetails(_owner.ReadDetails with { Line = line.Details });
                };
            case HiddenKind.Scene3D:
                ThreeDSceneReadResult scene = ThreeDReader.ReadScene(context, reader, images);
                return () =>
                {
                    _owner.Scene3D = scene.Scene;
                    _owner.SetReadDetails(_owner.ReadDetails with { Scene3D = scene.Details });
                };
            case HiddenKind.Shape3D:
                ThreeDShapeReadResult shape = ThreeDReader.ReadShape(context, reader, images);
                return () =>
                {
                    _owner.Shape3D = shape.Shape;
                    _owner.SetReadDetails(_owner.ReadDetails with { Shape3D = shape.Details });
                };
            default:
                return null;
        }
    }

    /// <summary>
    /// Gets the DrawingML element that hidden formatting stands for: the elements of a line and of 3D settings have the attributes and children of <c>a:ln</c>, <c>a:scene3d</c> and
    /// <c>a:sp3d</c> themselves ([MS-ODRAWXML]), and a file may have that element inside.
    /// </summary>
    /// <returns>The element, or <see langword="null"/> when there is nothing in it.</returns>
    private static string? GetDrawingElement(PreservedPayload payload, string name)
    {
        using var source = XmlReader.Create(new StringReader(Wrap(payload, payload.Text!)), s_settings);
        if (!MoveToElement(source, 3))
        {
            return null;
        }

        var text = new StringBuilder();
        bool hasContent = false;
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true }))
        {
            writer.WriteStartElement("a", name, DrawingNamespace);
            while (source.MoveToNextAttribute())
            {
                if (source.NamespaceURI != "http://www.w3.org/2000/xmlns/")
                {
                    hasContent = true;
                    writer.WriteAttributeString(source.Prefix, source.LocalName, source.NamespaceURI, source.Value);
                }
            }

            _ = source.MoveToElement();
            using XmlReader inside = source.ReadSubtree();
            _ = inside.Read();
            _ = inside.Read();
            while (!inside.EOF && inside.NodeType != XmlNodeType.EndElement)
            {
                if (inside.NodeType != XmlNodeType.Element)
                {
                    _ = inside.Read();
                }
                else if (!hasContent && inside.LocalName == name && inside.NamespaceURI == DrawingNamespace)
                {
                    return inside.ReadOuterXml();
                }
                else
                {
                    hasContent = true;
                    writer.WriteNode(inside, defattr: false);
                }
            }
        }

        return hasContent ? text.ToString() : null;
    }

    // Moves to the element of the given number, for elements that are the first in the one before.
    private static bool MoveToElement(XmlReader reader, int number)
    {
        int elements = 0;
        while (elements < number && reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                elements++;
            }
        }

        return elements == number;
    }

    // The wrapper declares the prefixes that the extension takes from outside.
    private static string Wrap(PreservedPayload payload, string text)
    {
        var builder = new StringBuilder(text.Length + 256);
        _ = builder.Append("<hidden");
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            if (declaration.Prefix is not ("xml" or "xmlns") && declaration.NamespaceUri.Length > 0)
            {
                _ = builder.Append(declaration.Prefix.Length == 0 ? " xmlns" : " xmlns:")
                    .Append(declaration.Prefix)
                    .Append("=\"")
                    .Append(SecurityElement.Escape(declaration.NamespaceUri))
                    .Append('"');
            }
        }

        return builder.Append('>').Append(text).Append("</hidden>").ToString();
    }

    private PptxSourcePackage? SourceOf(out Presentation? presentation)
    {
        presentation = _owner.Presentation;
        return presentation?.SourcePackage;
    }

    // The images of the presentation by the relationships of the page that the shape is on.
    private sealed class ImageHost : IBlipReadHost
    {
        private readonly Presentation? _presentation;
        private readonly OpcPackage? _package;
        private readonly RelationshipCollection? _relationships;

        public ImageHost(Presentation? presentation, PptxSourcePackage? package, ModelNode owner)
        {
            _presentation = presentation;
            ModelNode? node = owner;
            while (node is not (null or SlideBase))
            {
                node = node.Parent;
            }

            if (package is not null && node is SlideBase page && package.Pages.TryGetValue(page, out SourcePage? source))
            {
                _package = package.Package;
                _relationships = package.Package.GetPart(source.Part.Name)?.Relationships;
            }
        }

        public bool IsMissing { get; private set; }

        public Relationship? GetRelationship(string id)
        {
            Relationship? relationship = _relationships?.GetById(id);
            IsMissing |= relationship is null;
            return relationship;
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            image = default;
            if (_presentation is not null && relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target })
            {
                if (_presentation.Images.FirstOrDefault(known => known.SourcePartNames.Contains(target.Value, StringComparer.OrdinalIgnoreCase)) is { } found)
                {
                    image = found.Reference;
                    return true;
                }

                // A picture that only the hidden formatting uses is no image of the model yet.
                if (_package?.GetPart(target) is { } part)
                {
                    using var bytes = new MemoryStream();
                    using (Stream content = part.OpenRead())
                    {
                        content.CopyTo(bytes);
                    }

                    image = _presentation.Images.Add(bytes.GetBuffer().AsMemory(0, (int)bytes.Length)).Reference;
                    return true;
                }
            }

            IsMissing = true;
            return false;
        }
    }
}
