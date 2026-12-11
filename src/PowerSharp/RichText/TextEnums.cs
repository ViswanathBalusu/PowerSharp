// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

#pragma warning disable CA1720 // Decimal, Single and Double are the member names of spec 11 section 3.3 (TabAlignment.Decimal, TextStrike.Single and Double); they mirror the dec, sngStrike and dblStrike tokens.

// The text enumerations of spec 11 section 3.3 and section 5 (FR-TXT-006). Each mirrors one ST_ simple type of ECMA-376-1:2016
// section 21.1.2 value for value, in schema order. The Unknown member always comes last and its value is the number of schema
// tokens; it stands for a token that the schema does not list. An enumeration cannot carry the token, so the property or record
// that holds an Unknown value keeps the raw token next to it (SR-TXT-167) and the token tables of TextTokens map both ways.
// The members are numbered explicitly because the values appear in diagnostics, agent views and test expectations.

/// <summary>
/// The horizontal alignment of a paragraph (<c>ST_TextAlignType</c>, <c>a:pPr@algn</c>; spec 11 FR-TXT-043, SR-TXT-043). The seven
/// members map one to one to the tokens of the schema; any other token is <see cref="Unknown"/>.
/// </summary>
public enum TextAlignment
{
    /// <summary>Left aligned (<c>l</c>), the schema default.</summary>
    Left = 0,

    /// <summary>Centered (<c>ctr</c>).</summary>
    Center = 1,

    /// <summary>Right aligned (<c>r</c>).</summary>
    Right = 2,

    /// <summary>Justified (<c>just</c>).</summary>
    Justify = 3,

    /// <summary>Justified, with the last line of a paragraph justified as well (<c>justLow</c>).</summary>
    JustifyLow = 4,

    /// <summary>Distributed, with the space spread between characters (<c>dist</c>).</summary>
    Distributed = 5,

    /// <summary>Thai distributed (<c>thaiDist</c>).</summary>
    ThaiDistributed = 6,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 7,
}

/// <summary>
/// The vertical anchor of the text block in its shape (<c>ST_TextAnchoringType</c>, <c>a:bodyPr@anchor</c>; spec 11 FR-TXT-024,
/// SR-TXT-013).
/// </summary>
public enum TextAnchor
{
    /// <summary>Top (<c>t</c>), the schema default.</summary>
    Top = 0,

    /// <summary>Middle (<c>ctr</c>).</summary>
    Center = 1,

    /// <summary>Bottom (<c>b</c>).</summary>
    Bottom = 2,

    /// <summary>Justified (<c>just</c>).</summary>
    Justified = 3,

    /// <summary>Distributed (<c>dist</c>).</summary>
    Distributed = 4,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 5,
}

/// <summary>
/// The text direction of a body (<c>ST_TextVerticalType</c>, <c>a:bodyPr@vert</c>; spec 11 FR-TXT-023, SR-TXT-006). The seven
/// members map one to one to the tokens of the schema.
/// </summary>
public enum VerticalTextKind
{
    /// <summary>Horizontal text (<c>horz</c>), the schema default.</summary>
    Horizontal = 0,

    /// <summary>Text rotated 90 degrees clockwise (<c>vert</c>).</summary>
    Vertical = 1,

    /// <summary>Text rotated 270 degrees (<c>vert270</c>).</summary>
    Vertical270 = 2,

    /// <summary>Stacked, upright letters (<c>wordArtVert</c>).</summary>
    WordArtVertical = 3,

    /// <summary>East Asian vertical text (<c>eaVert</c>).</summary>
    EastAsianVertical = 4,

    /// <summary>Mongolian vertical text (<c>mongolianVert</c>).</summary>
    MongolianVertical = 5,

    /// <summary>Stacked, upright letters laid out right to left (<c>wordArtVertRtl</c>).</summary>
    WordArtVerticalRtl = 6,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 7,
}

/// <summary>What happens to text that does not fit vertically (<c>ST_TextVertOverflowType</c>, <c>a:bodyPr@vertOverflow</c>; SR-TXT-004).</summary>
public enum TextVerticalOverflow
{
    /// <summary>The text overflows the shape (<c>overflow</c>), the schema default.</summary>
    Overflow = 0,

    /// <summary>The overflowing text is replaced by an ellipsis (<c>ellipsis</c>).</summary>
    Ellipsis = 1,

    /// <summary>The overflowing text is clipped (<c>clip</c>).</summary>
    Clip = 2,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 3,
}

/// <summary>What happens to text that does not fit horizontally (<c>ST_TextHorzOverflowType</c>, <c>a:bodyPr@horzOverflow</c>; SR-TXT-005).</summary>
public enum TextHorizontalOverflow
{
    /// <summary>The text overflows the shape (<c>overflow</c>), the schema default.</summary>
    Overflow = 0,

    /// <summary>The overflowing text is clipped (<c>clip</c>).</summary>
    Clip = 1,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 2,
}

/// <summary>Whether text wraps at the right edge of the text rectangle (<c>ST_TextWrappingType</c>, <c>a:bodyPr@wrap</c>; SR-TXT-007).</summary>
public enum TextWrapping
{
    /// <summary>No wrapping (<c>none</c>).</summary>
    None = 0,

    /// <summary>Wrapping at the edge of the text rectangle (<c>square</c>), the schema default.</summary>
    Square = 1,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 2,
}

/// <summary>The font baseline that the characters of a line align to (<c>ST_TextFontAlignType</c>, <c>a:pPr@fontAlgn</c>; SR-TXT-047).</summary>
public enum FontAlignment
{
    /// <summary>Automatic (<c>auto</c>), the schema default.</summary>
    Auto = 0,

    /// <summary>Top (<c>t</c>).</summary>
    Top = 1,

    /// <summary>Center (<c>ctr</c>).</summary>
    Center = 2,

    /// <summary>Baseline (<c>base</c>).</summary>
    Baseline = 3,

    /// <summary>Bottom (<c>b</c>).</summary>
    Bottom = 4,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 5,
}

/// <summary>The alignment of text at a tab stop (<c>ST_TextTabAlignType</c>, <c>a:tab@algn</c>; SR-TXT-052).</summary>
public enum TabAlignment
{
    /// <summary>The text starts at the tab stop (<c>l</c>), the schema default.</summary>
    Left = 0,

    /// <summary>The text is centered on the tab stop (<c>ctr</c>).</summary>
    Center = 1,

    /// <summary>The text ends at the tab stop (<c>r</c>).</summary>
    Right = 2,

    /// <summary>The decimal separator of the text is at the tab stop (<c>dec</c>).</summary>
    Decimal = 3,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 4,
}

/// <summary>The underline style of a run (<c>ST_TextUnderlineType</c>, <c>a:rPr@u</c>; SR-TXT-084). The 18 members map one to one to the tokens of the schema.</summary>
public enum TextUnderline
{
    /// <summary>No underline (<c>none</c>), the schema default.</summary>
    None = 0,

    /// <summary>Underline under words only, not under spaces (<c>words</c>).</summary>
    Words = 1,

    /// <summary>A single line (<c>sng</c>).</summary>
    Single = 2,

    /// <summary>A double line (<c>dbl</c>).</summary>
    Double = 3,

    /// <summary>A heavy line (<c>heavy</c>).</summary>
    Heavy = 4,

    /// <summary>A dotted line (<c>dotted</c>).</summary>
    Dotted = 5,

    /// <summary>A heavy dotted line (<c>dottedHeavy</c>).</summary>
    DottedHeavy = 6,

    /// <summary>A dashed line (<c>dash</c>).</summary>
    Dash = 7,

    /// <summary>A heavy dashed line (<c>dashHeavy</c>).</summary>
    DashHeavy = 8,

    /// <summary>A line of long dashes (<c>dashLong</c>).</summary>
    DashLong = 9,

    /// <summary>A heavy line of long dashes (<c>dashLongHeavy</c>).</summary>
    DashLongHeavy = 10,

    /// <summary>A dot-dash line (<c>dotDash</c>).</summary>
    DotDash = 11,

    /// <summary>A heavy dot-dash line (<c>dotDashHeavy</c>).</summary>
    DotDashHeavy = 12,

    /// <summary>A dot-dot-dash line (<c>dotDotDash</c>).</summary>
    DotDotDash = 13,

    /// <summary>A heavy dot-dot-dash line (<c>dotDotDashHeavy</c>).</summary>
    DotDotDashHeavy = 14,

    /// <summary>A wavy line (<c>wavy</c>).</summary>
    Wavy = 15,

    /// <summary>A heavy wavy line (<c>wavyHeavy</c>).</summary>
    WavyHeavy = 16,

    /// <summary>A double wavy line (<c>wavyDbl</c>).</summary>
    WavyDouble = 17,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 18,
}

/// <summary>The strikethrough style of a run (<c>ST_TextStrikeType</c>, <c>a:rPr@strike</c>; SR-TXT-085).</summary>
public enum TextStrike
{
    /// <summary>No strikethrough (<c>noStrike</c>), the schema default.</summary>
    None = 0,

    /// <summary>A single line (<c>sngStrike</c>).</summary>
    Single = 1,

    /// <summary>A double line (<c>dblStrike</c>).</summary>
    Double = 2,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 3,
}

/// <summary>The capitalization style of a run (<c>ST_TextCapsType</c>, <c>a:rPr@cap</c>; SR-TXT-087).</summary>
public enum TextCaps
{
    /// <summary>No capitalization change (<c>none</c>), the schema default.</summary>
    None = 0,

    /// <summary>Small capitals (<c>small</c>).</summary>
    Small = 1,

    /// <summary>All capitals (<c>all</c>).</summary>
    All = 2,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 3,
}

/// <summary>
/// The numbering scheme of an automatic bullet (<c>ST_TextAutonumberScheme</c>, <c>a:buAutoNum@type</c>; spec 11 FR-TXT-062,
/// SR-TXT-061, section 6.3). The 41 members map one to one to the tokens of ECMA-376-1:2016. In the member names,
/// <c>Lc</c> and <c>Uc</c> are lower and upper case, <c>Db</c> is double byte (full width) and <c>Wd</c> is Wingdings.
/// </summary>
public enum AutoNumberScheme
{
    /// <summary>Lower-case letters in parentheses, (a) (<c>alphaLcParenBoth</c>).</summary>
    AlphaLcParenBoth = 0,

    /// <summary>Upper-case letters in parentheses, (A) (<c>alphaUcParenBoth</c>).</summary>
    AlphaUcParenBoth = 1,

    /// <summary>Lower-case letters with a closing parenthesis, a) (<c>alphaLcParenR</c>).</summary>
    AlphaLcParenR = 2,

    /// <summary>Upper-case letters with a closing parenthesis, A) (<c>alphaUcParenR</c>).</summary>
    AlphaUcParenR = 3,

    /// <summary>Lower-case letters with a period, a. (<c>alphaLcPeriod</c>).</summary>
    AlphaLcPeriod = 4,

    /// <summary>Upper-case letters with a period, A. (<c>alphaUcPeriod</c>).</summary>
    AlphaUcPeriod = 5,

    /// <summary>Arabic numerals in parentheses, (1) (<c>arabicParenBoth</c>).</summary>
    ArabicParenBoth = 6,

    /// <summary>Arabic numerals with a closing parenthesis, 1) (<c>arabicParenR</c>).</summary>
    ArabicParenR = 7,

    /// <summary>Arabic numerals with a period, 1. (<c>arabicPeriod</c>).</summary>
    ArabicPeriod = 8,

    /// <summary>Arabic numerals without punctuation, 1 (<c>arabicPlain</c>).</summary>
    ArabicPlain = 9,

    /// <summary>Lower-case Roman numerals in parentheses, (i) (<c>romanLcParenBoth</c>).</summary>
    RomanLcParenBoth = 10,

    /// <summary>Upper-case Roman numerals in parentheses, (I) (<c>romanUcParenBoth</c>).</summary>
    RomanUcParenBoth = 11,

    /// <summary>Lower-case Roman numerals with a closing parenthesis, i) (<c>romanLcParenR</c>).</summary>
    RomanLcParenR = 12,

    /// <summary>Upper-case Roman numerals with a closing parenthesis, I) (<c>romanUcParenR</c>).</summary>
    RomanUcParenR = 13,

    /// <summary>Lower-case Roman numerals with a period, i. (<c>romanLcPeriod</c>).</summary>
    RomanLcPeriod = 14,

    /// <summary>Upper-case Roman numerals with a period, I. (<c>romanUcPeriod</c>).</summary>
    RomanUcPeriod = 15,

    /// <summary>Double-byte circled numbers (<c>circleNumDbPlain</c>).</summary>
    CircleNumDbPlain = 16,

    /// <summary>Wingdings black circled numbers (<c>circleNumWdBlackPlain</c>).</summary>
    CircleNumWdBlackPlain = 17,

    /// <summary>Wingdings white circled numbers (<c>circleNumWdWhitePlain</c>).</summary>
    CircleNumWdWhitePlain = 18,

    /// <summary>Double-byte Arabic numerals with a period (<c>arabicDbPeriod</c>).</summary>
    ArabicDbPeriod = 19,

    /// <summary>Double-byte Arabic numerals without punctuation (<c>arabicDbPlain</c>).</summary>
    ArabicDbPlain = 20,

    /// <summary>Simplified Chinese numbers with a period (<c>ea1ChsPeriod</c>).</summary>
    Ea1ChsPeriod = 21,

    /// <summary>Simplified Chinese numbers without punctuation (<c>ea1ChsPlain</c>).</summary>
    Ea1ChsPlain = 22,

    /// <summary>Traditional Chinese numbers with a period (<c>ea1ChtPeriod</c>).</summary>
    Ea1ChtPeriod = 23,

    /// <summary>Traditional Chinese numbers without punctuation (<c>ea1ChtPlain</c>).</summary>
    Ea1ChtPlain = 24,

    /// <summary>Japanese and Chinese double-byte numbers with a period (<c>ea1JpnChsDbPeriod</c>).</summary>
    Ea1JpnChsDbPeriod = 25,

    /// <summary>Japanese and Korean numbers without punctuation (<c>ea1JpnKorPlain</c>).</summary>
    Ea1JpnKorPlain = 26,

    /// <summary>Japanese and Korean numbers with a period (<c>ea1JpnKorPeriod</c>).</summary>
    Ea1JpnKorPeriod = 27,

    /// <summary>Arabic letters, first ordering, followed by a minus (<c>arabic1Minus</c>).</summary>
    Arabic1Minus = 28,

    /// <summary>Arabic letters, second ordering, followed by a minus (<c>arabic2Minus</c>).</summary>
    Arabic2Minus = 29,

    /// <summary>Hebrew letters, second ordering, followed by a minus (<c>hebrew2Minus</c>).</summary>
    Hebrew2Minus = 30,

    /// <summary>Thai letters with a period (<c>thaiAlphaPeriod</c>).</summary>
    ThaiAlphaPeriod = 31,

    /// <summary>Thai letters with a closing parenthesis (<c>thaiAlphaParenR</c>).</summary>
    ThaiAlphaParenR = 32,

    /// <summary>Thai letters in parentheses (<c>thaiAlphaParenBoth</c>).</summary>
    ThaiAlphaParenBoth = 33,

    /// <summary>Thai numerals with a period (<c>thaiNumPeriod</c>).</summary>
    ThaiNumPeriod = 34,

    /// <summary>Thai numerals with a closing parenthesis (<c>thaiNumParenR</c>).</summary>
    ThaiNumParenR = 35,

    /// <summary>Thai numerals in parentheses (<c>thaiNumParenBoth</c>).</summary>
    ThaiNumParenBoth = 36,

    /// <summary>Hindi consonants with a period (<c>hindiAlphaPeriod</c>).</summary>
    HindiAlphaPeriod = 37,

    /// <summary>Hindi numerals with a period (<c>hindiNumPeriod</c>).</summary>
    HindiNumPeriod = 38,

    /// <summary>Hindi numerals with a closing parenthesis (<c>hindiNumParenR</c>).</summary>
    HindiNumParenR = 39,

    /// <summary>Hindi vowels with a period (<c>hindiAlpha1Period</c>).</summary>
    HindiAlpha1Period = 40,

    /// <summary>A token that is not in the schema. It numbers like <see cref="ArabicPeriod"/> (FR-TXT-070).</summary>
    Unknown = 41,
}

/// <summary>
/// The preset text warp of a body (<c>ST_TextShapeType</c>, <c>a:prstTxWarp@prst</c>; spec 11 FR-TXT-027, SR-TXT-025). The 41
/// members map one to one to the tokens of ECMA-376-1:2016, which all start with <c>text</c>; the member names omit that prefix.
/// <see cref="NoShape"/> is a declared warp that is different from no warp at all.
/// </summary>
public enum TextWarpPreset
{
    /// <summary>No warp (<c>textNoShape</c>).</summary>
    NoShape = 0,

    /// <summary>Plain text (<c>textPlain</c>).</summary>
    Plain = 1,

    /// <summary>Stop sign (<c>textStop</c>).</summary>
    Stop = 2,

    /// <summary>Triangle (<c>textTriangle</c>).</summary>
    Triangle = 3,

    /// <summary>Inverted triangle (<c>textTriangleInverted</c>).</summary>
    TriangleInverted = 4,

    /// <summary>Chevron (<c>textChevron</c>).</summary>
    Chevron = 5,

    /// <summary>Inverted chevron (<c>textChevronInverted</c>).</summary>
    ChevronInverted = 6,

    /// <summary>Ring, text inside (<c>textRingInside</c>).</summary>
    RingInside = 7,

    /// <summary>Ring, text outside (<c>textRingOutside</c>).</summary>
    RingOutside = 8,

    /// <summary>Arch up (<c>textArchUp</c>).</summary>
    ArchUp = 9,

    /// <summary>Arch down (<c>textArchDown</c>).</summary>
    ArchDown = 10,

    /// <summary>Circle (<c>textCircle</c>).</summary>
    Circle = 11,

    /// <summary>Button (<c>textButton</c>).</summary>
    Button = 12,

    /// <summary>Arch up, pour (<c>textArchUpPour</c>).</summary>
    ArchUpPour = 13,

    /// <summary>Arch down, pour (<c>textArchDownPour</c>).</summary>
    ArchDownPour = 14,

    /// <summary>Circle, pour (<c>textCirclePour</c>).</summary>
    CirclePour = 15,

    /// <summary>Button, pour (<c>textButtonPour</c>).</summary>
    ButtonPour = 16,

    /// <summary>Curve up (<c>textCurveUp</c>).</summary>
    CurveUp = 17,

    /// <summary>Curve down (<c>textCurveDown</c>).</summary>
    CurveDown = 18,

    /// <summary>Can up (<c>textCanUp</c>).</summary>
    CanUp = 19,

    /// <summary>Can down (<c>textCanDown</c>).</summary>
    CanDown = 20,

    /// <summary>Wave 1 (<c>textWave1</c>).</summary>
    Wave1 = 21,

    /// <summary>Wave 2 (<c>textWave2</c>).</summary>
    Wave2 = 22,

    /// <summary>Double wave 1 (<c>textDoubleWave1</c>).</summary>
    DoubleWave1 = 23,

    /// <summary>Wave 4 (<c>textWave4</c>).</summary>
    Wave4 = 24,

    /// <summary>Inflate (<c>textInflate</c>).</summary>
    Inflate = 25,

    /// <summary>Deflate (<c>textDeflate</c>).</summary>
    Deflate = 26,

    /// <summary>Inflate bottom (<c>textInflateBottom</c>).</summary>
    InflateBottom = 27,

    /// <summary>Deflate bottom (<c>textDeflateBottom</c>).</summary>
    DeflateBottom = 28,

    /// <summary>Inflate top (<c>textInflateTop</c>).</summary>
    InflateTop = 29,

    /// <summary>Deflate top (<c>textDeflateTop</c>).</summary>
    DeflateTop = 30,

    /// <summary>Deflate and inflate (<c>textDeflateInflate</c>).</summary>
    DeflateInflate = 31,

    /// <summary>Deflate, inflate and deflate (<c>textDeflateInflateDeflate</c>).</summary>
    DeflateInflateDeflate = 32,

    /// <summary>Fade right (<c>textFadeRight</c>).</summary>
    FadeRight = 33,

    /// <summary>Fade left (<c>textFadeLeft</c>).</summary>
    FadeLeft = 34,

    /// <summary>Fade up (<c>textFadeUp</c>).</summary>
    FadeUp = 35,

    /// <summary>Fade down (<c>textFadeDown</c>).</summary>
    FadeDown = 36,

    /// <summary>Slant up (<c>textSlantUp</c>).</summary>
    SlantUp = 37,

    /// <summary>Slant down (<c>textSlantDown</c>).</summary>
    SlantDown = 38,

    /// <summary>Cascade up (<c>textCascadeUp</c>).</summary>
    CascadeUp = 39,

    /// <summary>Cascade down (<c>textCascadeDown</c>).</summary>
    CascadeDown = 40,

    /// <summary>A token that is not in the schema.</summary>
    Unknown = 41,
}
