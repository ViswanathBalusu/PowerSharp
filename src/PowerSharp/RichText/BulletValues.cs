// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

// The four bullet groups of a paragraph (FR-TXT-060, section 6.1.3 of spec 11): colour, size, typeface and kind. Each group is
// a closed hierarchy (IR-TXT-002): the base constructors are not accessible outside the assembly, so a switch expression over
// the nested records is exhaustive. A group that a paragraph does not declare is null and inherits as a whole.

/// <summary>
/// What a mapper keeps inside a <see cref="Bullet.Picture"/> (its <c>FormatState</c>) can name images besides the bullet image; a clone for another presentation translates them.
/// </summary>
internal interface IPictureFormatState
{
    /// <summary>Gives the state for a copy that draws the images that <paramref name="map"/> gives.</summary>
    /// <param name="map">The translation; an image without counterpart maps onto <see langword="null"/>.</param>
    /// <returns>The state of the copy.</returns>
    object MapImages(Func<ImageReference, ImageReference?> map);
}

/// <summary>
/// The kind of a bullet (<c>a:buNone</c>, <c>a:buChar</c>, <c>a:buAutoNum</c>, <c>a:buBlip</c>; spec 11 FR-TXT-060 to FR-TXT-063,
/// SR-TXT-060 to SR-TXT-063). The hierarchy is closed: <see cref="None"/>, <see cref="Character"/>, <see cref="AutoNumber"/> and
/// <see cref="Picture"/>.
/// </summary>
[ModelHierarchy]
public abstract record Bullet
{
    private protected Bullet()
    {
    }

    /// <summary>No bullet (<c>a:buNone</c>).</summary>
    public sealed record None : Bullet;

    /// <summary>A bullet that draws a character (<c>a:buChar</c>).</summary>
    public sealed record Character : Bullet
    {
        private readonly string _char;

        /// <summary>Initializes a character bullet.</summary>
        /// <param name="value">The bullet text. One grapheme cluster is recommended; any non-empty text is kept and round-trips unchanged (FR-TXT-061).</param>
        /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="value"/> is empty, contains a character that XML 1.0 does not allow, or contains an unpaired surrogate.</exception>
        public Character(string value)
        {
            _char = Check(value, nameof(value));
        }

        /// <summary>Gets the bullet text (<c>a:buChar@char</c>).</summary>
        /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">The value assigned is empty or not valid XML text.</exception>
#pragma warning disable CA1720 // The property is named Char by spec 11 section 3.3 (Bullet.Character(string Char)) and maps to a:buChar@char.
        public string Char
        {
            get => _char;
            init => _char = Check(value, nameof(Char));
        }
#pragma warning restore CA1720

        /// <summary>Deconstructs the bullet into its text.</summary>
        /// <param name="value">The bullet text.</param>
        public void Deconstruct(out string value)
        {
            value = _char;
        }

        private static string Check(string value, string paramName)
        {
            ArgumentNullException.ThrowIfNull(value, paramName);
            if (value.Length == 0)
            {
                throw new ArgumentException("A bullet character cannot be empty.", paramName);
            }

            if (TextValueChecks.FindInvalidXmlCharacter(value) >= 0)
            {
                throw new ArgumentException("A bullet character must be valid XML 1.0 text without unpaired surrogates.", paramName);
            }

            return value;
        }
    }

    /// <summary>
    /// An automatic number (<c>a:buAutoNum</c>). When <see cref="Scheme"/> is <see cref="AutoNumberScheme.Unknown"/>, the bullet
    /// numbers like <see cref="AutoNumberScheme.ArabicPeriod"/> and <see cref="RawToken"/> keeps the token for the writer
    /// (FR-TXT-070).
    /// </summary>
    public sealed record AutoNumber : Bullet
    {
        private readonly int _startAt = TextValueChecks.MinStartAt;

        /// <summary>Initializes an automatic number.</summary>
        /// <param name="scheme">The numbering scheme.</param>
        /// <param name="startAt">The number of the first paragraph of a sequence, from 1 to 32767.</param>
        /// <param name="rawToken">The token of an unknown scheme; required exactly when <paramref name="scheme"/> is <see cref="AutoNumberScheme.Unknown"/>.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="scheme"/> is not a member, or <paramref name="startAt"/> is outside 1 to 32767.</exception>
        /// <exception cref="ArgumentException"><paramref name="rawToken"/> is missing for an unknown scheme, or given for a known one.</exception>
        public AutoNumber(AutoNumberScheme scheme, int startAt = 1, string? rawToken = null)
        {
            TextValueChecks.CheckToken(TextTokens.AutoNumber.IsKnown(scheme), scheme == AutoNumberScheme.Unknown, rawToken, nameof(scheme), nameof(rawToken));
            _startAt = CheckStartAt(startAt, nameof(startAt));
            Scheme = scheme;
            RawToken = rawToken;
        }

        /// <summary>Gets the numbering scheme (<c>a:buAutoNum@type</c>).</summary>
        public AutoNumberScheme Scheme { get; }

        /// <summary>Gets the number of the first paragraph of a sequence (<c>a:buAutoNum@startAt</c>), from 1 to 32767.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is outside 1 to 32767.</exception>
        public int StartAt
        {
            get => _startAt;
            init => _startAt = CheckStartAt(value, nameof(StartAt));
        }

        /// <summary>Gets the token of an unknown <see cref="Scheme"/>, or <see langword="null"/> for a schema scheme.</summary>
        public string? RawToken { get; }

        private static int CheckStartAt(int value, string paramName)
        {
            if (value < TextValueChecks.MinStartAt || value > TextValueChecks.MaxStartAt)
            {
                throw new ArgumentOutOfRangeException(paramName, value, "The first number of an automatic sequence must be from 1 to 32767.");
            }

            return value;
        }
    }

    /// <summary>
    /// A picture bullet (<c>a:buBlip</c>): the bullet draws an image of the presentation (FR-TXT-063, SR-TXT-063). The image is held through its
    /// <see cref="ImageReference"/> only, so it is deduplicated by the image collection, which also manages its relationship (spec 14 FR-IMG-070); the
    /// image counts as used while a paragraph or list style level declares the bullet.
    /// </summary>
    /// <remarks>
    /// Equality compares <see cref="Image"/> only. What a file declares inside the <c>a:blip</c> besides the image (an extension such as
    /// <c>a14:useLocalDpi</c>, image effects) is kept by the reader of the file and written back with the bullet, whatever image the bullet holds; it is not part of the value.
    /// </remarks>
    public sealed record Picture : Bullet
    {
        private readonly ImageReference _image;

        /// <summary>Initializes a picture bullet.</summary>
        /// <param name="image">The image of the presentation that the bullet draws.</param>
        /// <exception cref="ArgumentException"><paramref name="image"/> is <c>default(ImageReference)</c>, which refers to no image.</exception>
        public Picture(ImageReference image)
        {
            _image = Check(image, nameof(image));
        }

        /// <summary>Gets the image that the bullet draws (<c>a:buBlip/a:blip@r:embed</c>).</summary>
        /// <exception cref="ArgumentException">The value assigned in an object initializer or <see langword="with"/> expression is <c>default(ImageReference)</c>.</exception>
        public ImageReference Image
        {
            get => _image;
            init => _image = Check(value, nameof(Image));
        }

        /// <summary>
        /// Gets what the PPTX reader kept of the <c>a:buBlip</c> element besides the image, for the PPTX writer; <see langword="null"/> for a bullet that was not read from a file.
        /// It is opaque to the model and not part of the value.
        /// </summary>
        internal object? FormatState { get; init; }

        /// <summary>Gives the bullet that draws the images of a copy: the image through <paramref name="map"/>, and the images that the kept state names besides it.</summary>
        /// <param name="map">The translation of an image of this bullet onto the image of the copy, or <see langword="null"/> for none.</param>
        /// <returns>The bullet for the copy, or <see langword="null"/> when the copy has no counterpart of the image.</returns>
        internal Picture? MapImages(Func<ImageReference, ImageReference?> map)
        {
            ArgumentNullException.ThrowIfNull(map);
            if (map(_image) is not { } image || image.IsDefault)
            {
                return null;
            }

            return new Picture(image) { FormatState = FormatState is IPictureFormatState state ? state.MapImages(map) : FormatState };
        }

        /// <summary>Deconstructs the bullet into its image.</summary>
        /// <param name="image">The image.</param>
        public void Deconstruct(out ImageReference image)
        {
            image = _image;
        }

        /// <summary>Tells whether another picture bullet draws the same image (<see cref="ImageReference"/> equality: the same bytes).</summary>
        /// <param name="other">The other bullet.</param>
        /// <returns><see langword="true"/> when both bullets hold equal images.</returns>
        public bool Equals(Picture? other)
        {
            return other is not null && _image.Equals(other._image);
        }

        /// <summary>Gets a hash code over <see cref="Image"/>.</summary>
        /// <returns>The hash code.</returns>
        public override int GetHashCode()
        {
            return _image.GetHashCode();
        }

        private static ImageReference Check(ImageReference image, string paramName)
        {
            if (image.IsDefault)
            {
                throw new ArgumentException("A picture bullet needs an image; default(ImageReference) refers to none.", paramName);
            }

            return image;
        }
    }
}

/// <summary>The colour of a bullet (<c>a:buClrTx</c> or <c>a:buClr</c>; spec 11 SR-TXT-057). The hierarchy is closed.</summary>
[ModelHierarchy]
public abstract record BulletColor
{
    private protected BulletColor()
    {
    }

    /// <summary>The bullet takes the colour of the first run of its paragraph (<c>a:buClrTx</c>).</summary>
    public sealed record FollowText : BulletColor;

    /// <summary>The bullet has its own colour (<c>a:buClr</c>).</summary>
    public sealed record Explicit : BulletColor
    {
        private readonly ColorSpec _color;

        /// <summary>Initializes an explicit bullet colour.</summary>
        /// <param name="color">The colour.</param>
        /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
        public Explicit(ColorSpec color)
        {
            ArgumentNullException.ThrowIfNull(color);
            _color = color;
        }

        /// <summary>Gets the colour.</summary>
        /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
        public ColorSpec Color
        {
            get => _color;
            init
            {
                ArgumentNullException.ThrowIfNull(value);
                _color = value;
            }
        }

        /// <summary>Deconstructs the bullet colour.</summary>
        /// <param name="color">The colour.</param>
        public void Deconstruct(out ColorSpec color)
        {
            color = _color;
        }
    }
}

/// <summary>The size of a bullet (<c>a:buSzTx</c>, <c>a:buSzPct</c> or <c>a:buSzPts</c>; spec 11 FR-TXT-064, SR-TXT-058). The hierarchy is closed.</summary>
[ModelHierarchy]
public abstract record BulletSize
{
    private protected BulletSize()
    {
    }

    /// <summary>The bullet has the size of the first run of its paragraph (<c>a:buSzTx</c>).</summary>
    public sealed record FollowText : BulletSize;

    /// <summary>The bullet is a percentage of the size of the first run (<c>a:buSzPct</c>).</summary>
    public sealed record Percent : BulletSize
    {
        private readonly Ratio _value;

        /// <summary>Initializes a percentage bullet size.</summary>
        /// <param name="value">The percentage, from 25 % to 400 % (25,000 to 400,000 units).</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is outside 25 % to 400 %.</exception>
        public Percent(Ratio value)
        {
            _value = Check(value, nameof(value));
        }

        /// <summary>Gets the percentage, from 25 % to 400 %.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is outside 25 % to 400 %.</exception>
        public Ratio Value
        {
            get => _value;
            init => _value = Check(value, nameof(Value));
        }

        /// <summary>Deconstructs the bullet size.</summary>
        /// <param name="value">The percentage.</param>
        public void Deconstruct(out Ratio value)
        {
            value = _value;
        }

        private static Ratio Check(Ratio value, string paramName)
        {
            TextValueChecks.CheckRatio(value, TextValueChecks.MinBulletSizePercentUnits, TextValueChecks.MaxBulletSizePercentUnits, paramName, "A bullet size percentage must be from 25 % to 400 %.");
            return value;
        }
    }

    /// <summary>The bullet has a fixed size in points (<c>a:buSzPts</c>).</summary>
    public sealed record Points : BulletSize
    {
        private readonly Length _value;

        /// <summary>Initializes a bullet size in points.</summary>
        /// <param name="value">The size, from 1 pt to 4000 pt. It is rounded to whole 1/100 pt, ties away from zero (FR-TXT-007).</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is outside 1 pt to 4000 pt.</exception>
        public Points(Length value)
        {
            _value = Check(value, nameof(value));
        }

        /// <summary>Gets the size in whole 1/100 pt, from 1 pt to 4000 pt.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is outside 1 pt to 4000 pt.</exception>
        public Length Value
        {
            get => _value;
            init => _value = Check(value, nameof(Value));
        }

        /// <summary>Deconstructs the bullet size.</summary>
        /// <param name="value">The size.</param>
        public void Deconstruct(out Length value)
        {
            value = _value;
        }

        private static Length Check(Length value, string paramName)
        {
            long centipoints = value.ToCentipoints();
            if (centipoints < TextValueChecks.MinBulletSizeCentipoints || centipoints > TextValueChecks.MaxBulletSizeCentipoints)
            {
                throw new ArgumentOutOfRangeException(paramName, value, "A bullet size in points must be from 1 pt to 4000 pt.");
            }

            return Length.FromCentipoints(centipoints);
        }
    }
}

/// <summary>The typeface of a bullet (<c>a:buFontTx</c> or <c>a:buFont</c>; spec 11 SR-TXT-059). The hierarchy is closed.</summary>
[ModelHierarchy]
public abstract record BulletTypeface
{
    private protected BulletTypeface()
    {
    }

    /// <summary>The bullet uses the font of the first run of its paragraph (<c>a:buFontTx</c>).</summary>
    public sealed record FollowText : BulletTypeface;

    /// <summary>The bullet has its own font (<c>a:buFont</c>).</summary>
    public sealed record Explicit : BulletTypeface
    {
        private readonly TextFont _font;

        /// <summary>Initializes an explicit bullet typeface.</summary>
        /// <param name="font">The font.</param>
        /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
        public Explicit(TextFont font)
        {
            ArgumentNullException.ThrowIfNull(font);
            _font = font;
        }

        /// <summary>Gets the font.</summary>
        /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
        public TextFont Font
        {
            get => _font;
            init
            {
                ArgumentNullException.ThrowIfNull(value);
                _font = value;
            }
        }

        /// <summary>Deconstructs the bullet typeface.</summary>
        /// <param name="font">The font.</param>
        public void Deconstruct(out TextFont font)
        {
            font = _font;
        }
    }
}
