// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// A team-authored synthetic font face that draws every glyph as a box, for tests and conformance scenes that need glyph
/// geometry without font licensing concerns (T03.07.01, FR-DLS-061).
/// </summary>
/// <remarks>
/// <para>
/// Every glyph from 0 to <see cref="GlyphCountValue"/> - 1 has the same box, <see cref="BoxLeft"/> to <see cref="BoxRight"/>
/// in x and 0 to <see cref="BoxTop"/> in y, on a uniform advance of <see cref="AdvanceEm"/>. Glyph n differs from the others by
/// a notch pattern in its top edge: the top edge is divided into <see cref="NotchSlots"/> equal slots, and bit 15 (the most
/// significant) of n is the leftmost slot and bit 0 the rightmost. A set bit cuts a dent of <see cref="NotchDepth"/> into the
/// slot, so neighbouring set bits join into one wider dent. The dents lie inside the box, so every glyph has the same bounds,
/// and <see cref="TryDecodeGlyphId(Path, out uint)"/> reads the glyph ID back from an outline, which lets a test prove which
/// glyph a backend drew.
/// </para>
/// <para>
/// The outline runs counter-clockwise (y up) from the bottom-left corner. All numbers are exact in the sense that they are
/// computed in one place, so outlines are bit-identical on every machine.
/// </para>
/// <para>
/// <see cref="Program"/> is a marker blob of format <see cref="FontProgramFormat.TrueType"/>, not a parsable font: it makes
/// the identity hash differ per family, weight and style, and gives embedding code something to count and hash. Tests that
/// parse an embedded font need a real font and must not use this face.
/// </para>
/// </remarks>
public sealed class BoxGlyphFontFace : IFontFaceRef
{
    /// <summary>The number of glyphs, 65536; glyph IDs are the 16-bit values 0 to 65535.</summary>
    public const int GlyphCountValue = 65536;

    /// <summary>The number of notch slots in the top edge, one per bit of a 16-bit glyph ID.</summary>
    public const int NotchSlots = 16;

    /// <summary>The advance of every glyph in horizontal text, in em units: 0.6.</summary>
    public const float AdvanceEm = 0.6f;

    /// <summary>The advance of every glyph in vertical text, in em units: 1.</summary>
    public const float VerticalAdvanceEm = 1f;

    /// <summary>The x of the left side of the box, in em units: 0.05.</summary>
    public const float BoxLeft = 0.05f;

    /// <summary>The x of the right side of the box, in em units: 0.55.</summary>
    public const float BoxRight = 0.55f;

    /// <summary>The y of the bottom side of the box on the baseline: 0.</summary>
    public const float BoxBottom = 0f;

    /// <summary>The y of the top side of the box, in em units: 0.7.</summary>
    public const float BoxTop = 0.7f;

    /// <summary>The depth of a notch, in em units: 0.1.</summary>
    public const float NotchDepth = 0.1f;

    /// <summary>The default family name, <c>PowerSharp Box Glyph</c>.</summary>
    public const string DefaultFamily = "PowerSharp Box Glyph";

    // The number of design units per em that the face reports; every coordinate is a multiple of 1/1000 em except the notch
    // slot width, which is a power-of-two fraction of the box width.
    private const int UnitsPerEmValue = 1000;

    // The tolerance with which TryDecodeGlyphId compares coordinates.
    private const float DecodeTolerance = 1e-4f;

    private static readonly float s_slotWidth = (BoxRight - BoxLeft) / NotchSlots;

    private readonly FontProgram _program;

    /// <summary>Creates a box-glyph face.</summary>
    /// <param name="family">The family name; not empty. Faces with different families have different identities.</param>
    /// <param name="weight">The weight of the identity, 1 to 1000; it does not change the outlines.</param>
    /// <param name="style">The style of the identity; it does not change the outlines.</param>
    /// <param name="faceIndex">The face index of the identity, 0 or more.</param>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="family"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The weight, style or face index is out of range.</exception>
    public BoxGlyphFontFace(string family = DefaultFamily, int weight = FontFaceIdentity.RegularWeight, FontFaceStyle style = FontFaceStyle.Normal, int faceIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(family);
        string marker = string.Create(CultureInfo.InvariantCulture, $"PowerSharp box-glyph test face v1\n{family}\n{weight}\n{(int)style}\n{faceIndex}\n");
        _program = FontProgram.Create(FontProgramFormat.TrueType, Encoding.UTF8.GetBytes(marker));
        Identity = FontFaceIdentity.ForProgram(family, weight, FontFaceStretch.Normal, style, faceIndex, _program);
    }

    /// <summary>Gets a shared face with the default identity.</summary>
    public static BoxGlyphFontFace Default { get; } = new BoxGlyphFontFace();

    /// <inheritdoc />
    public FontFaceIdentity Identity { get; }

    /// <inheritdoc />
    public int UnitsPerEm => UnitsPerEmValue;

    /// <inheritdoc />
    public int GlyphCount => GlyphCountValue;

    /// <inheritdoc />
    public FontFaceMetrics Metrics { get; } = new FontFaceMetrics(0.8f, -0.2f, 0.1f, 0.5f, -0.5f, 0f);

    /// <inheritdoc />
    public FontProgram Program => _program;

    /// <inheritdoc />
    public Path GetOutline(uint glyphId)
    {
        RequireGlyph(glyphId);

        var builder = new PathBuilder();
        builder.MoveTo(new Vector2(BoxLeft, BoxBottom));
        builder.LineTo(new Vector2(BoxRight, BoxBottom));
        builder.LineTo(new Vector2(BoxRight, BoxTop));

        // Walk the top edge from right to left, one run of equal bits at a time: slot 15 (bit 0) is the rightmost.
        float y = BoxTop;
        int slot = NotchSlots - 1;
        while (slot >= 0)
        {
            bool set = IsSet(glyphId, slot);
            int runEnd = slot;
            while (runEnd > 0 && IsSet(glyphId, runEnd - 1) == set)
            {
                runEnd--;
            }

            float level = set ? BoxTop - NotchDepth : BoxTop;
            float xStart = SlotRight(slot);
            if (level != y)
            {
                builder.LineTo(new Vector2(xStart, level));
                y = level;
            }

            builder.LineTo(new Vector2(SlotLeft(runEnd), level));
            slot = runEnd - 1;
        }

        if (y != BoxTop)
        {
            builder.LineTo(new Vector2(BoxLeft, BoxTop));
        }

        builder.Close();
        return builder.ToPath();
    }

    /// <inheritdoc />
    public float GetHorizontalAdvance(uint glyphId)
    {
        RequireGlyph(glyphId);
        return AdvanceEm;
    }

    /// <inheritdoc />
    public float GetVerticalAdvance(uint glyphId)
    {
        RequireGlyph(glyphId);
        return VerticalAdvanceEm;
    }

    /// <summary>Reads the glyph ID back from the notch pattern of an outline made by <see cref="GetOutline(uint)"/>.</summary>
    /// <param name="outline">An outline in em units, as returned by any <see cref="BoxGlyphFontFace"/>.</param>
    /// <param name="glyphId">The glyph ID the notches encode, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the outline has the box of this face (its bounds are those of the box) and the notches could
    /// be read; <see langword="false"/> for any other outline.
    /// </returns>
    public static bool TryDecodeGlyphId(Path outline, out uint glyphId)
    {
        ArgumentNullException.ThrowIfNull(outline);
        glyphId = 0;
        if (outline.SubpathCount != 1 || outline.PointCount < 4)
        {
            return false;
        }

        ReadOnlySpan<Vector2> points = outline.Points;
        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        foreach (Vector2 p in points)
        {
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }

        if (!Near(minX, BoxLeft) || !Near(maxX, BoxRight) || !Near(minY, BoxBottom) || !Near(maxY, BoxTop))
        {
            return false;
        }

        // A slot is notched when a horizontal segment at the notch floor spans its center. The outline is built from the
        // verbs MoveTo, LineTo and Close, so consecutive points are the segments.
        uint decoded = 0;
        float floor = BoxTop - NotchDepth;
        for (int slot = 0; slot < NotchSlots; slot++)
        {
            float center = (SlotLeft(slot) + SlotRight(slot)) / 2f;
            for (int i = 0; i + 1 < points.Length; i++)
            {
                Vector2 a = points[i];
                Vector2 b = points[i + 1];
                if (Near(a.Y, floor) && Near(b.Y, floor) && Math.Min(a.X, b.X) <= center && center <= Math.Max(a.X, b.X))
                {
                    decoded |= 1u << (NotchSlots - 1 - slot);
                    break;
                }
            }
        }

        glyphId = decoded;
        return true;
    }

    private static bool IsSet(uint glyphId, int slot)
    {
        return ((glyphId >> (NotchSlots - 1 - slot)) & 1u) != 0;
    }

    private static float SlotLeft(int slot)
    {
        return BoxLeft + (slot * s_slotWidth);
    }

    private static float SlotRight(int slot)
    {
        return slot == NotchSlots - 1 ? BoxRight : BoxLeft + ((slot + 1) * s_slotWidth);
    }

    private static bool Near(float a, float b)
    {
        return Math.Abs(a - b) <= DecodeTolerance;
    }

    private static void RequireGlyph(uint glyphId)
    {
        if (glyphId >= GlyphCountValue)
        {
            throw new ArgumentOutOfRangeException(nameof(glyphId), glyphId, "The glyph ID must be less than the glyph count of 65536.");
        }
    }
}
