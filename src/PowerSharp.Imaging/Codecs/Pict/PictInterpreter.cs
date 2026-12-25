// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Pict;

/// <summary>
/// Plays version 2 pictures of QuickDraw into a display list in points (T14.11.05, FR-IMG-384). The opcodes and their data are those of
/// "Inside Macintosh: Imaging With QuickDraw", appendix A, and the compressed images those of "Inside Macintosh: QuickTime".
/// </summary>
/// <remarks>
/// Rectangles, rounded rectangles, ovals, arcs, polygons, regions, lines, text, bitmaps, pixel maps and QuickTime images in a format that
/// the library decodes are drawn. Every other opcode is skipped by the length that the format gives it; one that would draw or that is reserved is
/// reported (PS1404), once each.
/// </remarks>
internal static class PictInterpreter
{
    private const int VersionBytes = 4;
    private const int FrameBytes = 8;
    private const int HeaderOpcode = 0x0C00;
    private const int EndOpcode = 0x00FF;

    /// <summary>Tells whether data is a picture that <see cref="Interpret"/> plays.</summary>
    internal static bool IsPicture(ReadOnlySpan<byte> data)
    {
        return ImageSniffer.DetectFormat(data) == ImageFormat.Pict;
    }

    /// <summary>Plays a picture.</summary>
    /// <param name="data">
    /// The bytes, for which <see cref="IsPicture"/> is true, with or without the 512 bytes in front of a file, or with the header of a binary Office file.
    /// </param>
    /// <param name="session">The options, limits and counts.</param>
    /// <returns>The image, or <see langword="null"/> when its frame is empty or what follows the header is no picture.</returns>
    internal static VectorImage? Interpret(ReadOnlySpan<byte> data, MetafileSession session)
    {
        int version = FindVersion(data);
        if (version < 0)
        {
            data = PictBlip.GetPicture(data, session);
            version = FindVersion(data);
        }

        if (version < 0)
        {
            return null;
        }

        var reader = new PictReader(data, version - FrameBytes);
        GdiBox frame = reader.Box();
        if (!(frame.Width > 0 && frame.Height > 0))
        {
            return null;
        }

        // One unit is one point, unless the header gives the rectangle that fills the frame at another resolution.
        var size = new SizeF(frame.Width, frame.Height);
        GdiBox source = ReadSource(data, version + VersionBytes) ?? frame;
        var scale = new Vector2(size.Width / source.Width, size.Height / source.Height);
        Matrix3x2 toPoints = Matrix3x2.CreateTranslation(-source.Left, -source.Top) * Matrix3x2.CreateScale(scale);
        var builder = new DisplayListBuilder(size, diagnostics: session.Reporter);

        // The pixels of patterns are units of the picture.
        var canvas = new MetafileCanvas(session, builder, toPoints, scale);
        new Player(canvas).Play(new PictReader(data, version + VersionBytes));
        canvas.Finish();
        return new VectorImage(builder.Build(), size, new RectangleF(0, 0, size.Width, size.Height));
    }

    // Where the sniffer looks for the version; -1 when it is at none of the places.
    private static int FindVersion(ReadOnlySpan<byte> data)
    {
        foreach (int offset in (ReadOnlySpan<int>)[10, 522, 512])
        {
            if (data.Length >= offset + VersionBytes && data.Slice(offset, VersionBytes).SequenceEqual<byte>([0x00, 0x11, 0x02, 0xFF]))
            {
                return offset;
            }
        }

        return -1;
    }

    // The header of an extended version 2 picture has the version -2, a reserved word, two resolutions and the rectangle.
    private static GdiBox? ReadSource(ReadOnlySpan<byte> data, int position)
    {
        var reader = new PictReader(data, position);
        if (reader.U16() != HeaderOpcode || reader.I16() != -2)
        {
            return null;
        }

        reader.Skip(2 + 4 + 4);
        GdiBox source = reader.Box();
        return !reader.Failed && source.Width > 0 && source.Height > 0 ? source : null;
    }

    private sealed class Player
    {
        private readonly MetafileCanvas _canvas;
        private readonly MetafileSession _session;
        private readonly PictPainter _painter;
        private readonly PictText _text;
        private Vector2 _position;
        private Vector2 _corner;
        private GdiBox _rectangle;
        private GdiBox _roundRectangle;
        private GdiBox _oval;
        private GdiBox _arc;
        private Vector2[] _polygon = [];
        private ClipRegion _region = ClipRegion.Empty;

        internal Player(MetafileCanvas canvas)
        {
            _canvas = canvas;
            _session = canvas.Session;
            _painter = new PictPainter(canvas);
            _text = new PictText(_session);
        }

        internal void Play(PictReader reader)
        {
            while (true)
            {
                // Opcodes begin at even offsets.
                if ((reader.Position & 1) != 0 && reader.Remaining > 0)
                {
                    reader.Skip(1);
                }

                int start = reader.Position;
                int opcode = reader.U16();
                if (opcode == EndOpcode)
                {
                    return;
                }

                if (!reader.Failed && !_session.CountRecord(start))
                {
                    return;
                }

                if (!reader.Failed)
                {
                    Execute(opcode, start, ref reader);
                }

                if (reader.Failed)
                {
                    // Without its length the opcodes after it cannot be found.
                    _session.Malformed(start);
                    return;
                }
            }
        }

        private void Execute(int opcode, int start, ref PictReader reader)
        {
            switch (opcode)
            {
                case < 0x20:
                    SetState(opcode, start, ref reader);
                    break;
                case <= 0x23:
                    DrawLine(opcode, ref reader);
                    break;
                case >= 0x28 and <= 0x2B:
                    DrawText(opcode, ref reader);
                    break;
                case 0x2C:
                    ReadFontName(ref reader);
                    break;
                case 0x2D or 0x2E:
                    // How outline fonts were spaced and hinted.
                    reader.Skip(reader.U16());
                    break;
                case >= 0x30 and < 0x90:
                    DrawShape(opcode, start, ref reader);
                    break;
                case 0x90 or 0x91 or 0x98 or 0x99 or 0x9A or 0x9B:
                    DrawBitmap(opcode, ref reader);
                    break;
                case 0xA0:
                    reader.Skip(2);
                    break;
                case 0xA1:
                    reader.Skip(2);
                    reader.Skip(reader.U16());
                    break;
                case HeaderOpcode:
                    reader.Skip(24);
                    break;
                case 0x8200:
                    DrawCompressed(start, ref reader);
                    break;
                default:
                    Unsupported(opcode, start);
                    SkipReserved(opcode, ref reader);
                    break;
            }
        }

        private static void SkipReserved(int opcode, ref PictReader reader)
        {
            switch (opcode)
            {
                case <= 0xAF:
                    reader.Skip(reader.U16());
                    break;
                case <= 0xCF or (>= 0x8000 and <= 0x80FF):
                    break;
                case <= 0xFE or >= 0x8100:
                    reader.Skip(reader.U32());
                    break;
                default:
                    // The high byte is the number of words.
                    reader.Skip((opcode >> 8) * 2);
                    break;
            }
        }

        private void Unsupported(int opcode, int offset)
        {
            _session.Reporter.Report(
                DiagnosticDescriptors.ImageFeatureUnsupported,
                new DiagnosticLocation(PartName: nameof(ImageFormat.Pict), ByteOffset: offset),
                deduplicationKey: "pict:" + opcode.ToString("X4", CultureInfo.InvariantCulture));
        }

        private void SetState(int opcode, int start, ref PictReader reader)
        {
            switch (opcode)
            {
                case 0x01:
                    _painter.Clip = reader.Region();
                    break;
                case 0x02:
                    _painter.BackPattern = new PictPattern(reader.U64());
                    break;
                case 0x03:
                    _text.Font = reader.U16();
                    break;
                case 0x04:
                    _text.Face = reader.U8();
                    break;
                case 0x05:
                    _text.Mode = reader.U16() & 0x3F;
                    break;
                case 0x06:
                    _text.SpaceExtra = reader.Fixed();
                    break;
                case 0x07:
                    _painter.Pen = Vector2.Max(reader.Point(), Vector2.Zero);
                    break;
                case 0x08:
                    _painter.PenMode = reader.U16();
                    break;
                case 0x09:
                    _painter.PenPattern = new PictPattern(reader.U64());
                    break;
                case 0x0A:
                    _painter.FillPattern = new PictPattern(reader.U64());
                    break;
                case 0x0B:
                    _corner = reader.Point();
                    break;
                case 0x0C:
                    // The horizontal distance comes first here.
                    float across = reader.I16();
                    _painter.MoveOrigin(new Vector2(across, reader.I16()));
                    break;
                case 0x0D:
                    _text.Size = reader.U16();
                    break;
                case 0x0E:
                    _painter.Foreground = ClassicColor(reader.U32());
                    break;
                case 0x0F:
                    _painter.Background = ClassicColor(reader.U32());
                    break;
                case 0x10:
                    Vector2 numerator = reader.Point();
                    Vector2 ratio = numerator / reader.Point();
                    _text.Ratio = ratio.X > 0 && ratio.Y > 0 && float.IsFinite(ratio.X) && float.IsFinite(ratio.Y) ? ratio : Vector2.One;
                    break;
                case 0x11:
                    // The version once more.
                    reader.Skip(2);
                    break;
                case 0x12:
                    _painter.BackPattern = PictPattern.Read(ref reader, _canvas);
                    break;
                case 0x13:
                    _painter.PenPattern = PictPattern.Read(ref reader, _canvas);
                    break;
                case 0x14:
                    _painter.FillPattern = PictPattern.Read(ref reader, _canvas);
                    break;
                case 0x15:
                    // The fraction of the pen position, half a unit in most pictures.
                    reader.Skip(2);
                    break;
                case 0x16:
                    _text.CharacterExtra = reader.I16() / 4096f;
                    break;
                case 0x17 or 0x18 or 0x19:
                    Unsupported(opcode, start);
                    break;
                case 0x1A:
                    _painter.Foreground = reader.Color();
                    break;
                case 0x1B:
                    _painter.Background = reader.Color();
                    break;
                case 0x1D or 0x1F:
                    // The colors of highlights and of the arithmetic modes.
                    reader.Skip(6);
                    break;
                default:
                    // Nothing, and the highlight mode, which have no data.
                    break;
            }
        }

        // The eight colors of the first version have a bit for each ink and each component. These are their pure forms.
        private static uint ClassicColor(uint value)
        {
            return value switch
            {
                30 => 0xFFFFFF,
                69 => 0x00FFFF,
                137 => 0xFF00FF,
                205 => 0x0000FF,
                273 => 0xFFFF00,
                341 => 0x00FF00,
                409 => 0xFF0000,
                _ => 0,
            };
        }

        private void DrawLine(int opcode, ref PictReader reader)
        {
            Vector2 from = opcode is 0x20 or 0x22 ? reader.Point() : _position;
            Vector2 to;
            if (opcode is 0x20 or 0x21)
            {
                to = reader.Point();
            }
            else
            {
                float across = (sbyte)reader.U8();
                to = from + new Vector2(across, (sbyte)reader.U8());
            }

            if (!reader.Failed)
            {
                _painter.Line(from, to);
                _position = to;
            }
        }

        private void DrawText(int opcode, ref PictReader reader)
        {
            Vector2 position = opcode == 0x28 ? reader.Point() : _text.Position;
            float across = opcode is 0x29 or 0x2B ? reader.U8() : 0;
            float down = opcode is 0x2A or 0x2B ? reader.U8() : 0;
            ReadOnlySpan<byte> bytes = reader.Take(reader.U8());
            if (!reader.Failed)
            {
                _text.Position = position + new Vector2(across, down);
                _text.Draw(_painter, bytes);
            }
        }

        private void ReadFontName(ref PictReader reader)
        {
            var body = new PictReader(reader.Take(reader.U16()), 0);
            int number = body.U16();
            ReadOnlySpan<byte> name = body.Take(body.U8());
            if (!body.Failed && !name.IsEmpty)
            {
                _text.SetName(number, name);
            }
        }

        // The high digit is the kind of the shape, the lowest three bits are the verb, and bit 3 takes the shape of the opcode before.
        private void DrawShape(int opcode, int start, ref PictReader reader)
        {
            bool isSame = (opcode & 8) != 0;
            var verb = (PictVerb)(opcode & 7);
            int kind = opcode >> 4;
            GdiBox box = default;
            if (!isSame && kind < 7)
            {
                box = reader.Box();
            }

            switch (kind)
            {
                case 3 when !isSame:
                    _rectangle = box;
                    break;
                case 4 when !isSame:
                    _roundRectangle = box;
                    break;
                case 5 when !isSame:
                    _oval = box;
                    break;
                case 6 when !isSame:
                    _arc = box;
                    break;
                case 7 when !isSame:
                    _polygon = reader.Polygon();
                    break;
                case 8 when !isSame:
                    _region = reader.Region();
                    break;
                default:
                    break;
            }

            int angle = kind == 6 ? reader.I16() : 0;
            int sweep = kind == 6 ? reader.I16() : 0;
            if (reader.Failed)
            {
                return;
            }

            if (verb > PictVerb.Fill)
            {
                Unsupported(opcode, start);
                return;
            }

            switch (kind)
            {
                case 3:
                    _painter.Rectangle(verb, _rectangle);
                    break;
                case 4:
                    _painter.RoundRectangle(verb, _roundRectangle, _corner);
                    break;
                case 5:
                    _painter.Oval(verb, _oval);
                    break;
                case 6:
                    _painter.Arc(verb, _arc, angle, sweep);
                    break;
                case 7:
                    _painter.Polygon(verb, _polygon);
                    break;
                default:
                    _painter.Region(verb, _region);
                    break;
            }
        }

        private void DrawBitmap(int opcode, ref PictReader reader)
        {
            bool isDirect = opcode >= 0x9A;
            var bitmap = PictBitmap.ReadHeader(ref reader, isDirect);
            GdiBox source = reader.Box();
            GdiBox target = reader.Box();
            int mode = reader.U16() & 0x3F;
            ClipRegion? mask = (opcode & 1) != 0 ? reader.Region() : null;
            using RasterImage? pixels = bitmap.ReadPixels(ref reader, _session, opcode >= 0x98, new PictColors(_painter.Foreground, _painter.Background, mode));
            if (pixels is null || !(source.Width > 0 && source.Height > 0 && target.Width > 0 && target.Height > 0) || _canvas.Images.Add(pixels) is not { } image)
            {
                return;
            }

            if (mode != PictPainter.TransparentMode && (bitmap.IsMonochrome ? mode >= 8 : mode != 0))
            {
                _session.Approximated("transfer mode");
            }

            var part = new RectangleF((source.Left - bitmap.Bounds.Left) / bitmap.Width, (source.Top - bitmap.Bounds.Top) / bitmap.Height, source.Width / bitmap.Width, source.Height / bitmap.Height);
            Matrix3x2 place = Matrix3x2.CreateScale(target.Width, target.Height) * Matrix3x2.CreateTranslation(target.Left, target.Top);
            _painter.Image(image, part, place, mask, bitmap.IsMonochrome && mode < 8 && (mode & 3) == 2);
        }

        // The data is a file of the codec, which the description before it names. A file that the library decodes is recognized by itself.
        private void DrawCompressed(int start, ref PictReader reader)
        {
            const int DescriptionBytes = 86;
            const int DataSizeOffset = 44;
            var body = new PictReader(reader.Take(reader.U32()), 0);
            if (reader.Failed)
            {
                return;
            }

            _ = body.U16();
            float a = body.Fixed();
            float b = body.Fixed();
            _ = body.U32();
            float c = body.Fixed();
            float d = body.Fixed();
            _ = body.U32();
            float x = body.Fixed();
            float y = body.Fixed();
            _ = body.U32();
            uint matteBytes = body.U32();
            body.Skip(8 + 2); // The rectangle of the matte and the mode.
            GdiBox source = body.Box();
            _ = body.U32();
            uint maskBytes = body.U32();
            if (matteBytes != 0)
            {
                // The matte has a description of its own.
                body.Skip(Math.Max((long)body.U32() - 4, 0));
                body.Skip(matteBytes);
            }

            body.Skip(maskBytes);
            if (matteBytes != 0 || maskBytes != 0)
            {
                _session.Approximated("mask of a compressed image");
            }

            uint size = body.U32();
            var description = new PictReader(body.Take((long)size - 4), 0);
            description.Skip(DataSizeOffset - 4);
            uint stored = description.U32();
            if (body.Failed || description.Failed || size < DescriptionBytes)
            {
                _session.Malformed(start);
                return;
            }

            ReadOnlySpan<byte> file = body.Take(stored == 0 || stored > body.Remaining ? body.Remaining : stored);
            using RasterImage? pixels = _canvas.Images.DecodeFile(file);
            if (pixels is null)
            {
                Unsupported(0x8200, start);
                return;
            }

            if (_canvas.Images.Add(pixels) is not { } image)
            {
                return;
            }

            bool hasSource = source.Width > 0 && source.Height > 0;
            RectangleF part = hasSource
                ? new RectangleF(source.Left / image.Width, source.Top / image.Height, source.Width / image.Width, source.Height / image.Height)
                : new RectangleF(0, 0, 1, 1);
            Matrix3x2 place = Matrix3x2.CreateScale(part.Width * image.Width, part.Height * image.Height) * new Matrix3x2(a, b, c, d, x, y);
            _painter.Image(image, part, place, null, isInverting: false);
        }
    }
}
