// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Unicode;

/// <summary>The four font slots of a run: the typeface that formats a character depends on the slot its script falls in (chapter 12, section 6.4.2).</summary>
public enum FontSlot
{
    /// <summary>The Latin slot (<c>a:latin</c>): Latin and every other script that is not East Asian, complex or a symbol.</summary>
    Latin = 0,

    /// <summary>The East Asian slot (<c>a:ea</c>): Han, Hiragana, Katakana, Hangul, Bopomofo, Yi and East Asian punctuation.</summary>
    EastAsian = 1,

    /// <summary>The complex-script slot (<c>a:cs</c>): Arabic, Hebrew, the Indic scripts, Thai, Lao, Tibetan, Myanmar, Khmer and related scripts.</summary>
    ComplexScript = 2,

    /// <summary>The symbol slot (<c>a:sym</c>): the private-use range U+F000 to U+F0FF of a run that has a symbol typeface.</summary>
    Symbol = 3,
}
