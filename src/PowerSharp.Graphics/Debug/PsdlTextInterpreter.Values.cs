// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Debug;

// The values of the text format (docs/formats/psdl-text.md sections 2 to 5.2): numbers, integers, strings, colors, points, rectangles,
// matrices, enumeration names, blob references, byte strings and the names of resources.
internal sealed partial class PsdlTextInterpreter
{
    private static readonly PageKind[] s_pageKinds = Enum.GetValues<PageKind>();
    private static readonly FillRule[] s_fillRules = Enum.GetValues<FillRule>();
    private static readonly StrokeCap[] s_strokeCaps = Enum.GetValues<StrokeCap>();
    private static readonly StrokeJoin[] s_strokeJoins = Enum.GetValues<StrokeJoin>();
    private static readonly ExtendMode[] s_extendModes = Enum.GetValues<ExtendMode>();
    private static readonly GradientSpace[] s_gradientSpaces = Enum.GetValues<GradientSpace>();
    private static readonly AlphaInterpolation[] s_alphaInterpolations = Enum.GetValues<AlphaInterpolation>();
    private static readonly ImageTileMode[] s_imageTileModes = Enum.GetValues<ImageTileMode>();
    private static readonly ImageAlignment[] s_imageAlignments = Enum.GetValues<ImageAlignment>();
    private static readonly EffectAlignment[] s_effectAlignments = Enum.GetValues<EffectAlignment>();
    private static readonly ImageInterpolation[] s_imageInterpolations = Enum.GetValues<ImageInterpolation>();
    private static readonly ImageFormat[] s_imageFormats = Enum.GetValues<ImageFormat>();
    private static readonly ImageColorSpace[] s_imageColorSpaces = Enum.GetValues<ImageColorSpace>();
    private static readonly BlendMode[] s_blendModes = Enum.GetValues<BlendMode>();
    private static readonly CompositeOperator[] s_compositeOperators = Enum.GetValues<CompositeOperator>();
    private static readonly Commands.ArtifactKind[] s_artifactKinds = Enum.GetValues<Commands.ArtifactKind>();
    private static readonly GlyphOrientation[] s_glyphOrientations = Enum.GetValues<GlyphOrientation>();
    private static readonly FontFaceStyle[] s_fontFaceStyles = Enum.GetValues<FontFaceStyle>();
    private static readonly FontFaceStretch[] s_fontFaceStretches = Enum.GetValues<FontFaceStretch>();

    // ------------------------------------------------------------------ numbers and integers

    private float ReadNumber()
    {
        return NumberOf(Next());
    }

    private float NumberOf(PsdlToken token)
    {
        if (token.Kind != PsdlTokenKind.Word)
        {
            throw Fail(token, "expected a number, found " + Describe(token));
        }

        if (!PsdlNumberReader.TryReadNumber(_lex.Span(token), out float value, out string? problem))
        {
            throw Fail(token, problem ?? "not a number");
        }

        return value;
    }

    private long IntegerOf(PsdlToken token)
    {
        if (token.Kind != PsdlTokenKind.Word)
        {
            throw Fail(token, "expected an integer, found " + Describe(token));
        }

        if (!PsdlNumberReader.TryReadInteger(_lex.Span(token), out long value, out string? problem))
        {
            throw Fail(token, problem ?? "not an integer");
        }

        return value;
    }

    private int ReadInt32(int minimum, int maximum, string what)
    {
        PsdlToken token = Next();
        long value = IntegerOf(token);
        if (value < minimum || value > maximum)
        {
            throw Fail(token, string.Create(CultureInfo.InvariantCulture, $"the {what} {value} is outside the range {minimum} to {maximum}"));
        }

        return (int)value;
    }

    // Tells whether the next token can start a number: a digit or a minus sign (keywords start with a letter).
    private bool PeekIsNumber()
    {
        PsdlToken token = Peek();
        if (token.Kind != PsdlTokenKind.Word)
        {
            return false;
        }

        char first = _lex.Span(token)[0];
        return char.IsAsciiDigit(first) || first == '-';
    }

    // ------------------------------------------------------------------ punctuation, strings and booleans

    private void ExpectPunct(char expected)
    {
        PsdlToken token = Next();
        if (token.Kind != PsdlTokenKind.Punct || _lex.Span(token)[0] != expected)
        {
            throw Fail(token, "expected '" + expected + "', found " + Describe(token));
        }
    }

    private bool PeekPunct(char expected)
    {
        PsdlToken token = Peek();
        return token.Kind == PsdlTokenKind.Punct && _lex.Span(token)[0] == expected;
    }

    private string ReadString()
    {
        PsdlToken token = Next();
        if (token.Kind != PsdlTokenKind.String)
        {
            throw Fail(token, "expected a string in double quotes, found " + Describe(token));
        }

        return _lex.StringValue(token);
    }

    private bool ReadBool()
    {
        PsdlToken token = Next();
        if (IsWord(token, "true"))
        {
            return true;
        }

        if (IsWord(token, "false"))
        {
            return false;
        }

        throw Fail(token, "expected 'true' or 'false', found " + Describe(token));
    }

    // ------------------------------------------------------------------ enumerations

    private TEnum ReadEnum<TEnum>(TEnum[] values, Func<TEnum, string> nameOf, string what)
        where TEnum : struct, Enum
    {
        PsdlToken token = Next();
        if (token.Kind == PsdlTokenKind.Word)
        {
            ReadOnlySpan<char> word = _lex.Span(token);
            foreach (TEnum value in values)
            {
                if (word.SequenceEqual(nameOf(value)))
                {
                    return value;
                }
            }
        }

        var names = new List<string>(values.Length);
        foreach (TEnum value in values)
        {
            names.Add(nameOf(value));
        }

        throw Fail(token, "unknown " + what + " " + Describe(token) + "; expected one of " + string.Join(", ", names));
    }

    // ------------------------------------------------------------------ colors, points, rectangles, matrices

    private ColorF ReadColor()
    {
        PsdlToken token = Next();
        if (token.Kind == PsdlTokenKind.Word)
        {
            ReadOnlySpan<char> word = _lex.Span(token);
            if (word.SequenceEqual("rgba"))
            {
                ExpectPunct('(');
                float red = ReadNumber();
                float green = ReadNumber();
                float blue = ReadNumber();
                float alpha = ReadNumber();
                ExpectPunct(')');
                return new ColorF(red, green, blue, alpha);
            }

            if (word[0] == '#')
            {
                return HexColorOf(token);
            }
        }

        throw Fail(token, "expected a color (rgba(r g b a) or #rrggbb), found " + Describe(token));
    }

    // #rrggbb or #rrggbbaa: every byte is divided by 255 and rounded like any number (section 5.2).
    private ColorF HexColorOf(PsdlToken token)
    {
        ReadOnlySpan<char> word = _lex.Span(token);
        ReadOnlySpan<char> digits = word[1..];
        if (digits.Length != 6 && digits.Length != 8)
        {
            throw Fail(token, "a hex color has 6 or 8 hexadecimal digits after '#'");
        }

        for (int i = 0; i < digits.Length; i++)
        {
            if (!char.IsAsciiHexDigit(digits[i]))
            {
                throw new DisplayListTextException("a hex color holds hexadecimal digits only", token.Line, token.Column + 1 + i);
            }
        }

        float red = HexComponent(digits, 0);
        float green = HexComponent(digits, 2);
        float blue = HexComponent(digits, 4);
        float alpha = digits.Length == 8 ? HexComponent(digits, 6) : 1f;
        return new ColorF(red, green, blue, alpha);
    }

    private static float HexComponent(ReadOnlySpan<char> digits, int index)
    {
        int value = (PsdlLexer.HexValue(digits[index]) << 4) | PsdlLexer.HexValue(digits[index + 1]);
        return PsdlNumberReader.Quantize(value / 255.0);
    }

    private PointF ReadPoint()
    {
        ExpectPunct('(');
        float x = ReadNumber();
        float y = ReadNumber();
        ExpectPunct(')');
        return new PointF(x, y);
    }

    private RectangleF ReadRect()
    {
        ExpectPunct('(');
        float x = ReadNumber();
        float y = ReadNumber();
        float width = ReadNumber();
        float height = ReadNumber();
        ExpectPunct(')');
        return new RectangleF(x, y, width, height);
    }

    private Matrix3x2 ReadMatrix()
    {
        ExpectPunct('[');
        float m11 = ReadNumber();
        float m12 = ReadNumber();
        float m21 = ReadNumber();
        float m22 = ReadNumber();
        float m31 = ReadNumber();
        float m32 = ReadNumber();
        ExpectPunct(']');
        return new Matrix3x2(m11, m12, m21, m22, m31, m32);
    }

    private Vector2 ReadVector()
    {
        float x = ReadNumber();
        float y = ReadNumber();
        return new Vector2(x, y);
    }

    // ------------------------------------------------------------------ blob references and byte strings

    // A digest (sha256: and 64 hexadecimal digits) or, for a hand-written scene, @name that the caller's lookup resolves (section 7).
    private BlobId ReadBlob()
    {
        PsdlToken token = Next();
        if (token.Kind == PsdlTokenKind.Word)
        {
            ReadOnlySpan<char> word = _lex.Span(token);
            if (word.StartsWith("sha256:", StringComparison.Ordinal))
            {
                return DigestOf(token);
            }

            if (word[0] == '@')
            {
                return BlobNamed(token);
            }
        }

        throw Fail(token, "expected a blob reference (sha256: and 64 hexadecimal digits, or @name), found " + Describe(token));
    }

    private BlobId DigestOf(PsdlToken token)
    {
        if (!BlobId.TryParse(_lex.Span(token)["sha256:".Length..], out BlobId id))
        {
            throw Fail(token, "a digest is 'sha256:' followed by 64 hexadecimal digits");
        }

        return id;
    }

    private BlobId BlobNamed(PsdlToken token)
    {
        ReadOnlySpan<char> name = _lex.Span(token)[1..];
        if (name.IsEmpty)
        {
            throw Fail(token, "a blob name needs at least one character after '@'");
        }

        foreach (char c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
            {
                throw Fail(token, "a blob name holds letters, digits and underscores only");
            }
        }

        if (_blobs is null)
        {
            throw Fail(token, "the blob reference '@" + new string(name) + "' needs a blob lookup, and the caller gave none");
        }

        BlobId? id = _blobs(new string(name));
        if (id is not { } found)
        {
            throw Fail(token, "the blob lookup does not know the name '@" + new string(name) + "'");
        }

        return found;
    }

    private byte[] ReadDigestBytes()
    {
        PsdlToken token = Next();
        if (token.Kind != PsdlTokenKind.Word || !_lex.Span(token).StartsWith("sha256:", StringComparison.Ordinal))
        {
            throw Fail(token, "expected a digest ('sha256:' and 64 hexadecimal digits), found " + Describe(token));
        }

        return DigestOf(token).ToByteArray();
    }

    // hex: and an even number of hexadecimal digits, either case.
    private byte[] ReadBytes()
    {
        PsdlToken token = Next();
        if (token.Kind != PsdlTokenKind.Word || !_lex.Span(token).StartsWith("hex:", StringComparison.Ordinal))
        {
            throw Fail(token, "expected a byte string ('hex:' and an even number of hexadecimal digits), found " + Describe(token));
        }

        ReadOnlySpan<char> digits = _lex.Span(token)["hex:".Length..];
        if (digits.Length % 2 != 0)
        {
            throw Fail(token, "a byte string has an even number of hexadecimal digits");
        }

        byte[] bytes = new byte[digits.Length / 2];
        for (int i = 0; i < digits.Length; i++)
        {
            if (!char.IsAsciiHexDigit(digits[i]))
            {
                throw new DisplayListTextException("a byte string holds hexadecimal digits only", token.Line, token.Column + "hex:".Length + i);
            }
        }

        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)((PsdlLexer.HexValue(digits[2 * i]) << 4) | PsdlLexer.HexValue(digits[(2 * i) + 1]));
        }

        return bytes;
    }

    // ------------------------------------------------------------------ names of resources

    private PathId ReadPathName()
    {
        return ReadNamed(_paths, NameKind.Path, "a path name", "path1");
    }

    private PaintId ReadPaintName()
    {
        return ReadNamed(_paints, NameKind.Paint, "a paint name", "paint1");
    }

    private StrokeId ReadStrokeName()
    {
        return ReadNamed(_strokes, NameKind.Stroke, "a stroke name", "stroke1");
    }

    private ImageId ReadImageName()
    {
        return ReadNamed(_images, NameKind.Image, "an image name", "img1");
    }

    private SubListId ReadSubListName()
    {
        return ReadNamed(_subLists, NameKind.Sub, "a sub-list name", "sub1");
    }

    private GlyphRunId ReadRunName()
    {
        return ReadNamed(_runs, NameKind.Run, "a glyph-run name", "run1");
    }

    private IFontFaceRef ReadFaceName()
    {
        return ReadNamed(_fontFaces, NameKind.Face, "a face name", "face1");
    }

    // The fill-overlay clauses are written "FillOverlay paint1 blend ..." (the name itself) and described as "paint" and a name in the
    // grammar; both are read, so a hand-written "paint paint1" is accepted too.
    private PaintId ReadOverlayPaintName()
    {
        if (IsWord(Peek(), "paint"))
        {
            Next();
        }

        return ReadPaintName();
    }

    private T ReadNamed<T>(Dictionary<string, T> table, NameKind kind, string what, string example)
    {
        PsdlToken token = Next();
        if (token.Kind != PsdlTokenKind.Word || !TryClassifyName(_lex.Span(token), out NameKind found) || found != kind)
        {
            throw Fail(token, "expected " + what + " (for example " + example + "), found " + Describe(token));
        }

        string name = Text(token);
        if (!table.TryGetValue(name, out T? value))
        {
            throw Fail(token, "'" + name + "' is not defined; define it on an earlier line");
        }

        return value;
    }

    // ------------------------------------------------------------------ clauses

    // Reads the next clause keyword of a construct when it is one of the keywords and has not been read yet. A keyword that was read
    // already is left for the enclosing construct, which is how "blend" of a fill-overlay effect and "blend" of its layer are told apart.
    private bool NextParam(ref int seen, out int which, params ReadOnlySpan<string> keywords)
    {
        which = -1;
        PsdlToken token = Peek();
        if (token.Kind != PsdlTokenKind.Word)
        {
            return false;
        }

        ReadOnlySpan<char> word = _lex.Span(token);
        for (int i = 0; i < keywords.Length; i++)
        {
            if (word.SequenceEqual(keywords[i]))
            {
                which = i;
                break;
            }
        }

        if (which < 0 || (seen & (1 << which)) != 0)
        {
            which = -1;
            return false;
        }

        Next();
        seen |= 1 << which;
        return true;
    }

    // Requires that a clause was given, for a construct whose constructor has no default for it.
    private void RequireParam(int seen, int which, PsdlToken construct, string keyword)
    {
        if ((seen & (1 << which)) == 0)
        {
            throw Fail(construct, Describe(construct) + " needs the clause '" + keyword + "'");
        }
    }

    private static Matrix3x2? NullIfIdentity(Matrix3x2? transform)
    {
        return transform;
    }
}
