// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The resolution of a color in a theme (spec 04 section 6.9; T04.13.02, TR-CORE-008, FR-CORE-177, FR-CORE-190 to FR-CORE-199, FR-CORE-342):
/// <see cref="ColorResolver.Resolve(ColorSpec, IColorContext)"/> and <see cref="ColorResolver.Explain(ColorSpec, IColorContext)"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Input.</b> The first byte says how many slots the theme has and the second how it treats system colors. The specs follow: one for each slot
/// in the order of <see cref="SchemeColor"/>, then the color that is resolved. A spec is a kind, six bytes of value, and a list of transforms: a
/// count of two bytes (at most 10,000), how many of them are given, and those, five bytes each, which repeat until the count is reached. So a
/// slot refers to a slot, which refers to the next, or back; what the input does not give is zero.
/// </para>
/// <para>
/// <b>What is judged.</b> The resolver throws nothing; the color is finite with every component in [0, 1]; it is the same a second time and the same
/// as the explanation says; the theme is asked for at most one color for each level of recursion; the steps are at most
/// <see cref="MaxSteps"/>; a spec with more transforms than are applied, and a theme that leads back to itself, are reported.
/// </para>
/// </remarks>
internal sealed class ColorResolutionTarget : IFuzzTarget
{
    /// <summary>The most transforms of a spec of the target.</summary>
    internal const int MaxTransforms = 10_000;

    /// <summary>The transforms that are applied for one color: 256 of the color itself, and of the slots of eight levels below it.</summary>
    internal const int MaxSteps = (Levels + 1) * AppliedTransforms;

    private const int Levels = 8;
    private const int AppliedTransforms = 256;

    /// <inheritdoc />
    public string Name => "color-resolution";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        // A plain color, and a slot with a transform.
        new byte[] { 0, 0, 0, 0x44, 0x72, 0xC4, 0, 0, 0, 0, 0, 0 },
        Theme(static slot => Spec(0, [(byte)(slot * 20), 0x72, 0xC4]), Spec(1, [4], (20, 75_000))),
        // Each slot refers to the next: deeper than the resolver goes.
        Theme(static slot => Spec(1, [(byte)(slot + 1)], (20, 90_000), (19, 5_000)), Spec(1, [0], (5, 50_000))),
        // Two slots that refer to each other.
        Theme(static slot => Spec(1, [(byte)(slot ^ 1)]), Spec(1, [4])),
        // 10,000 transforms on every level.
        Theme(static slot => Spec(1, [(byte)(slot + 1)], 10_000, (8, 60_000), (14, 101_000), (27, 0)), Spec(1, [0], 10_000, (0, 99_000), (28, 0), (2, 0))),
        // The other kinds: hsl, scrgb, system, preset, an unknown one.
        Theme(static slot => Spec((byte)(slot % 6), [1, 2, 3, 4, 5, 6]), Spec(3, [0, 40, 80, 120, 160, 200], (9, 21_600_000), (10, -5_400_000))),
        Theme(static slot => Spec(4, [(byte)slot, 1, 9, 9, 9]), Spec(2, [255, 0, 128, 0, 1, 0], (6, int.MinValue), (7, int.MaxValue))),
    ];

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } = ["\u0001\u0004", "\u0001\u0010", "\u0027\u0010", "\u0001\u0000\u0001"];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var reader = new SpecReader(input);
        int slots = reader.Byte() % (ColorTokens.SchemeColorCount + 1);
        var context = new FuzzedTheme(slots, reader.Byte());
        for (int i = 0; i < slots; i++)
        {
            context.Add(reader.Spec());
        }

        ColorSpec spec = reader.Spec();
        ColorF color = ColorResolver.Resolve(spec, context);
        int asked = context.Asked;
        if (asked > Levels + 1)
        {
            throw Invariant($"Resolving asks the theme for {asked} colors, more than {Levels + 1} (FR-CORE-192).");
        }

        foreach (float component in (ReadOnlySpan<float>)[color.R, color.G, color.B, color.A])
        {
            if (component is not (>= 0f and <= 1f))
            {
                throw Invariant($"The color {color} is not in [0, 1].");
            }
        }

        if (ColorResolver.Resolve(spec, context) != color)
        {
            throw Invariant($"Resolving the same color twice gives {color} and another color (FR-CORE-197).");
        }

        ColorResolution explained = ColorResolver.Explain(spec, context);
        if (explained.Color != color)
        {
            throw Invariant($"The color is {color} and its explanation ends in {explained.Color} (FR-CORE-196).");
        }

        int applied = explained.Steps.Count(static step => !step.IsBase);
        if (applied > MaxSteps)
        {
            throw Invariant($"Resolving applies {applied} transforms, more than {MaxSteps} (FR-CORE-342).");
        }

        if (spec.Transforms.Count > AppliedTransforms && !Raised(explained, "PS0407"))
        {
            throw Invariant($"{spec.Transforms.Count} transforms are not reported with PS0407 (FR-CORE-177).");
        }

        if (context.LeadsBack(spec) && !Raised(explained, "PS0401"))
        {
            throw new ColorInvariantException("A theme color that leads back to itself is not reported with PS0401 (FR-CORE-192).");
        }

        string codes = string.Join('|', explained.DiagnosticCodes.Select(static code => code.ToString()));
        return new FuzzRunResult(applied + 1, codes.Length == 0 ? TextInput.Ok : codes, string.Create(CultureInfo.InvariantCulture, $"{color.R:R} {color.G:R} {color.B:R} {color.A:R} {applied} {codes}"));
    }

    private static bool Raised(ColorResolution resolution, string code)
    {
        return resolution.DiagnosticCodes.Any(raised => string.Equals(raised.ToString(), code, StringComparison.Ordinal));
    }

    private static ColorInvariantException Invariant(FormattableString message)
    {
        return new ColorInvariantException(message.ToString(CultureInfo.InvariantCulture));
    }

    // A seed with a color for every slot.
    private static byte[] Theme(Func<int, byte[]> slot, byte[] spec)
    {
        return [(byte)ColorTokens.SchemeColorCount, 0, .. Enumerable.Range(0, ColorTokens.SchemeColorCount).SelectMany(slot), .. spec];
    }

    private static byte[] Spec(byte kind, byte[] value, params (byte Kind, int Value)[] transforms)
    {
        return Spec(kind, value, transforms.Length, transforms);
    }

    private static byte[] Spec(byte kind, byte[] value, int count, params (byte Kind, int Value)[] transforms)
    {
        byte[] bytes = new byte[10 + (5 * transforms.Length)];
        bytes[0] = kind;
        value.CopyTo(bytes, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(7), (ushort)count);
        bytes[9] = (byte)transforms.Length;
        for (int i = 0; i < transforms.Length; i++)
        {
            bytes[10 + (5 * i)] = transforms[i].Kind;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(11 + (5 * i)), transforms[i].Value);
        }

        return bytes;
    }

    // Reads the numbers of the input; after its end every byte is zero.
    private ref struct SpecReader(ReadOnlySpan<byte> input)
    {
        private const int Kinds = 7;

        private ReadOnlySpan<byte> _rest = input;

        public byte Byte()
        {
            if (_rest.IsEmpty)
            {
                return 0;
            }

            byte value = _rest[0];
            _rest = _rest[1..];
            return value;
        }

        public ColorSpec Spec()
        {
            int kind = Byte() % Kinds;
            Span<byte> value = stackalloc byte[6];
            foreach (ref byte part in value)
            {
                part = Byte();
            }

            ColorSpec color = kind switch
            {
                0 => ColorSpec.FromSrgb(value[0], value[1], value[2]),
                1 => ColorSpec.FromScheme((SchemeColor)(value[0] % ColorTokens.SchemeColorCount)),
                2 => ColorSpec.FromScRgb(Fraction(value), Fraction(value[2..]), Fraction(value[4..])),
                3 => ColorSpec.FromHsl(new Angle(BinaryPrimitives.ReadInt16LittleEndian(value) * Angle.UnitsPerDegree), Fraction(value[2..]), Fraction(value[4..])),
                4 => ColorSpec.FromSystem((SystemColor)(value[0] % ColorTokens.SystemColorCount), value[1] % 2 == 0 ? null : new Rgb24(value[2], value[3], value[4])),
                5 => ColorSpec.FromPreset((PresetColor)(value[0] % (int)PresetColor.Unknown)),
                _ => ColorSpec.FromUnknown("token"),
            };
            int count = (Byte() | (Byte() << 8)) % (MaxTransforms + 1);
            var given = new ColorTransform[Byte()];
            for (int i = 0; i < given.Length; i++)
            {
                int transform = Byte();
                Span<byte> number = [Byte(), Byte(), Byte(), Byte()];
                given[i] = new ColorTransform((ColorTransformKind)(transform % 32), BinaryPrimitives.ReadInt32LittleEndian(number));
            }

            return count == 0 || given.Length == 0 ? color : color.WithTransforms(Enumerable.Range(0, count).Select(i => given[i % given.Length]));
        }

        // From -327.68% to 327.67%: in and out of the range of a component.
        private static Ratio Fraction(ReadOnlySpan<byte> value)
        {
            return new Ratio(BinaryPrimitives.ReadInt16LittleEndian(value) * 10);
        }
    }

    /// <summary>A theme from the input.</summary>
    private sealed class FuzzedTheme(int count, byte policy) : IColorContext
    {
        private readonly List<ColorSpec> _slots = new(count);

        /// <summary>Gets how often a color was asked for.</summary>
        public int Asked { get; private set; }

        /// <inheritdoc />
        public SystemColorPolicy SystemColors { get; } = policy % 2 == 0 ? SystemColorPolicy.Default : SystemColorPolicy.Default with { PreferLastColor = !SystemColorPolicy.Default.PreferLastColor };

        public void Add(ColorSpec spec)
        {
            _slots.Add(spec);
        }

        /// <inheritdoc />
        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            Asked++;
            return Find(slot);
        }

        /// <summary>Follows the slots from a color, and says whether they lead to one that was there before.</summary>
        /// <param name="spec">The color.</param>
        /// <returns><see langword="true"/> for a cycle.</returns>
        public bool LeadsBack(ColorSpec spec)
        {
            var seen = new HashSet<SchemeColor>();
            ColorSpec? current = spec;
            while (current is { Kind: ColorKind.Scheme })
            {
                if (!seen.Add(current.Scheme))
                {
                    return true;
                }

                current = Find(current.Scheme);
            }

            return false;
        }

        private ColorSpec? Find(SchemeColor slot)
        {
            return (int)slot < _slots.Count ? _slots[(int)slot] : null;
        }
    }

    private sealed class ColorInvariantException(string message) : InvalidOperationException(message);
}
