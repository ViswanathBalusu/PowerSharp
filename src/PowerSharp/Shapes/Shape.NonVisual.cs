// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

// The non-visual properties of a shape (spec 09 section 5.2, T09.01.03): the attributes of p:cNvPr, the attributes of p:nvPr
// that the typed API owns, and bwMode. Hyperlink slots, the decorative flag and the creation ID are added by T09.01.04 and
// T09.01.05.
public abstract partial class Shape
{
    // The name is a required attribute of p:cNvPr and an empty string is valid, so the default is "" and never null.
    private string _name = string.Empty;
    private string? _altText;
    private string? _altTextTitle;
    private bool _isHidden;
    private bool _isPhoto;
    private bool _isUserDrawn;
    private BlackWhiteMode? _blackWhiteMode;
    private string? _unknownBlackWhiteModeToken;

    /// <summary>
    /// Gets or sets the name of the shape (<c>p:cNvPr@name</c>, FR-SHP-020). It is never <see langword="null"/>; the empty
    /// string is a valid name and is kept as it is, with surrounding spaces and non-ASCII characters. Names are not
    /// required to be unique.
    /// </summary>
    /// <exception cref="ArgumentNullException">The new value is <see langword="null"/>. Nothing changes.</exception>
    /// <exception cref="ArgumentException">The new value contains U+0000. Nothing changes.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ThrowIfContainsNul(value);
            if (string.Equals(_name, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _name);
            _name = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets the alternative text of the shape (<c>p:cNvPr@descr</c>, FR-SHP-021). <see langword="null"/> means the
    /// file declares none; an empty string is a declared, empty text and is distinct from <see langword="null"/>. The text is
    /// stored exactly as given.
    /// </summary>
    /// <exception cref="ArgumentException">The new value contains U+0000. Nothing changes.</exception>
    public string? AltText
    {
        get => _altText;
        set
        {
            ThrowIfContainsNul(value);
            if (string.Equals(_altText, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _altText);
            _altText = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets the title of the alternative text (<c>p:cNvPr@title</c>, FR-SHP-021). <see langword="null"/> means the
    /// file declares none; an empty string is a declared, empty title and is distinct from <see langword="null"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The new value contains U+0000. Nothing changes.</exception>
    public string? AltTextTitle
    {
        get => _altTextTitle;
        set
        {
            ThrowIfContainsNul(value);
            if (string.Equals(_altTextTitle, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _altTextTitle);
            _altTextTitle = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the shape is hidden (<c>p:cNvPr@hidden</c>, FR-SHP-022); the default is
    /// <see langword="false"/>. A hidden shape stays in the model and keeps its z-order.
    /// </summary>
    public bool IsHidden
    {
        get => _isHidden;
        set
        {
            if (_isHidden == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _isHidden);
            _isHidden = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the shape is a photograph (<c>p:nvPr@isPhoto</c>, FR-SHP-026); the default is
    /// <see langword="false"/>.
    /// </summary>
    public bool IsPhoto
    {
        get => _isPhoto;
        set
        {
            if (_isPhoto == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _isPhoto);
            _isPhoto = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the shape was drawn by the user rather than created from a layout or by the
    /// application (<c>p:nvPr@userDrawn</c>, FR-SHP-026); the default is <see langword="false"/>.
    /// </summary>
    public bool IsUserDrawn
    {
        get => _isUserDrawn;
        set
        {
            if (_isUserDrawn == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _isUserDrawn);
            _isUserDrawn = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets the black-and-white mode of the shape (<c>bwMode</c>, FR-SHP-027); <see langword="null"/> when the file
    /// declares none, in which case the effective mode is the one of the group, else <see cref="BlackWhiteMode.Automatic"/>
    /// (spec 24, FR-SCN-341). A token of a file that is not in the schema is <see cref="BlackWhiteMode.Unknown"/> and
    /// <see cref="BlackWhiteModeToken"/> keeps its spelling. Assigning a mode replaces such a token.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is not a member of <see cref="BlackWhiteMode"/>, or it is <see cref="BlackWhiteMode.Unknown"/> while the
    /// shape does not hold an unknown token: an unknown mode only comes from a file token. Nothing changes.
    /// </exception>
    public BlackWhiteMode? BlackWhiteMode
    {
        get => _blackWhiteMode;
        set
        {
            if (value is { } mode)
            {
                if (mode == PowerSharp.Shapes.BlackWhiteMode.Unknown && _blackWhiteMode == PowerSharp.Shapes.BlackWhiteMode.Unknown)
                {
                    return;
                }

                if ((uint)mode > (uint)PowerSharp.Shapes.BlackWhiteMode.Hidden)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        value,
                        "Only the 11 modes of the schema can be assigned; an unknown mode comes from a file token.");
                }
            }

            if (_blackWhiteMode == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _blackWhiteMode);
            _blackWhiteMode = value;
            ModelProperty.WillSet(this, ref _unknownBlackWhiteModeToken);
            _unknownBlackWhiteModeToken = null;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets the <c>bwMode</c> token of the shape: the schema token of <see cref="BlackWhiteMode"/>, for example
    /// <c>ltGray</c>, the raw token of an unknown mode with the spelling the file used, or <see langword="null"/> when the
    /// shape declares no mode.
    /// </summary>
    public string? BlackWhiteModeToken => _blackWhiteMode switch
    {
        null => null,
        PowerSharp.Shapes.BlackWhiteMode.Unknown => _unknownBlackWhiteModeToken ?? string.Empty,
        { } mode => BlackWhiteModeTokens.ToToken(mode),
    };

    /// <summary>
    /// Sets the mode from the <c>bwMode</c> attribute of a file: a schema token selects its member, any other spelling
    /// (including a different case) becomes <see cref="BlackWhiteMode.Unknown"/> and is kept in
    /// <see cref="BlackWhiteModeToken"/>. An absent attribute is <see langword="null"/>, set through
    /// <see cref="BlackWhiteMode"/>.
    /// </summary>
    /// <param name="token">The attribute value, which may be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetBlackWhiteModeFromToken(string token)
    {
        BlackWhiteMode mode = BlackWhiteModeTokens.Parse(token);
        string? raw = mode == PowerSharp.Shapes.BlackWhiteMode.Unknown ? token : null;
        if (_blackWhiteMode == mode && string.Equals(_unknownBlackWhiteModeToken, raw, StringComparison.Ordinal))
        {
            return;
        }

        ModelProperty.WillSet(this, ref _blackWhiteMode);
        _blackWhiteMode = mode;
        ModelProperty.WillSet(this, ref _unknownBlackWhiteModeToken);
        _unknownBlackWhiteModeToken = raw;
        OnChanged(ChangeKind.Property);
    }

    private static void ThrowIfContainsNul(string? value)
    {
        if (value is not null && value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("The text contains U+0000, which XML cannot represent.", nameof(value));
        }
    }
}
