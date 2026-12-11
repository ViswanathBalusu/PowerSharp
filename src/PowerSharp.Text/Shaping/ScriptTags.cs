// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The script of a shaping item as an ISO 15924 code, such as <c>Latn</c> or <c>Deva</c> (chapter 12 sections 3.4 and 4.5,
/// FR-LYT-144). Shaping maps it to the OpenType script tags it looks for in the font (<see cref="GetOpenTypeTags"/>).
/// </summary>
/// <remarks>
/// <para>
/// The default value is <see cref="Unspecified"/>: <see cref="TextShaper"/> then takes the script of the first character of the item
/// whose Script is not Common, Inherited or Unknown. The layout passes the script of each item of <see cref="Unicode.ScriptItemizer"/>
/// (<see cref="FromScript"/>).
/// </para>
/// <para>
/// The OpenType tag of a script is its ISO 15924 code in lowercase (OpenType 1.9.1, "Script tags"), except for the scripts the registry
/// spells otherwise: Hiragana and Katakana share <c>kana</c>, and Lao, N'Ko, Vai and Yi are <c>lao </c>, <c>nko </c>, <c>vai </c> and
/// <c>yi  </c>. For Bengali, Devanagari, Gujarati, Gurmukhi, Kannada, Malayalam, Odia, Tamil, Telugu and Myanmar the new tags
/// (<c>bng2</c>, <c>dev2</c>, <c>gjr2</c>, <c>gur2</c>, <c>knd2</c>, <c>mlm2</c>, <c>ory2</c>, <c>tml2</c>, <c>tel2</c>, <c>mym2</c>)
/// come first and the old ones second, so a font built for the new shaping model is preferred (FR-LYT-144). Common, Inherited and
/// Unknown (<c>Zyyy</c>, <c>Zinh</c>, <c>Zzzz</c>) have no tag: their items use the <c>DFLT</c> script of the font.
/// </para>
/// <para>Equality compares the codes; letter case of the text a tag was parsed from does not matter (<c>latn</c> is <c>Latn</c>).</para>
/// </remarks>
public readonly struct ScriptTag : IEquatable<ScriptTag>
{
    /// <summary>The most OpenType tags a script maps to.</summary>
    internal const int MaxOpenTypeTags = 2;

    /// <summary>The ISO 15924 codes of the values of <see cref="UnicodeScript"/>, four letters each, in the order of the enum.</summary>
    private const string UnicodeScriptCodes =
        "AdlmAghbAhomArabArmiArmnAvstBaliBamuBassBatkBengBerfBhksBopoBrahBraiBugiBuhdCakmCansCariChamCher" +
        "ChrsCoptCpmnCprtCyrlDevaDiakDogrDsrtDuplEgypElbaElymEthiGaraGeorGlagGongGonmGothGranGrekGujrGukh" +
        "GuruHangHaniHanoHatrHebrHiraHluwHmngHmnpHungItalJavaKaliKanaKawiKharKhmrKhojKitsKndaKraiKthiLana" +
        "LaooLatnLepcLimbLinaLinbLisuLyciLydiMahjMakaMandManiMarcMedfMendMercMeroMlymModiMongMrooMteiMult" +
        "MymrNagmNandNarbNbatNewaNkooNshuOgamOlckOnaoOrkhOryaOsgeOsmaOugrPalmPaucPermPhagPhliPhlpPhnxPlrd" +
        "PrtiRjngRohgRunrSamrSarbSaurSgnwShawShrdSiddSidtSindSinhSogdSogoSoraSoyoSundSunuSyloSyrcTagbTakr" +
        "TaleTaluTamlTangTavtTayoTeluTfngTglgThaaThaiTibtTirhTnsaTodrTolsTotoTutgUgarVaiiVithWaraWchoXpeo" +
        "XsuxYeziYiiiZanbZinhZyyyZzzz";

    /// <summary>The codes whose OpenType tags are not the code in lowercase, with their tags in order of preference.</summary>
    private static readonly FrozenDictionary<uint, uint[]> s_exceptions = new Dictionary<uint, uint[]>
    {
        [SfntTag.Make("Beng")] = [SfntTag.Make("bng2"), SfntTag.Make("beng")],
        [SfntTag.Make("Deva")] = [SfntTag.Make("dev2"), SfntTag.Make("deva")],
        [SfntTag.Make("Gujr")] = [SfntTag.Make("gjr2"), SfntTag.Make("gujr")],
        [SfntTag.Make("Guru")] = [SfntTag.Make("gur2"), SfntTag.Make("guru")],
        [SfntTag.Make("Knda")] = [SfntTag.Make("knd2"), SfntTag.Make("knda")],
        [SfntTag.Make("Mlym")] = [SfntTag.Make("mlm2"), SfntTag.Make("mlym")],
        [SfntTag.Make("Orya")] = [SfntTag.Make("ory2"), SfntTag.Make("orya")],
        [SfntTag.Make("Taml")] = [SfntTag.Make("tml2"), SfntTag.Make("taml")],
        [SfntTag.Make("Telu")] = [SfntTag.Make("tel2"), SfntTag.Make("telu")],
        [SfntTag.Make("Mymr")] = [SfntTag.Make("mym2"), SfntTag.Make("mymr")],
        [SfntTag.Make("Hira")] = [SfntTag.Make("kana")],
        [SfntTag.Make("Hrkt")] = [SfntTag.Make("kana")],
        [SfntTag.Make("Laoo")] = [SfntTag.Make("lao")],
        [SfntTag.Make("Nkoo")] = [SfntTag.Make("nko")],
        [SfntTag.Make("Vaii")] = [SfntTag.Make("vai")],
        [SfntTag.Make("Yiii")] = [SfntTag.Make("yi")],
        [SfntTag.Make("Hans")] = [SfntTag.Make("hani")],
        [SfntTag.Make("Hant")] = [SfntTag.Make("hani")],
        [SfntTag.Make("Jpan")] = [SfntTag.Make("hani"), SfntTag.Make("kana")],
        [SfntTag.Make("Kore")] = [SfntTag.Make("hang"), SfntTag.Make("hani")],
        [SfntTag.Make("Zmth")] = [SfntTag.Make("math")],
        [SfntTag.Make("Zinh")] = [],
        [SfntTag.Make("Zyyy")] = [],
        [SfntTag.Make("Zzzz")] = [],
    }.ToFrozenDictionary();

    private readonly uint _code;

    private ScriptTag(uint code)
    {
        _code = code;
    }

    /// <summary>Gets the unspecified script (the default value): the shaper takes the script from the text.</summary>
    public static ScriptTag Unspecified => default;

    /// <summary>Gets the ISO 15924 code with an uppercase first letter and lowercase others, such as <c>Deva</c>; <see langword="null"/> when unspecified.</summary>
    public string? Code => _code == 0 ? null : SfntTag.ToText(_code);

    /// <summary>Gets a value indicating whether the script is unspecified.</summary>
    public bool IsUnspecified => _code == 0;

    /// <summary>Tells whether two scripts are equal.</summary>
    /// <param name="left">The first script.</param>
    /// <param name="right">The second script.</param>
    /// <returns><see langword="true"/> when the codes are equal.</returns>
    public static bool operator ==(ScriptTag left, ScriptTag right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two scripts differ.</summary>
    /// <param name="left">The first script.</param>
    /// <param name="right">The second script.</param>
    /// <returns><see langword="true"/> when the codes differ.</returns>
    public static bool operator !=(ScriptTag left, ScriptTag right)
    {
        return !left.Equals(right);
    }

    /// <summary>Gets the script of a value of the Unicode property Script.</summary>
    /// <param name="script">The script, for example a script of <see cref="Unicode.ScriptItemizer"/>.</param>
    /// <returns>The script with the ISO 15924 code of <paramref name="script"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="script"/> is not a value of <see cref="UnicodeScript"/>.</exception>
    public static ScriptTag FromScript(UnicodeScript script)
    {
        int index = (int)script;
        if ((uint)index >= UnicodeScriptCodes.Length / 4)
        {
            throw new ArgumentOutOfRangeException(nameof(script), script, "The value is not a Unicode script.");
        }

        return new ScriptTag(SfntTag.Make(UnicodeScriptCodes.AsSpan(index * 4, 4)));
    }

    /// <summary>Parses an ISO 15924 code of four ASCII letters, in any letter case.</summary>
    /// <param name="code">The code, such as <c>Latn</c>, <c>deva</c> or <c>Hans</c>.</param>
    /// <returns>The script.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> is not four ASCII letters.</exception>
    public static ScriptTag Parse(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return TryParse(code, out ScriptTag tag) ? tag : throw new ArgumentException("An ISO 15924 code has four ASCII letters.", nameof(code));
    }

    /// <summary>Parses an ISO 15924 code of four ASCII letters, in any letter case.</summary>
    /// <param name="code">The code.</param>
    /// <param name="tag">The script; <see cref="Unspecified"/> when the code is not valid.</param>
    /// <returns><see langword="true"/> when <paramref name="code"/> is four ASCII letters.</returns>
    public static bool TryParse(string? code, out ScriptTag tag)
    {
        tag = default;
        if (code is null || code.Length != 4)
        {
            return false;
        }

        Span<char> letters = stackalloc char[4];
        for (int i = 0; i < 4; i++)
        {
            char c = code[i];
            if (!char.IsAsciiLetter(c))
            {
                return false;
            }

            letters[i] = i == 0 ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c);
        }

        tag = new ScriptTag(SfntTag.Make(letters));
        return true;
    }

    /// <summary>Gets the OpenType script tags of the script, in the order shaping looks for them in a font.</summary>
    /// <returns>One or two tags; none for an unspecified script and for Common, Inherited and Unknown.</returns>
    public IReadOnlyList<OpenTypeTag> GetOpenTypeTags()
    {
        Span<uint> values = stackalloc uint[MaxOpenTypeTags];
        int count = CopyOpenTypeTags(values);
        var tags = new OpenTypeTag[count];
        for (int i = 0; i < count; i++)
        {
            tags[i] = new OpenTypeTag(values[i]);
        }

        return tags;
    }

    /// <summary>Tells whether another script has the same code.</summary>
    /// <param name="other">The other script.</param>
    /// <returns><see langword="true"/> when the codes are equal.</returns>
    public bool Equals(ScriptTag other)
    {
        return _code == other._code;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is ScriptTag other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return (int)_code;
    }

    /// <summary>Formats the script as its ISO 15924 code.</summary>
    /// <returns>The code, such as <c>Latn</c>; empty when unspecified.</returns>
    public override string ToString()
    {
        return Code ?? string.Empty;
    }

    /// <summary>Writes the OpenType script tags of the script in order of preference.</summary>
    /// <param name="destination">At least <see cref="MaxOpenTypeTags"/> elements.</param>
    /// <returns>The number of tags written.</returns>
    internal int CopyOpenTypeTags(Span<uint> destination)
    {
        if (_code == 0)
        {
            return 0;
        }

        if (s_exceptions.TryGetValue(_code, out uint[]? tags))
        {
            tags.CopyTo(destination);
            return tags.Length;
        }

        // The ISO 15924 code in lowercase: set bit 5 of the first letter, the others are lowercase already.
        destination[0] = _code | 0x2000_0000u;
        return 1;
    }
}
