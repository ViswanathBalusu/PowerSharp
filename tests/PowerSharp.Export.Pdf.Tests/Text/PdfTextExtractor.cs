// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>A code that a text operator shows: its origin and the origin after it in the default space of the page (y up), and the text of the CMap.</summary>
internal sealed record ShownCode(int Code, string Text, double X, double Y, int Mode, string Font);

/// <summary>
/// The text of a page: the ActualText of marked content where there is one, the text of the CMaps elsewhere, a line feed after each text object. Objects of
/// right-to-left text that follow each other on a baseline are in reading order, from right to left.
/// </summary>
internal sealed record PageText(string Text, IReadOnlyList<ShownCode> Codes);

/// <summary>
/// Reads the text of a PDF file as a viewer does (ISO 32000-2 sections 9.10 and 14.9.4). It shares no code with the writer: it has its own object and content
/// reader, CMap reader and width reader. It reads files with every object at the top level, plain or Flate streams, Type 0 fonts with Identity-H and simple
/// fonts with WinAnsiEncoding in the ASCII range.
/// </summary>
internal sealed class PdfTextExtractor
{
    private readonly byte[] _file;
    private readonly Dictionary<int, int> _offsets = [];
    private readonly Dictionary<int, object?> _objects = [];
    private readonly Dictionary<Dictionary<string, object?>, FontData> _fonts = new(ReferenceEqualityComparer.Instance);
    private List<(string Text, double Baseline)> _pieces = [];
    private StringBuilder _piece = new();
    private double _baseline;
    private List<ShownCode> _codes = [];

    private PdfTextExtractor(byte[] file)
    {
        _file = file;
        string text = Encoding.Latin1.GetString(file);
        int start = int.Parse(text[(text.LastIndexOf("startxref", StringComparison.Ordinal) + 9)..].Trim().Split('\n')[0].Trim(), CultureInfo.InvariantCulture);
        string[] lines = text[start..].Split('\n');
        int line = 1;
        while (lines[line].Trim().Split(' ') is { Length: 2 } section)
        {
            int first = int.Parse(section[0], CultureInfo.InvariantCulture);
            int count = int.Parse(section[1], CultureInfo.InvariantCulture);
            for (int i = 0; i < count; i++)
            {
                string entry = lines[line + 1 + i];
                if (entry[17] == 'n')
                {
                    _offsets[first + i] = int.Parse(entry[..10], CultureInfo.InvariantCulture);
                }
            }

            line += count + 1;
        }

        Trailer = (Dictionary<string, object?>)new Reader(file, start + text[start..].IndexOf("trailer", StringComparison.Ordinal) + 7).ReadValue()!;
    }

    public Dictionary<string, object?> Trailer { get; }

    public static List<PageText> Extract(byte[] file)
    {
        var reader = new PdfTextExtractor(file);
        var pages = new List<PageText>();
        reader.ReadPages((Dictionary<string, object?>)reader.Get(reader.Dictionary(reader.Trailer["Root"])["Pages"])!, pages);
        return pages;
    }

    /// <summary>Gets the number of elements of the <c>/W</c> array of every CIDFont of a file, those of the inner arrays included.</summary>
    public static List<int> WidthElements(byte[] file)
    {
        var reader = new PdfTextExtractor(file);
        return
        [
            .. reader._offsets.Keys.Order()
                .Select(number => reader.Get(new Reference(number)))
                .OfType<Dictionary<string, object?>>()
                .Where(static item => item.ContainsKey("W") && item.ContainsKey("CIDSystemInfo"))
                .Select(item => ((List<object?>)reader.Get(item["W"])!).Sum(static element => element is List<object?> inner ? 1 + inner.Count : 1)),
        ];
    }

    /// <summary>Gets the dictionaries and decoded data of the streams of a file with a subtype.</summary>
    public static List<(Dictionary<string, object?> Dictionary, byte[] Data)> Images(byte[] file)
    {
        var reader = new PdfTextExtractor(file);
        return
        [
            .. reader._offsets.Keys.Order()
                .Select(number => reader.Get(new Reference(number)))
                .OfType<StreamData>()
                .Where(static item => item.Dictionary.TryGetValue("Subtype", out object? subtype) && subtype is Name { Value: "Image" })
                .Select(static item => (item.Dictionary, item.Data)),
        ];
    }

    private void ReadPages(Dictionary<string, object?> node, List<PageText> pages)
    {
        if (node.TryGetValue("Kids", out object? kids))
        {
            foreach (object? kid in (List<object?>)Get(kids)!)
            {
                ReadPages(Dictionary(kid), pages);
            }

            return;
        }

        _pieces = [];
        _piece = new StringBuilder();
        _codes = [];
        object? contents = Get(node["Contents"]);
        List<object?> parts = contents is List<object?> list ? list : [contents];
        byte[] data = [.. parts.SelectMany(part => ((StreamData)Get(part)!).Data.Append((byte)'\n'))];
        Run(data, Dictionary(node["Resources"]), Transform.Identity, 0);
        pages.Add(new PageText(Join(_pieces), _codes));
    }

    private void Run(byte[] data, Dictionary<string, object?> resources, Transform matrix, int depth)
    {
        Assert.IsLessThan(32, depth);
        var reader = new Reader(data, 0);
        var operands = new List<object?>();
        var states = new Stack<State>();
        var spans = new Stack<string?>();
        int hidden = 0;
        State state = new(matrix, null, 0, 0);
        Transform text = Transform.Identity;
        while (reader.ReadValue() is var token && token is not EndOfData)
        {
            if (token is not Operator { Value: var name })
            {
                operands.Add(token);
                continue;
            }

            switch (name)
            {
                case "q":
                    states.Push(state);
                    break;
                case "Q":
                    state = states.Pop();
                    break;
                case "cm":
                    state = state with { Matrix = ToMatrix(operands) * state.Matrix };
                    break;
                case "Tf":
                    state = state with { Font = GetFont(resources, ((Name)operands[0]!).Value), Size = (double)operands[1]! };
                    break;
                case "Tr":
                    state = state with { Mode = (int)(double)operands[0]! };
                    break;
                case "BT":
                    text = Transform.Identity;
                    break;
                case "ET":
                    if (hidden == 0)
                    {
                        EndPiece();
                    }

                    break;
                case "Tm":
                    text = ToMatrix(operands);
                    break;
                case "Tj":
                    Show([operands[0]], state, ref text, hidden > 0);
                    break;
                case "TJ":
                    Show((List<object?>)operands[0]!, state, ref text, hidden > 0);
                    break;
                case "BDC":
                    string? actual = operands[1] is Dictionary<string, object?> properties && properties.TryGetValue("ActualText", out object? value) ? DecodeText((byte[])value!) : null;
                    spans.Push(actual);
                    if (actual is not null)
                    {
                        if (hidden++ == 0)
                        {
                            _ = _piece.Append(actual);
                            _baseline = double.NaN;
                        }
                    }

                    break;
                case "BMC":
                    spans.Push(null);
                    break;
                case "EMC":
                    if (spans.Pop() is not null && --hidden == 0)
                    {
                        EndPiece();
                    }

                    break;
                case "Do" when Get(Dictionary(resources["XObject"])[((Name)operands[0]!).Value]) is StreamData form && form.Dictionary["Subtype"] is Name { Value: "Form" }:
                    Transform own = form.Dictionary.TryGetValue("Matrix", out object? entry) ? ToMatrix((List<object?>)Get(entry)!) : Transform.Identity;
                    Run(form.Data, form.Dictionary.TryGetValue("Resources", out object? inner) ? Dictionary(inner) : resources, own * state.Matrix, depth + 1);
                    break;
                default:
                    break;
            }

            operands.Clear();
        }

        Assert.IsEmpty(states);
        Assert.IsEmpty(spans);
    }

    private void EndPiece()
    {
        if (_piece.Length > 0)
        {
            _pieces.Add((_piece.ToString(), _baseline));
            _ = _piece.Clear();
        }
    }

    // Text is written from left to right, so what a viewer reads from right to left is turned round; spaces between such words go with them.
    private static string Join(List<(string Text, double Baseline)> pieces)
    {
        var result = new StringBuilder();
        for (int start = 0; start < pieces.Count;)
        {
            int end = start + 1;
            if (IsRightToLeft(pieces[start].Text))
            {
                for (int next = end; next < pieces.Count && Math.Abs(pieces[next].Baseline - pieces[start].Baseline) < 0.01; next++)
                {
                    if (IsRightToLeft(pieces[next].Text))
                    {
                        end = next + 1;
                    }
                    else if (!string.IsNullOrWhiteSpace(pieces[next].Text))
                    {
                        break;
                    }
                }
            }

            for (int i = end - 1; i >= start; i--)
            {
                _ = result.Append(pieces[i].Text).Append('\n');
            }

            start = end;
        }

        return result.ToString();

        // Hebrew, Arabic and the presentation forms of both.
        static bool IsRightToLeft(string text)
        {
            return text.Any(static c => c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFE');
        }
    }

    private void Show(List<object?> items, State state, ref Transform text, bool isHidden)
    {
        FontData font = state.Font ?? throw new InvalidDataException("Text without a font.");
        foreach (object? item in items)
        {
            if (item is double adjustment)
            {
                text = Transform.Move(-adjustment / 1000 * state.Size) * text;
                continue;
            }

            byte[] codes = (byte[])item!;
            for (int i = 0; i < codes.Length; i += font.CodeBytes)
            {
                int code = font.CodeBytes == 2 ? (codes[i] << 8) | codes[i + 1] : codes[i];
                string shown = font.CodeBytes == 1 ? ((char)code).ToString() : font.Unicode.GetValueOrDefault(code, string.Empty);
                Transform place = text * state.Matrix;
                _baseline = place.F;
                _codes.Add(new ShownCode(code, shown, place.E, place.F, state.Mode, font.Name));
                if (!isHidden)
                {
                    _ = _piece.Append(shown);
                }

                text = Transform.Move(font.Widths.GetValueOrDefault(code, font.DefaultWidth) / 1000 * state.Size) * text;
            }
        }
    }

    private FontData GetFont(Dictionary<string, object?> resources, string name)
    {
        Dictionary<string, object?> font = Dictionary(Dictionary(resources["Font"])[name]);
        if (_fonts.TryGetValue(font, out FontData? data))
        {
            return data;
        }

        var widths = new Dictionary<int, double>();
        string baseName = ((Name)font["BaseFont"]!).Value;
        if (font["Subtype"] is not Name { Value: "Type0" })
        {
            int first = (int)(double)font["FirstChar"]!;
            var list = (List<object?>)Get(font["Widths"])!;
            for (int i = 0; i < list.Count; i++)
            {
                widths[first + i] = (double)list[i]!;
            }

            data = new FontData(baseName, 1, widths, 0, []);
        }
        else
        {
            Assert.AreEqual("Identity-H", ((Name)font["Encoding"]!).Value);
            Dictionary<string, object?> descendant = Dictionary(((List<object?>)Get(font["DescendantFonts"])!)[0]);
            List<object?> array = descendant.TryGetValue("W", out object? w) ? (List<object?>)Get(w)! : [];
            for (int i = 0; i < array.Count;)
            {
                int first = (int)(double)array[i]!;
                if (array[i + 1] is List<object?> inner)
                {
                    for (int k = 0; k < inner.Count; k++)
                    {
                        widths[first + k] = (double)inner[k]!;
                    }

                    i += 2;
                }
                else
                {
                    for (int code = first; code <= (int)(double)array[i + 1]!; code++)
                    {
                        widths[code] = (double)array[i + 2]!;
                    }

                    i += 3;
                }
            }

            double normal = descendant.TryGetValue("DW", out object? dw) ? (double)dw! : 1000;
            data = new FontData(baseName, 2, widths, normal, font.TryGetValue("ToUnicode", out object? map) ? ReadMap(((StreamData)Get(map)!).Data) : []);
        }

        _fonts.Add(font, data);
        return data;
    }

    internal static Dictionary<int, string> ReadMap(byte[] cmap)
    {
        var map = new Dictionary<int, string>();
        var reader = new Reader(cmap, 0);
        var operands = new List<object?>();
        while (reader.ReadValue() is var token && token is not EndOfData)
        {
            if (token is not Operator { Value: var name })
            {
                operands.Add(token);
                continue;
            }

            if (name == "endbfchar")
            {
                for (int i = 0; i < operands.Count; i += 2)
                {
                    map.Add(Code(operands[i]), Encoding.BigEndianUnicode.GetString((byte[])operands[i + 1]!));
                }
            }
            else if (name == "endbfrange")
            {
                for (int i = 0; i < operands.Count; i += 3)
                {
                    int first = Code(operands[i]);
                    for (int code = first; code <= Code(operands[i + 1]); code++)
                    {
                        // Only the last byte of the value counts up.
                        byte[] value = [.. (byte[])operands[i + 2]!];
                        value[^1] = checked((byte)(value[^1] + code - first));
                        map.Add(code, Encoding.BigEndianUnicode.GetString(value));
                    }
                }
            }

            operands.Clear();
        }

        return map;

        static int Code(object? value)
        {
            return value is byte[] { Length: 2 } bytes ? (bytes[0] << 8) | bytes[1] : throw new InvalidDataException("A code of the CMap does not have two bytes.");
        }
    }

    private static string DecodeText(byte[] value)
    {
        return value is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(value, 2, value.Length - 2)
            : value is [0xEF, 0xBB, 0xBF, ..] ? Encoding.UTF8.GetString(value, 3, value.Length - 3)
            : Encoding.Latin1.GetString(value);
    }

    private static Transform ToMatrix(List<object?> values)
    {
        double[] v = [.. values.Cast<double>()];
        return new Transform(v[0], v[1], v[2], v[3], v[4], v[5]);
    }

    private Dictionary<string, object?> Dictionary(object? value)
    {
        return (Dictionary<string, object?>)Get(value)!;
    }

    private object? Get(object? value)
    {
        if (value is not Reference { Number: var number })
        {
            return value;
        }

        if (!_objects.TryGetValue(number, out object? result))
        {
            var reader = new Reader(_file, _offsets[number]);
            Assert.AreEqual((double)number, reader.ReadValue());
            _ = reader.ReadValue();
            Assert.AreEqual(new Operator("obj"), reader.ReadValue());
            result = reader.ReadValue();
            if (result is Dictionary<string, object?> dictionary && reader.ReadValue() is Operator { Value: "stream" })
            {
                int start = reader.Position + (_file[reader.Position] == '\r' ? 2 : 1);
                byte[] data = _file.AsSpan(start, (int)(double)Get(dictionary["Length"])!).ToArray();
                if (dictionary.TryGetValue("Filter", out object? filter) && (filter is List<object?> filters ? filters[0] : filter) is Name { Value: "FlateDecode" })
                {
                    using var inflate = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
                    using var decoded = new MemoryStream();
                    inflate.CopyTo(decoded);
                    data = decoded.ToArray();
                }

                result = new StreamData(dictionary, data);
            }

            _objects.Add(number, result);
        }

        return result;
    }

    // The six numbers of a PDF matrix, in double precision so that long runs add up.
    private readonly record struct Transform(double A, double B, double C, double D, double E, double F)
    {
        public static Transform Identity { get; } = new(1, 0, 0, 1, 0, 0);

        public static Transform Move(double x)
        {
            return new Transform(1, 0, 0, 1, x, 0);
        }

        public static Transform operator *(Transform left, Transform right)
        {
            return new Transform(
                (left.A * right.A) + (left.B * right.C),
                (left.A * right.B) + (left.B * right.D),
                (left.C * right.A) + (left.D * right.C),
                (left.C * right.B) + (left.D * right.D),
                (left.E * right.A) + (left.F * right.C) + right.E,
                (left.E * right.B) + (left.F * right.D) + right.F);
        }
    }

    internal sealed record Name(string Value);

    private sealed record Operator(string Value);

    private sealed record Reference(int Number);

    private sealed record EndOfData;

    private sealed record StreamData(Dictionary<string, object?> Dictionary, byte[] Data);

    private sealed record State(Transform Matrix, FontData? Font, double Size, int Mode);

    private sealed record FontData(string Name, int CodeBytes, Dictionary<int, double> Widths, double DefaultWidth, Dictionary<int, string> Unicode);

    // Tokens and objects of ISO 32000-2 section 7.2 and 7.3; a reference is found by looking ahead.
    private sealed class Reader(byte[] data, int position)
    {
        private const string Delimiters = "()<>[]{}/%";

        public int Position { get; private set; } = position;

        public object? ReadValue()
        {
            SkipSpace();
            if (Position >= data.Length)
            {
                return new EndOfData();
            }

            char c = (char)data[Position];
            switch (c)
            {
                case '/':
                    Position++;
                    return new Name(ReadWord());
                case '(':
                    return ReadString();
                case '[':
                    Position++;
                    var list = new List<object?>();
                    while (true)
                    {
                        SkipSpace();
                        if (data[Position] == ']')
                        {
                            Position++;
                            return list;
                        }

                        list.Add(ReadValue());
                    }

                case '<' when data[Position + 1] == '<':
                    Position += 2;
                    var dictionary = new Dictionary<string, object?>();
                    while (true)
                    {
                        SkipSpace();
                        if (data[Position] == '>')
                        {
                            Position += 2;
                            return dictionary;
                        }

                        string key = ((Name)ReadValue()!).Value;
                        dictionary.Add(key, ReadValue());
                    }

                case '<':
                    int end = Array.IndexOf(data, (byte)'>', Position);
                    string hex = Encoding.ASCII.GetString(data, Position + 1, end - Position - 1);
                    Position = end + 1;
                    return Convert.FromHexString(hex.Length % 2 == 0 ? hex : hex + "0");
                default:
                    break;
            }

            string word = ReadWord();
            if (word.Length == 0)
            {
                throw new InvalidDataException("Unexpected '" + c + "' at " + Position.ToString(CultureInfo.InvariantCulture));
            }

            if (!double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !(char.IsAsciiDigit(word[0]) || word[0] is '-' or '+' or '.'))
            {
                return word switch { "true" => true, "false" => false, "null" => null, _ => new Operator(word) };
            }

            int after = Position;
            if (char.IsAsciiDigit(word[0]) && Position + 4 <= data.Length && data.AsSpan(Position, 4).SequenceEqual(" 0 R"u8))
            {
                Position = after + 4;
                return new Reference((int)number);
            }

            return number;
        }

        private byte[] ReadString()
        {
            var result = new List<byte>();
            int depth = 0;
            while (true)
            {
                byte b = data[Position++];
                if (b == '(' && depth++ == 0)
                {
                    continue;
                }

                if (b == ')' && --depth == 0)
                {
                    return [.. result];
                }

                if (b == '\\')
                {
                    b = data[Position++];
                    if (b is >= (byte)'0' and <= (byte)'7')
                    {
                        int value = b - '0';
                        for (int i = 0; i < 2 && data[Position] is >= (byte)'0' and <= (byte)'7'; i++)
                        {
                            value = (value * 8) + data[Position++] - '0';
                        }

                        b = (byte)value;
                    }
                    else
                    {
                        b = b switch { (byte)'n' => (byte)'\n', (byte)'r' => (byte)'\r', (byte)'t' => (byte)'\t', (byte)'b' => (byte)'\b', (byte)'f' => (byte)'\f', _ => b };
                    }
                }

                result.Add(b);
            }
        }

        private string ReadWord()
        {
            int start = Position;
            while (Position < data.Length && data[Position] > ' ' && !Delimiters.Contains((char)data[Position], StringComparison.Ordinal))
            {
                Position++;
            }

            return Encoding.Latin1.GetString(data, start, Position - start);
        }

        private void SkipSpace()
        {
            while (Position < data.Length && (data[Position] <= ' ' || data[Position] == '%'))
            {
                if (data[Position] == '%')
                {
                    while (Position < data.Length && data[Position] != '\n')
                    {
                        Position++;
                    }
                }
                else
                {
                    Position++;
                }
            }
        }
    }
}
