// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Caching;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Scene;

/// <summary>What an entry of the store holds: the commands of a page or of a shared list, and where its elements are.</summary>
/// <param name="List">The commands.</param>
/// <param name="Elements">The metrics of the elements.</param>
/// <param name="Shapes">The number of shapes that count for the page.</param>
internal sealed record PersistentContent(DisplayList List, IReadOnlyList<ElementMetrics> Elements, int Shapes);

/// <summary>
/// The form of the entries of <see cref="RenderCacheStage"/>: a header with the key, the refs of the slide, layout and master that the page was built from, the display list in its binary form
/// (<see cref="PsdlWriter"/>), and the metrics of the elements (T24.22.01, FR-SCN-263).
/// </summary>
/// <remarks>
/// <para>
/// <b>Another presentation.</b> The same slide can have another ID and place there, so the refs of the entry are changed to those of the slide that asks, and the description of the page is made anew.
/// </para>
/// <para>
/// <b>Untrusted input.</b> A store can return anything. Counts are compared with the length of the entry before anything is allocated, the display list is checked by its reader, and an entry that is
/// damaged, names a font face that the provider no longer has, or shows a picture that the presentation does not have is a miss.
/// </para>
/// </remarks>
internal static class PersistentPageCodec
{
    private const uint Magic = 0x31475350; // "PSG1"
    private const int Sources = 3;

    /// <summary>Writes an entry.</summary>
    /// <param name="key">The key of the entry.</param>
    /// <param name="content">The content.</param>
    /// <param name="sources">The refs of the slide, layout and master of the page.</param>
    /// <returns>The bytes.</returns>
    internal static ReadOnlyMemory<byte> Write(RenderCacheKey key, PersistentContent content, IReadOnlyList<string> sources)
    {
        var commands = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(content.List, commands);
        using var stream = new MemoryStream(commands.WrittenCount + 1024);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        RenderCacheKey.Write(writer, key.Value);
        foreach (string source in sources)
        {
            writer.Write(source);
        }

        writer.Write(content.List.DroppedCommandCount);
        writer.Write(content.Shapes);
        writer.Write(commands.WrittenCount);
        writer.Write(commands.WrittenSpan);
        writer.Write(content.Elements.Count);
        foreach (ElementMetrics element in content.Elements)
        {
            Write(writer, element);
        }

        writer.Flush();
        return stream.GetBuffer().AsMemory(0, (int)stream.Length);
    }

    /// <summary>Reads an entry.</summary>
    /// <param name="key">The key that it was asked for.</param>
    /// <param name="value">The bytes.</param>
    /// <param name="sources">The refs of the slide, layout and master of the page that is asked for.</param>
    /// <param name="info">The description of the page.</param>
    /// <param name="snapshot">The session.</param>
    /// <returns>The content, or <see langword="null"/> for a miss.</returns>
    internal static PersistentContent? Read(RenderCacheKey key, ReadOnlyMemory<byte> value, IReadOnlyList<string> sources, PageInfo info, SessionSnapshot snapshot)
    {
        try
        {
            using var stream = new MemoryStream(value.ToArray(), writable: false);
            using var reader = new BinaryReader(stream, Encoding.UTF8);
            if (reader.ReadUInt32() != Magic || CachingRenderer.ReadKey(reader) != key.Value)
            {
                return null;
            }

            string[] from = new string[Sources];
            for (int i = 0; i < Sources; i++)
            {
                from[i] = reader.ReadString();
            }

            var refs = new RefMap(from, sources);
            int dropped = ReadCount(reader, int.MaxValue);
            int shapes = ReadCount(reader, int.MaxValue);
            int length = ReadCount(reader, stream.Length - stream.Position);
            DisplayList list = PsdlReader.Read(value.Span.Slice((int)stream.Position, length), new PsdlReadOptions { FontFaceResolver = new Faces(snapshot.Fonts) });
            stream.Position += length;
            if (!HasImages(list, snapshot))
            {
                return null;
            }

            // An element has more than a byte.
            var elements = new ElementMetrics[ReadCount(reader, stream.Length - stream.Position)];
            for (int i = 0; i < elements.Length; i++)
            {
                elements[i] = ReadElement(reader, refs);
            }

            return stream.Position == stream.Length ? new PersistentContent(Rebuild(list, info, refs, dropped), elements, shapes) : null;
        }
        catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException or ArgumentException or FormatException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    private static int ReadCount(BinaryReader reader, long most)
    {
        int count = reader.ReadInt32();
        return count >= 0 && count <= most ? count : throw new InvalidDataException("A count of a cached page is out of range.");
    }

    // The pixels of a picture come from the presentation. A picture that was made for the first page, as for text in 3D, is not in another one.
    private static bool HasImages(DisplayList list, SessionSnapshot snapshot)
    {
        for (int i = 0; i < list.Resources.ImageCount; i++)
        {
            if (list.Resources[new ImageId(i)] is not ImageResource image || !snapshot.Presentation.Blobs.TryGet(image.Source, out _) || (image.IccProfile is { } profile && !snapshot.Presentation.Blobs.TryGet(profile, out _)))
            {
                return false;
            }
        }

        return true;
    }

    private static DisplayList Rebuild(DisplayList list, PageInfo info, RefMap refs, int dropped)
    {
        DisplayListResources<Path, Paint, StrokeStyle, object, object, SubList, object, object> resources = list.Resources;
        if (!refs.IsIdentity && resources.SubListCount > 0)
        {
            var lists = new SubList[resources.SubListCount];
            for (int i = 0; i < lists.Length; i++)
            {
                SubList part = resources[new SubListId(i)];
                lists[i] = new SubList(part.Commands.ToArray(), Rebuild(part.Payloads, refs), part.Depth);
            }

            resources = new(
                resources.Paths, resources.Paints, resources.Strokes, resources.Images, resources.GlyphRuns, ResourceTable.Create<SubListId, SubList>(lists), resources.Links, resources.Tags);
        }

        return new DisplayList(
            list.PageSize, list.Background, info, list.Commands.ToArray(), list.CommandBounds.ToArray(), resources, refs.IsIdentity ? list.Payloads : Rebuild(list.Payloads, refs), dropped);
    }

    private static CommandPayloads Rebuild(CommandPayloads payloads, RefMap refs)
    {
        string[] elements = new string[payloads.ElementRefCount];
        for (int i = 0; i < elements.Length; i++)
        {
            elements[i] = refs.Map(payloads.ElementRefs[i]);
        }

        return new CommandPayloads(payloads.Matrices.ToArray(), payloads.Layers.ToArray(), payloads.ImageDraws.ToArray(), payloads.GlyphRunDraws.ToArray(), elements);
    }

    private static void Write(BinaryWriter writer, ElementMetrics element)
    {
        writer.Write(element.Ref.ToString());
        writer.Write((byte)element.Kind);
        writer.Write(element.ZIndex);
        Write(writer, element.GeometryBounds);
        Write(writer, element.VisualBounds);
        writer.Write(element.IsOpaque);
        writer.Write(element.OffPageFraction);
        writer.Write(element.Outline is not null);
        if (element.Outline is { } outline)
        {
            writer.Write(outline.VerbCount);
            foreach (PathVerb verb in outline.Verbs)
            {
                writer.Write((byte)verb);
            }

            foreach (Vector2 point in outline.Points)
            {
                writer.Write(point.X);
                writer.Write(point.Y);
            }
        }

        writer.Write(element.Text is not null);
        if (element.Text is { } text)
        {
            Write(writer, text.ContentBounds);
            Write(writer, text.AvailableBounds);
            writer.Write(text.OverflowPoints);
            writer.Write(text.OverflowLines);
            writer.Write(text.LineCount);
            writer.Write(text.MinFontSize);
            writer.Write(text.FontScaleApplied);
        }
    }

    private static ElementMetrics ReadElement(BinaryReader reader, RefMap refs)
    {
        var reference = ElementRef.Parse(refs.Map(reader.ReadString()));
        var kind = (ElementKind)reader.ReadByte();
        if (!Enum.IsDefined(kind))
        {
            throw new InvalidDataException("A kind of element of a cached page is not known.");
        }

        int z = reader.ReadInt32();
        RectangleF geometry = ReadRectangle(reader);
        RectangleF visual = ReadRectangle(reader);
        bool isOpaque = reader.ReadBoolean();
        float offPage = reader.ReadSingle();
        Path? outline = reader.ReadBoolean() ? ReadPath(reader) : null;
        TextMetrics? text = reader.ReadBoolean()
            ? new TextMetrics(ReadRectangle(reader), ReadRectangle(reader), reader.ReadSingle(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadSingle(), reader.ReadSingle())
            : null;
        return new ElementMetrics(reference, kind, z, geometry, visual, outline, isOpaque, offPage, text);
    }

    // The builder of paths checks the order of the verbs and the numbers.
    private static Path ReadPath(BinaryReader reader)
    {
        int count = ReadCount(reader, reader.BaseStream.Length - reader.BaseStream.Position);
        byte[] verbs = reader.ReadBytes(count);
        var builder = new PathBuilder();
        foreach (byte verb in verbs)
        {
            switch ((PathVerb)verb)
            {
                case PathVerb.MoveTo:
                    _ = builder.MoveTo(ReadPoint(reader));
                    break;
                case PathVerb.LineTo:
                    _ = builder.LineTo(ReadPoint(reader));
                    break;
                case PathVerb.QuadTo:
                    _ = builder.QuadTo(ReadPoint(reader), ReadPoint(reader));
                    break;
                case PathVerb.CubicTo:
                    _ = builder.CubicTo(ReadPoint(reader), ReadPoint(reader), ReadPoint(reader));
                    break;
                case PathVerb.Close:
                    _ = builder.Close();
                    break;
                default:
                    throw new InvalidDataException("A verb of a path of a cached page is not known.");
            }
        }

        return builder.ToPath();
    }

    private static Vector2 ReadPoint(BinaryReader reader)
    {
        return new Vector2(reader.ReadSingle(), reader.ReadSingle());
    }

    private static void Write(BinaryWriter writer, RectangleF rectangle)
    {
        writer.Write(rectangle.X);
        writer.Write(rectangle.Y);
        writer.Write(rectangle.Width);
        writer.Write(rectangle.Height);
    }

    private static RectangleF ReadRectangle(BinaryReader reader)
    {
        return new RectangleF(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }

    // Changes the refs below the slide, layout and master of an entry to those of the page that asks for it.
    private sealed class RefMap(string[] from, IReadOnlyList<string> to)
    {
        public bool IsIdentity { get; } = from.SequenceEqual(to, StringComparer.Ordinal);

        public string Map(string reference)
        {
            for (int i = 0; i < from.Length && !IsIdentity; i++)
            {
                string source = from[i];
                if (reference.StartsWith(source, StringComparison.Ordinal) && (reference.Length == source.Length || reference[source.Length] is '/' or '@'))
                {
                    return string.Concat(to[i], reference.AsSpan(source.Length));
                }
            }

            return reference;
        }
    }

    private sealed class Faces(IFontProvider fonts) : IFontFaceResolver
    {
        public IFontFaceRef? Resolve(FontFaceIdentity identity)
        {
            for (int style = 0; style < 4; style++)
            {
                // The style of the identity comes first; a provider can have the others under names of their own.
                bool bold = (identity.Weight >= 600) ^ ((style & 1) != 0);
                bool italic = (identity.Style != FontFaceStyle.Normal) ^ ((style & 2) != 0);
                if (fonts.Resolve(new FontRequest(identity.Family, bold, italic)).Face is IFontFaceRef face && face.Identity.Equals(identity))
                {
                    return face;
                }
            }

            return null;
        }
    }
}
