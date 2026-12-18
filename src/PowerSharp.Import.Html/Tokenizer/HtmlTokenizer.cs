// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Frozen;
using System.Collections.Generic;
using PowerSharp.Formats;
using Ascii = System.Text.Ascii;
using Rune = System.Text.Rune;

namespace PowerSharp.Import.Html;

/// <summary>
/// The states of the HTML tokenizer: those of WHATWG HTML 13.2.5 that spec 31 FR-IMP-342 lists, the DOCTYPE, CDATA section and processing instruction
/// states, and the character reference states. The script data states are not implemented, because <c>script</c> is read as RAWTEXT (FR-IMP-345).
/// </summary>
internal enum HtmlTokenizerState
{
    /// <summary>13.2.5.1 Data state.</summary>
    Data = 0,

    /// <summary>13.2.5.2 RCDATA state.</summary>
    Rcdata,

    /// <summary>13.2.5.3 RAWTEXT state.</summary>
    Rawtext,

    /// <summary>13.2.5.5 PLAINTEXT state.</summary>
    Plaintext,

    /// <summary>13.2.5.6 Tag open state.</summary>
    TagOpen,

    /// <summary>13.2.5.7 End tag open state.</summary>
    EndTagOpen,

    /// <summary>13.2.5.8 Tag name state.</summary>
    TagName,

    /// <summary>13.2.5.9 RCDATA less-than sign state.</summary>
    RcdataLessThanSign,

    /// <summary>13.2.5.10 RCDATA end tag open state.</summary>
    RcdataEndTagOpen,

    /// <summary>13.2.5.11 RCDATA end tag name state.</summary>
    RcdataEndTagName,

    /// <summary>13.2.5.12 RAWTEXT less-than sign state.</summary>
    RawtextLessThanSign,

    /// <summary>13.2.5.13 RAWTEXT end tag open state.</summary>
    RawtextEndTagOpen,

    /// <summary>13.2.5.14 RAWTEXT end tag name state.</summary>
    RawtextEndTagName,

    /// <summary>13.2.5.32 Before attribute name state.</summary>
    BeforeAttributeName,

    /// <summary>13.2.5.33 Attribute name state.</summary>
    AttributeName,

    /// <summary>13.2.5.34 After attribute name state.</summary>
    AfterAttributeName,

    /// <summary>13.2.5.35 Before attribute value state.</summary>
    BeforeAttributeValue,

    /// <summary>13.2.5.36 Attribute value (double-quoted) state.</summary>
    AttributeValueDoubleQuoted,

    /// <summary>13.2.5.37 Attribute value (single-quoted) state.</summary>
    AttributeValueSingleQuoted,

    /// <summary>13.2.5.38 Attribute value (unquoted) state.</summary>
    AttributeValueUnquoted,

    /// <summary>13.2.5.39 After attribute value (quoted) state.</summary>
    AfterAttributeValueQuoted,

    /// <summary>13.2.5.40 Self-closing start tag state.</summary>
    SelfClosingStartTag,

    /// <summary>13.2.5.41 Bogus comment state.</summary>
    BogusComment,

    /// <summary>13.2.5.42 Markup declaration open state.</summary>
    MarkupDeclarationOpen,

    /// <summary>13.2.5.43 Comment start state.</summary>
    CommentStart,

    /// <summary>13.2.5.44 Comment start dash state.</summary>
    CommentStartDash,

    /// <summary>13.2.5.45 Comment state.</summary>
    Comment,

    /// <summary>13.2.5.46 Comment less-than sign state.</summary>
    CommentLessThanSign,

    /// <summary>13.2.5.47 Comment less-than sign bang state.</summary>
    CommentLessThanSignBang,

    /// <summary>13.2.5.48 Comment less-than sign bang dash state.</summary>
    CommentLessThanSignBangDash,

    /// <summary>13.2.5.49 Comment less-than sign bang dash dash state.</summary>
    CommentLessThanSignBangDashDash,

    /// <summary>13.2.5.50 Comment end dash state.</summary>
    CommentEndDash,

    /// <summary>13.2.5.51 Comment end state.</summary>
    CommentEnd,

    /// <summary>13.2.5.52 Comment end bang state.</summary>
    CommentEndBang,

    /// <summary>13.2.5.53 DOCTYPE state.</summary>
    Doctype,

    /// <summary>13.2.5.54 Before DOCTYPE name state.</summary>
    BeforeDoctypeName,

    /// <summary>13.2.5.55 DOCTYPE name state.</summary>
    DoctypeName,

    /// <summary>13.2.5.56 After DOCTYPE name state.</summary>
    AfterDoctypeName,

    /// <summary>13.2.5.57 After DOCTYPE public keyword state.</summary>
    AfterDoctypePublicKeyword,

    /// <summary>13.2.5.58 Before DOCTYPE public identifier state.</summary>
    BeforeDoctypePublicIdentifier,

    /// <summary>13.2.5.59 DOCTYPE public identifier (double-quoted) state.</summary>
    DoctypePublicIdentifierDoubleQuoted,

    /// <summary>13.2.5.60 DOCTYPE public identifier (single-quoted) state.</summary>
    DoctypePublicIdentifierSingleQuoted,

    /// <summary>13.2.5.61 After DOCTYPE public identifier state.</summary>
    AfterDoctypePublicIdentifier,

    /// <summary>13.2.5.62 Between DOCTYPE public and system identifiers state.</summary>
    BetweenDoctypePublicAndSystemIdentifiers,

    /// <summary>13.2.5.63 After DOCTYPE system keyword state.</summary>
    AfterDoctypeSystemKeyword,

    /// <summary>13.2.5.64 Before DOCTYPE system identifier state.</summary>
    BeforeDoctypeSystemIdentifier,

    /// <summary>13.2.5.65 DOCTYPE system identifier (double-quoted) state.</summary>
    DoctypeSystemIdentifierDoubleQuoted,

    /// <summary>13.2.5.66 DOCTYPE system identifier (single-quoted) state.</summary>
    DoctypeSystemIdentifierSingleQuoted,

    /// <summary>13.2.5.67 After DOCTYPE system identifier state.</summary>
    AfterDoctypeSystemIdentifier,

    /// <summary>13.2.5.68 Bogus DOCTYPE state.</summary>
    BogusDoctype,

    /// <summary>13.2.5.69 CDATA section state.</summary>
    CdataSection,

    /// <summary>13.2.5.70 CDATA section bracket state.</summary>
    CdataSectionBracket,

    /// <summary>13.2.5.71 CDATA section end state.</summary>
    CdataSectionEnd,

    /// <summary>13.2.5.72 Processing instruction open state.</summary>
    ProcessingInstructionOpen,

    /// <summary>13.2.5.73 Processing instruction target state.</summary>
    ProcessingInstructionTarget,

    /// <summary>13.2.5.74 After processing instruction target state.</summary>
    AfterProcessingInstructionTarget,

    /// <summary>13.2.5.75 Processing instruction data state.</summary>
    ProcessingInstructionData,

    /// <summary>13.2.5.76 Processing instruction questionable state.</summary>
    ProcessingInstructionQuestionable,

    /// <summary>13.2.5.77 Character reference state.</summary>
    CharacterReference,

    /// <summary>13.2.5.78 Named character reference state.</summary>
    NamedCharacterReference,

    /// <summary>13.2.5.79 Ambiguous ampersand state.</summary>
    AmbiguousAmpersand,

    /// <summary>13.2.5.80 Numeric character reference state.</summary>
    NumericCharacterReference,

    /// <summary>13.2.5.81 Hexadecimal character reference start state.</summary>
    HexadecimalCharacterReferenceStart,

    /// <summary>13.2.5.82 Hexadecimal character reference state.</summary>
    HexadecimalCharacterReference,

    /// <summary>13.2.5.83 Decimal character reference state.</summary>
    DecimalCharacterReference,

    /// <summary>13.2.5.84 Numeric character reference end state.</summary>
    NumericCharacterReferenceEnd,
}

/// <summary>
/// The parse errors of the tokenizer, named as in WHATWG HTML 13.2.2 (the code is the name in lowercase words joined by hyphens, for example
/// <see cref="EofInTag"/> is <c>eof-in-tag</c>). They are recorded for tests and the conformance run; they are not diagnostics (spec 31 section 8.4 has no code for them).
/// </summary>
internal enum HtmlParseError
{
    /// <summary>No error.</summary>
    None = 0,

    /// <summary>abrupt-closing-of-empty-comment.</summary>
    AbruptClosingOfEmptyComment,

    /// <summary>abrupt-doctype-public-identifier.</summary>
    AbruptDoctypePublicIdentifier,

    /// <summary>abrupt-doctype-system-identifier.</summary>
    AbruptDoctypeSystemIdentifier,

    /// <summary>absence-of-digits-in-numeric-character-reference.</summary>
    AbsenceOfDigitsInNumericCharacterReference,

    /// <summary>cdata-in-html-content.</summary>
    CdataInHtmlContent,

    /// <summary>character-reference-outside-unicode-range.</summary>
    CharacterReferenceOutsideUnicodeRange,

    /// <summary>control-character-reference.</summary>
    ControlCharacterReference,

    /// <summary>disallowed-processing-instruction-target.</summary>
    DisallowedProcessingInstructionTarget,

    /// <summary>duplicate-attribute.</summary>
    DuplicateAttribute,

    /// <summary>end-tag-with-attributes.</summary>
    EndTagWithAttributes,

    /// <summary>end-tag-with-trailing-solidus.</summary>
    EndTagWithTrailingSolidus,

    /// <summary>eof-before-tag-name.</summary>
    EofBeforeTagName,

    /// <summary>eof-in-cdata.</summary>
    EofInCdata,

    /// <summary>eof-in-comment.</summary>
    EofInComment,

    /// <summary>eof-in-doctype.</summary>
    EofInDoctype,

    /// <summary>eof-in-processing-instruction.</summary>
    EofInProcessingInstruction,

    /// <summary>eof-in-tag.</summary>
    EofInTag,

    /// <summary>incorrectly-closed-comment.</summary>
    IncorrectlyClosedComment,

    /// <summary>incorrectly-opened-comment.</summary>
    IncorrectlyOpenedComment,

    /// <summary>invalid-character-sequence-after-doctype-name.</summary>
    InvalidCharacterSequenceAfterDoctypeName,

    /// <summary>invalid-first-character-of-processing-instruction-target.</summary>
    InvalidFirstCharacterOfProcessingInstructionTarget,

    /// <summary>invalid-first-character-of-tag-name.</summary>
    InvalidFirstCharacterOfTagName,

    /// <summary>invalid-processing-instruction-target.</summary>
    InvalidProcessingInstructionTarget,

    /// <summary>missing-attribute-value.</summary>
    MissingAttributeValue,

    /// <summary>missing-doctype-name.</summary>
    MissingDoctypeName,

    /// <summary>missing-doctype-public-identifier.</summary>
    MissingDoctypePublicIdentifier,

    /// <summary>missing-doctype-system-identifier.</summary>
    MissingDoctypeSystemIdentifier,

    /// <summary>missing-end-tag-name.</summary>
    MissingEndTagName,

    /// <summary>missing-quote-before-doctype-public-identifier.</summary>
    MissingQuoteBeforeDoctypePublicIdentifier,

    /// <summary>missing-quote-before-doctype-system-identifier.</summary>
    MissingQuoteBeforeDoctypeSystemIdentifier,

    /// <summary>missing-semicolon-after-character-reference.</summary>
    MissingSemicolonAfterCharacterReference,

    /// <summary>missing-whitespace-after-doctype-public-keyword.</summary>
    MissingWhitespaceAfterDoctypePublicKeyword,

    /// <summary>missing-whitespace-after-doctype-system-keyword.</summary>
    MissingWhitespaceAfterDoctypeSystemKeyword,

    /// <summary>missing-whitespace-before-doctype-name.</summary>
    MissingWhitespaceBeforeDoctypeName,

    /// <summary>missing-whitespace-between-attributes.</summary>
    MissingWhitespaceBetweenAttributes,

    /// <summary>missing-whitespace-between-doctype-public-and-system-identifiers.</summary>
    MissingWhitespaceBetweenDoctypePublicAndSystemIdentifiers,

    /// <summary>nested-comment.</summary>
    NestedComment,

    /// <summary>noncharacter-character-reference.</summary>
    NoncharacterCharacterReference,

    /// <summary>null-character-reference.</summary>
    NullCharacterReference,

    /// <summary>surrogate-character-reference.</summary>
    SurrogateCharacterReference,

    /// <summary>unexpected-character-after-doctype-system-identifier.</summary>
    UnexpectedCharacterAfterDoctypeSystemIdentifier,

    /// <summary>unexpected-character-in-attribute-name.</summary>
    UnexpectedCharacterInAttributeName,

    /// <summary>unexpected-character-in-unquoted-attribute-value.</summary>
    UnexpectedCharacterInUnquotedAttributeValue,

    /// <summary>unexpected-equals-sign-before-attribute-name.</summary>
    UnexpectedEqualsSignBeforeAttributeName,

    /// <summary>unexpected-null-character.</summary>
    UnexpectedNullCharacter,

    /// <summary>unexpected-solidus-in-tag.</summary>
    UnexpectedSolidusInTag,

    /// <summary>unknown-named-character-reference.</summary>
    UnknownNamedCharacterReference,
}

/// <summary>A parse error and where the tokenizer was when it found it.</summary>
/// <param name="Error">The error.</param>
/// <param name="Offset">The index in the input of the character that the tokenizer had consumed last, or the length of the input at its end.</param>
internal readonly record struct HtmlParseErrorEntry(HtmlParseError Error, int Offset);

/// <summary>
/// The tokenizer of WHATWG HTML 13.2.5 (spec 31 FR-IMP-342, FR-IMP-343, FR-IMP-344, FR-IMP-345): a state machine over a <see cref="ReadOnlySpan{T}"/> of
/// decoded characters that hands out one token per call of <see cref="Next"/>.
/// </summary>
/// <remarks>
/// <para>
/// The input is the decoded text (<see cref="EncodingSniffer"/>); the tokenizer normalizes newlines as the input stream preprocessing of 13.2.3.5 says (CR LF
/// and a lone CR become LF). Consecutive character tokens are coalesced into one <see cref="HtmlTokenKind.Character"/> token, which ends before the next
/// token of another kind. Tag and attribute names are ASCII-lowercased; a duplicate attribute is dropped and the first one wins; named references in attribute
/// values that lack the semicolon and are followed by <c>=</c> or an ASCII alphanumeric stay literal; numeric references follow the replacement rules of
/// 13.2.5.84 (FR-IMP-343, FR-IMP-344).
/// </para>
/// <para>
/// With <see cref="SwitchesContentStates"/> on (the default), a start tag switches the tokenizer as the tree construction stage of a browser with scripting
/// disabled would: <c>title</c> and <c>textarea</c> to RCDATA; <c>style</c>, <c>xmp</c>, <c>iframe</c>, <c>noembed</c>, <c>noframes</c> and <c>script</c> to
/// RAWTEXT; <c>plaintext</c> to PLAINTEXT; <c>noscript</c> stays markup (FR-IMP-345). A tree builder may set <see cref="State"/> itself after any token. While
/// <see cref="InForeignContent"/> is on no tag switches the state and <c>&lt;![CDATA[</c> opens a CDATA section; otherwise it is a bogus comment.
/// </para>
/// <para>
/// Limits: the input may have at most <see cref="HtmlImportLimits.MaxInputChars"/> characters (else <see cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"/>
/// before anything is read), and a start tag keeps at most <see cref="HtmlImportLimits.MaxAttributesPerElement"/> attributes; the others are dropped and
/// <c>PS3137</c> is reported once per tag through the <see cref="LimitGuard"/>. Every token and every buffer is built from the input, so none is longer than the
/// input. The guard looks at the cancellation signals as the input is read. Parse errors are not diagnostics; they are counted and, when the caller passes a
/// list, recorded (at most <see cref="MaxRecordedErrors"/>).
/// </para>
/// </remarks>
internal ref struct HtmlTokenizer
{
    /// <summary>The most parse errors that the tokenizer records in the caller's list; later ones are only counted.</summary>
    internal const int MaxRecordedErrors = 65_536;

    private const int Eof = -1;
    private const char ReplacementCharacter = '\uFFFD';

    private static readonly SearchValues<char> s_dataStops = SearchValues.Create("&<\0\r");
    private static readonly SearchValues<char> s_rawtextStops = SearchValues.Create("<\0\r");
    private static readonly SearchValues<char> s_plaintextStops = SearchValues.Create("\0\r");
    private static readonly SearchValues<char> s_doubleQuotedStops = SearchValues.Create("\"&\0\r");
    private static readonly SearchValues<char> s_singleQuotedStops = SearchValues.Create("'&\0\r");
    private static readonly SearchValues<char> s_commentStops = SearchValues.Create("<-\0\r");

    private readonly ReadOnlySpan<char> _input;
    private readonly LimitGuard _guard;
    private readonly ImportLimit _attributeLimit;
    private readonly List<HtmlParseErrorEntry>? _errors;
    private readonly Queue<HtmlToken> _pending;
    private readonly CharBuffer _text;
    private readonly CharBuffer _temp;
    private readonly CharBuffer _name;
    private readonly CharBuffer _attributeName;
    private readonly CharBuffer _attributeValue;
    private readonly CharBuffer _data;
    private readonly CharBuffer _publicIdentifier;
    private readonly CharBuffer _systemIdentifier;
    private readonly List<HtmlAttribute> _attributes;
    private readonly HashSet<string> _attributeNames;

    private int _position;
    private int _current;
    private bool _reconsume;
    private bool _endOfFileEmitted;
    private HtmlTokenizerState _returnState;
    private int _code;

    private bool _isEndTag;
    private bool _selfClosing;
    private bool _endTagHasAttributes;
    private bool _hasAttribute;
    private bool _attributeKept;
    private bool _attributeLimitReported;
    private string _currentAttributeName;

    private bool _hasDoctypeName;
    private bool _hasPublicIdentifier;
    private bool _hasSystemIdentifier;
    private bool _forceQuirks;
    private string _processingInstructionTarget;

    /// <summary>Initializes a tokenizer in the data state.</summary>
    /// <param name="input">The decoded characters of the document.</param>
    /// <param name="limits">The limits of the import: <c>MaxInputChars</c> and <c>MaxAttributesPerElement</c> apply here.</param>
    /// <param name="guard">The guard that checks the limits, reports <c>PS3137</c> and looks at the cancellation signals.</param>
    /// <param name="errors">A list that receives the parse errors, or <see langword="null"/> to only count them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The input has more characters than <c>MaxInputChars</c>.</exception>
    public HtmlTokenizer(ReadOnlySpan<char> input, HtmlImportLimits limits, LimitGuard guard, List<HtmlParseErrorEntry>? errors = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(guard);
        guard.Check(limits[HtmlLimitKind.MaxInputChars], input.Length);
        _input = input;
        _guard = guard;
        _attributeLimit = limits[HtmlLimitKind.MaxAttributesPerElement];
        _errors = errors;
        _pending = new Queue<HtmlToken>(3);
        _text = new CharBuffer();
        _temp = new CharBuffer();
        _name = new CharBuffer();
        _attributeName = new CharBuffer();
        _attributeValue = new CharBuffer();
        _data = new CharBuffer();
        _publicIdentifier = new CharBuffer();
        _systemIdentifier = new CharBuffer();
        _attributes = [];
        _attributeNames = new HashSet<string>(StringComparer.Ordinal);
        _currentAttributeName = string.Empty;
        _processingInstructionTarget = string.Empty;
        _current = Eof;
        State = HtmlTokenizerState.Data;
        SwitchesContentStates = true;
    }

    /// <summary>Gets or sets the state that reads the next character; a tree builder sets RCDATA, RAWTEXT or PLAINTEXT after a start tag.</summary>
    public HtmlTokenizerState State { get; set; }

    /// <summary>Gets or sets a value indicating whether start tags switch the content state by element (FR-IMP-345); on by default.</summary>
    public bool SwitchesContentStates { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the adjusted current node of the tree builder is a foreign (SVG or MathML) element: then <c>&lt;![CDATA[</c>
    /// opens a CDATA section and start tags do not switch the content state.
    /// </summary>
    public bool InForeignContent { get; set; }

    /// <summary>
    /// Gets or sets the name of the last start tag that the tokenizer emitted, which decides the appropriate end tag of RCDATA and RAWTEXT; a fragment parser sets
    /// it to the context element.
    /// </summary>
    public string? LastStartTagName { get; set; }

    /// <summary>Gets the number of parse errors found so far.</summary>
    public int ParseErrorCount { get; private set; }

    /// <summary>Gets the index in the input of the next character that the tokenizer reads.</summary>
    public readonly int Position => _position;

    /// <summary>Reads the next token.</summary>
    /// <returns>The token; <see cref="HtmlToken.EndOfFile"/> at the end of the input and on every later call.</returns>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public HtmlToken Next()
    {
        while (_pending.Count == 0)
        {
            if (_endOfFileEmitted)
            {
                return HtmlToken.EndOfFile;
            }

            _guard.Tick();
            Step();
        }

        return _pending.Dequeue();
    }

    private static bool IsWhitespace(int c)
    {
        return c is '\t' or '\n' or '\f' or ' ';
    }

    private static bool IsAsciiAlpha(int c)
    {
        return c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
    }

    private static bool IsAsciiUpper(int c)
    {
        return c is >= 'A' and <= 'Z';
    }

    private static bool IsAsciiAlphanumeric(int c)
    {
        return c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z';
    }

    private static char ToLower(int c)
    {
        return (char)(c + 0x20);
    }

    private static bool IsAttributeValueState(HtmlTokenizerState state)
    {
        return state is HtmlTokenizerState.AttributeValueDoubleQuoted or HtmlTokenizerState.AttributeValueSingleQuoted or HtmlTokenizerState.AttributeValueUnquoted;
    }

    // ------------------------------------------------------------------ input stream

    // Consumes the next input character, with CR LF and lone CR read as LF (13.2.3.5); Eof at the end.
    private int Consume()
    {
        if (_reconsume)
        {
            _reconsume = false;
            return _current;
        }

        if (_position >= _input.Length)
        {
            _current = Eof;
            return Eof;
        }

        char c = _input[_position++];
        if (c == '\r')
        {
            if (_position < _input.Length && _input[_position] == '\n')
            {
                _position++;
            }

            c = '\n';
        }

        _current = c;
        return c;
    }

    private void Reconsume(HtmlTokenizerState state)
    {
        _reconsume = true;
        State = state;
    }

    // Copies a run of characters that the state handles as "anything else" (appended or emitted as they are); returns false when the next character needs the state machine.
    private bool TryCopyRun(SearchValues<char> stops, CharBuffer target)
    {
        if (_reconsume)
        {
            return false;
        }

        ReadOnlySpan<char> rest = _input[_position..];
        int length = rest.IndexOfAny(stops);
        if (length < 0)
        {
            length = rest.Length;
        }

        if (length == 0)
        {
            return false;
        }

        target.Append(rest[..length]);
        _position += length;
        return true;
    }

    private void Error(HtmlParseError error)
    {
        ParseErrorCount++;
        if (_errors is { } errors && errors.Count < MaxRecordedErrors)
        {
            errors.Add(new HtmlParseErrorEntry(error, _current == Eof ? _position : Math.Max(0, _position - 1)));
        }
    }

    // ------------------------------------------------------------------ emitting

    private readonly void EmitCharacter(char c)
    {
        _text.Append(c);
    }

    private readonly void EmitCharacters(ReadOnlySpan<char> characters)
    {
        _text.Append(characters);
    }

    private readonly void FlushText()
    {
        if (_text.Length > 0)
        {
            _pending.Enqueue(HtmlToken.Characters(_text.ToString()));
            _text.Clear();
        }
    }

    private readonly void EmitToken(HtmlToken token)
    {
        FlushText();
        _pending.Enqueue(token);
    }

    private void EmitEndOfFile()
    {
        FlushText();
        _pending.Enqueue(HtmlToken.EndOfFile);
        _endOfFileEmitted = true;
    }

    private readonly void EmitComment()
    {
        EmitToken(HtmlToken.Comment(_data.ToString()));
    }

    private readonly void EmitDoctype()
    {
        EmitToken(HtmlToken.Doctype(
            _hasDoctypeName ? _name.ToString() : null,
            _hasPublicIdentifier ? _publicIdentifier.ToString() : null,
            _hasSystemIdentifier ? _systemIdentifier.ToString() : null,
            _forceQuirks));
    }

    // "Switch to the data state. Emit the current tag token." A start tag then switches the content state by element (FR-IMP-345).
    private void EmitTag()
    {
        State = HtmlTokenizerState.Data;
        CommitAttribute();
        string name = HtmlNames.Intern(_name.AsSpan());
        if (_isEndTag)
        {
            if (_endTagHasAttributes)
            {
                Error(HtmlParseError.EndTagWithAttributes);
            }

            if (_selfClosing)
            {
                Error(HtmlParseError.EndTagWithTrailingSolidus);
            }

            EmitToken(HtmlToken.EndTag(name, _selfClosing));
            return;
        }

        EmitToken(HtmlToken.StartTag(name, _attributes.Count == 0 ? [] : [.. _attributes], _selfClosing));
        LastStartTagName = name;
        if (SwitchesContentStates && !InForeignContent)
        {
            State = ContentStateOf(name);
        }
    }

    private static HtmlTokenizerState ContentStateOf(string name)
    {
        return name switch
        {
            "title" or "textarea" => HtmlTokenizerState.Rcdata,
            "style" or "xmp" or "iframe" or "noembed" or "noframes" or "script" => HtmlTokenizerState.Rawtext,
            "plaintext" => HtmlTokenizerState.Plaintext,
            _ => HtmlTokenizerState.Data,
        };
    }

    // ------------------------------------------------------------------ tags and attributes

    private void CreateTag(bool isEndTag)
    {
        _isEndTag = isEndTag;
        _selfClosing = false;
        _endTagHasAttributes = false;
        _hasAttribute = false;
        _attributeLimitReported = false;
        _name.Clear();
        _attributes.Clear();
        _attributeNames.Clear();
    }

    private void StartAttribute()
    {
        CommitAttribute();
        _attributeName.Clear();
        _attributeValue.Clear();
        _hasAttribute = true;
        _attributeKept = false;
        if (_isEndTag)
        {
            _endTagHasAttributes = true;
        }
    }

    // On leaving the attribute name state: a duplicate name is dropped (the first wins), and so is every attribute beyond MaxAttributesPerElement.
    private void FinishAttributeName()
    {
        _attributeKept = false;
        if (_isEndTag)
        {
            return;
        }

        string name = HtmlNames.Intern(_attributeName.AsSpan());
        if (!_attributeNames.Add(name))
        {
            Error(HtmlParseError.DuplicateAttribute);
            return;
        }

        if (_attributes.Count >= _attributeLimit.Value)
        {
            if (!_attributeLimitReported)
            {
                _attributeLimitReported = true;
                _guard.Check(_attributeLimit, _attributes.Count + 1L);
            }

            return;
        }

        _currentAttributeName = name;
        _attributeKept = true;
    }

    private void CommitAttribute()
    {
        if (_hasAttribute && _attributeKept)
        {
            _attributes.Add(new HtmlAttribute(_currentAttributeName, _attributeValue.ToString()));
        }

        _hasAttribute = false;
        _attributeKept = false;
    }

    private readonly void AppendToAttributeValue(char c)
    {
        if (_attributeKept)
        {
            _attributeValue.Append(c);
        }
    }

    private readonly bool IsAppropriateEndTag()
    {
        return LastStartTagName is { } last && _name.AsSpan().SequenceEqual(last);
    }

    // ------------------------------------------------------------------ the state machine

    private void Step()
    {
        switch (State)
        {
            case HtmlTokenizerState.Data:
                DataState();
                break;
            case HtmlTokenizerState.Rcdata:
                RcdataState();
                break;
            case HtmlTokenizerState.Rawtext:
                RawtextState();
                break;
            case HtmlTokenizerState.Plaintext:
                PlaintextState();
                break;
            case HtmlTokenizerState.TagOpen:
                TagOpenState();
                break;
            case HtmlTokenizerState.EndTagOpen:
                EndTagOpenState();
                break;
            case HtmlTokenizerState.TagName:
                TagNameState();
                break;
            case HtmlTokenizerState.RcdataLessThanSign:
                TextLessThanSignState(HtmlTokenizerState.Rcdata, HtmlTokenizerState.RcdataEndTagOpen);
                break;
            case HtmlTokenizerState.RcdataEndTagOpen:
                TextEndTagOpenState(HtmlTokenizerState.Rcdata, HtmlTokenizerState.RcdataEndTagName);
                break;
            case HtmlTokenizerState.RcdataEndTagName:
                TextEndTagNameState(HtmlTokenizerState.Rcdata);
                break;
            case HtmlTokenizerState.RawtextLessThanSign:
                TextLessThanSignState(HtmlTokenizerState.Rawtext, HtmlTokenizerState.RawtextEndTagOpen);
                break;
            case HtmlTokenizerState.RawtextEndTagOpen:
                TextEndTagOpenState(HtmlTokenizerState.Rawtext, HtmlTokenizerState.RawtextEndTagName);
                break;
            case HtmlTokenizerState.RawtextEndTagName:
                TextEndTagNameState(HtmlTokenizerState.Rawtext);
                break;
            case HtmlTokenizerState.BeforeAttributeName:
                BeforeAttributeNameState();
                break;
            case HtmlTokenizerState.AttributeName:
                AttributeNameState();
                break;
            case HtmlTokenizerState.AfterAttributeName:
                AfterAttributeNameState();
                break;
            case HtmlTokenizerState.BeforeAttributeValue:
                BeforeAttributeValueState();
                break;
            case HtmlTokenizerState.AttributeValueDoubleQuoted:
                QuotedAttributeValueState('"', s_doubleQuotedStops);
                break;
            case HtmlTokenizerState.AttributeValueSingleQuoted:
                QuotedAttributeValueState('\'', s_singleQuotedStops);
                break;
            case HtmlTokenizerState.AttributeValueUnquoted:
                UnquotedAttributeValueState();
                break;
            case HtmlTokenizerState.AfterAttributeValueQuoted:
                AfterAttributeValueQuotedState();
                break;
            case HtmlTokenizerState.SelfClosingStartTag:
                SelfClosingStartTagState();
                break;
            case HtmlTokenizerState.BogusComment:
                BogusCommentState();
                break;
            case HtmlTokenizerState.MarkupDeclarationOpen:
                MarkupDeclarationOpenState();
                break;
            case HtmlTokenizerState.CommentStart:
            case HtmlTokenizerState.CommentStartDash:
            case HtmlTokenizerState.Comment:
            case HtmlTokenizerState.CommentLessThanSign:
            case HtmlTokenizerState.CommentLessThanSignBang:
            case HtmlTokenizerState.CommentLessThanSignBangDash:
            case HtmlTokenizerState.CommentLessThanSignBangDashDash:
            case HtmlTokenizerState.CommentEndDash:
            case HtmlTokenizerState.CommentEnd:
            case HtmlTokenizerState.CommentEndBang:
                CommentStates();
                break;
            case HtmlTokenizerState.CdataSection:
            case HtmlTokenizerState.CdataSectionBracket:
            case HtmlTokenizerState.CdataSectionEnd:
                CdataStates();
                break;
            case HtmlTokenizerState.ProcessingInstructionOpen:
            case HtmlTokenizerState.ProcessingInstructionTarget:
            case HtmlTokenizerState.AfterProcessingInstructionTarget:
            case HtmlTokenizerState.ProcessingInstructionData:
            case HtmlTokenizerState.ProcessingInstructionQuestionable:
                ProcessingInstructionStates();
                break;
            case HtmlTokenizerState.CharacterReference:
            case HtmlTokenizerState.NamedCharacterReference:
            case HtmlTokenizerState.AmbiguousAmpersand:
            case HtmlTokenizerState.NumericCharacterReference:
            case HtmlTokenizerState.HexadecimalCharacterReferenceStart:
            case HtmlTokenizerState.HexadecimalCharacterReference:
            case HtmlTokenizerState.DecimalCharacterReference:
            case HtmlTokenizerState.NumericCharacterReferenceEnd:
                CharacterReferenceStates();
                break;
            default:
                DoctypeStates();
                break;
        }
    }

    // 13.2.5.1
    private void DataState()
    {
        if (TryCopyRun(s_dataStops, _text))
        {
            return;
        }

        int c = Consume();
        switch (c)
        {
            case '&':
                _returnState = HtmlTokenizerState.Data;
                State = HtmlTokenizerState.CharacterReference;
                break;
            case '<':
                State = HtmlTokenizerState.TagOpen;
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                EmitCharacter('\0');
                break;
            case Eof:
                EmitEndOfFile();
                break;
            default:
                EmitCharacter((char)c);
                break;
        }
    }

    // 13.2.5.2
    private void RcdataState()
    {
        if (TryCopyRun(s_dataStops, _text))
        {
            return;
        }

        int c = Consume();
        switch (c)
        {
            case '&':
                _returnState = HtmlTokenizerState.Rcdata;
                State = HtmlTokenizerState.CharacterReference;
                break;
            case '<':
                State = HtmlTokenizerState.RcdataLessThanSign;
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                EmitCharacter(ReplacementCharacter);
                break;
            case Eof:
                EmitEndOfFile();
                break;
            default:
                EmitCharacter((char)c);
                break;
        }
    }

    // 13.2.5.3
    private void RawtextState()
    {
        if (TryCopyRun(s_rawtextStops, _text))
        {
            return;
        }

        int c = Consume();
        switch (c)
        {
            case '<':
                State = HtmlTokenizerState.RawtextLessThanSign;
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                EmitCharacter(ReplacementCharacter);
                break;
            case Eof:
                EmitEndOfFile();
                break;
            default:
                EmitCharacter((char)c);
                break;
        }
    }

    // 13.2.5.5
    private void PlaintextState()
    {
        if (TryCopyRun(s_plaintextStops, _text))
        {
            return;
        }

        int c = Consume();
        switch (c)
        {
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                EmitCharacter(ReplacementCharacter);
                break;
            case Eof:
                EmitEndOfFile();
                break;
            default:
                EmitCharacter((char)c);
                break;
        }
    }

    // 13.2.5.6
    private void TagOpenState()
    {
        int c = Consume();
        if (IsAsciiAlpha(c))
        {
            CreateTag(isEndTag: false);
            Reconsume(HtmlTokenizerState.TagName);
            return;
        }

        switch (c)
        {
            case '!':
                State = HtmlTokenizerState.MarkupDeclarationOpen;
                break;
            case '/':
                State = HtmlTokenizerState.EndTagOpen;
                break;
            case '?':
                _temp.Clear();
                State = HtmlTokenizerState.ProcessingInstructionOpen;
                break;
            case Eof:
                Error(HtmlParseError.EofBeforeTagName);
                EmitCharacter('<');
                EmitEndOfFile();
                break;
            default:
                Error(HtmlParseError.InvalidFirstCharacterOfTagName);
                EmitCharacter('<');
                Reconsume(HtmlTokenizerState.Data);
                break;
        }
    }

    // 13.2.5.7
    private void EndTagOpenState()
    {
        int c = Consume();
        if (IsAsciiAlpha(c))
        {
            CreateTag(isEndTag: true);
            Reconsume(HtmlTokenizerState.TagName);
            return;
        }

        switch (c)
        {
            case '>':
                Error(HtmlParseError.MissingEndTagName);
                State = HtmlTokenizerState.Data;
                break;
            case Eof:
                Error(HtmlParseError.EofBeforeTagName);
                EmitCharacters("</");
                EmitEndOfFile();
                break;
            default:
                Error(HtmlParseError.InvalidFirstCharacterOfTagName);
                _data.Clear();
                Reconsume(HtmlTokenizerState.BogusComment);
                break;
        }
    }

    // 13.2.5.8
    private void TagNameState()
    {
        int c = Consume();
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                State = HtmlTokenizerState.BeforeAttributeName;
                break;
            case '/':
                State = HtmlTokenizerState.SelfClosingStartTag;
                break;
            case '>':
                EmitTag();
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                _name.Append(ReplacementCharacter);
                break;
            case Eof:
                Error(HtmlParseError.EofInTag);
                EmitEndOfFile();
                break;
            default:
                _name.Append(IsAsciiUpper(c) ? ToLower(c) : (char)c);
                break;
        }
    }

    // 13.2.5.9 and 13.2.5.12
    private void TextLessThanSignState(HtmlTokenizerState text, HtmlTokenizerState endTagOpen)
    {
        int c = Consume();
        if (c == '/')
        {
            _temp.Clear();
            State = endTagOpen;
            return;
        }

        EmitCharacter('<');
        Reconsume(text);
    }

    // 13.2.5.10 and 13.2.5.13
    private void TextEndTagOpenState(HtmlTokenizerState text, HtmlTokenizerState endTagName)
    {
        int c = Consume();
        if (IsAsciiAlpha(c))
        {
            CreateTag(isEndTag: true);
            Reconsume(endTagName);
            return;
        }

        EmitCharacters("</");
        Reconsume(text);
    }

    // 13.2.5.11 and 13.2.5.14
    private void TextEndTagNameState(HtmlTokenizerState text)
    {
        int c = Consume();
        if (IsWhitespace(c) && IsAppropriateEndTag())
        {
            State = HtmlTokenizerState.BeforeAttributeName;
            return;
        }

        if (c == '/' && IsAppropriateEndTag())
        {
            State = HtmlTokenizerState.SelfClosingStartTag;
            return;
        }

        if (c == '>' && IsAppropriateEndTag())
        {
            EmitTag();
            return;
        }

        if (IsAsciiAlpha(c))
        {
            _name.Append(IsAsciiUpper(c) ? ToLower(c) : (char)c);
            _temp.Append((char)c);
            return;
        }

        EmitCharacters("</");
        EmitCharacters(_temp.AsSpan());
        Reconsume(text);
    }

    // 13.2.5.32
    private void BeforeAttributeNameState()
    {
        int c = Consume();
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                break;
            case '/' or '>' or Eof:
                Reconsume(HtmlTokenizerState.AfterAttributeName);
                break;
            case '=':
                Error(HtmlParseError.UnexpectedEqualsSignBeforeAttributeName);
                StartAttribute();
                _attributeName.Append('=');
                State = HtmlTokenizerState.AttributeName;
                break;
            default:
                StartAttribute();
                Reconsume(HtmlTokenizerState.AttributeName);
                break;
        }
    }

    // 13.2.5.33
    private void AttributeNameState()
    {
        int c = Consume();
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ' or '/' or '>' or Eof:
                FinishAttributeName();
                Reconsume(HtmlTokenizerState.AfterAttributeName);
                break;
            case '=':
                FinishAttributeName();
                State = HtmlTokenizerState.BeforeAttributeValue;
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                _attributeName.Append(ReplacementCharacter);
                break;
            case '"' or '\'' or '<':
                Error(HtmlParseError.UnexpectedCharacterInAttributeName);
                _attributeName.Append((char)c);
                break;
            default:
                _attributeName.Append(IsAsciiUpper(c) ? ToLower(c) : (char)c);
                break;
        }
    }

    // 13.2.5.34
    private void AfterAttributeNameState()
    {
        int c = Consume();
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                break;
            case '/':
                State = HtmlTokenizerState.SelfClosingStartTag;
                break;
            case '=':
                State = HtmlTokenizerState.BeforeAttributeValue;
                break;
            case '>':
                EmitTag();
                break;
            case Eof:
                Error(HtmlParseError.EofInTag);
                EmitEndOfFile();
                break;
            default:
                StartAttribute();
                Reconsume(HtmlTokenizerState.AttributeName);
                break;
        }
    }

    // 13.2.5.35
    private void BeforeAttributeValueState()
    {
        int c = Consume();
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                break;
            case '"':
                State = HtmlTokenizerState.AttributeValueDoubleQuoted;
                break;
            case '\'':
                State = HtmlTokenizerState.AttributeValueSingleQuoted;
                break;
            case '>':
                Error(HtmlParseError.MissingAttributeValue);
                EmitTag();
                break;
            default:
                Reconsume(HtmlTokenizerState.AttributeValueUnquoted);
                break;
        }
    }

    // 13.2.5.36 and 13.2.5.37
    private void QuotedAttributeValueState(char quote, SearchValues<char> stops)
    {
        if (_attributeKept ? TryCopyRun(stops, _attributeValue) : TrySkipRun(stops))
        {
            return;
        }

        int c = Consume();
        if (c == quote)
        {
            State = HtmlTokenizerState.AfterAttributeValueQuoted;
            return;
        }

        switch (c)
        {
            case '&':
                _returnState = State;
                State = HtmlTokenizerState.CharacterReference;
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                AppendToAttributeValue(ReplacementCharacter);
                break;
            case Eof:
                Error(HtmlParseError.EofInTag);
                EmitEndOfFile();
                break;
            default:
                AppendToAttributeValue((char)c);
                break;
        }
    }

    // Moves past a run of characters that a dropped attribute value would append.
    private bool TrySkipRun(SearchValues<char> stops)
    {
        if (_reconsume)
        {
            return false;
        }

        ReadOnlySpan<char> rest = _input[_position..];
        int length = rest.IndexOfAny(stops);
        if (length < 0)
        {
            length = rest.Length;
        }

        _position += length;
        return length > 0;
    }

    // 13.2.5.38
    private void UnquotedAttributeValueState()
    {
        int c = Consume();
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                State = HtmlTokenizerState.BeforeAttributeName;
                break;
            case '&':
                _returnState = HtmlTokenizerState.AttributeValueUnquoted;
                State = HtmlTokenizerState.CharacterReference;
                break;
            case '>':
                EmitTag();
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                AppendToAttributeValue(ReplacementCharacter);
                break;
            case '"' or '\'' or '<' or '=' or '`':
                Error(HtmlParseError.UnexpectedCharacterInUnquotedAttributeValue);
                AppendToAttributeValue((char)c);
                break;
            case Eof:
                Error(HtmlParseError.EofInTag);
                EmitEndOfFile();
                break;
            default:
                AppendToAttributeValue((char)c);
                break;
        }
    }

    // 13.2.5.39
    private void AfterAttributeValueQuotedState()
    {
        int c = Consume();
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                State = HtmlTokenizerState.BeforeAttributeName;
                break;
            case '/':
                State = HtmlTokenizerState.SelfClosingStartTag;
                break;
            case '>':
                EmitTag();
                break;
            case Eof:
                Error(HtmlParseError.EofInTag);
                EmitEndOfFile();
                break;
            default:
                Error(HtmlParseError.MissingWhitespaceBetweenAttributes);
                Reconsume(HtmlTokenizerState.BeforeAttributeName);
                break;
        }
    }

    // 13.2.5.40
    private void SelfClosingStartTagState()
    {
        int c = Consume();
        switch (c)
        {
            case '>':
                _selfClosing = true;
                EmitTag();
                break;
            case Eof:
                Error(HtmlParseError.EofInTag);
                EmitEndOfFile();
                break;
            default:
                Error(HtmlParseError.UnexpectedSolidusInTag);
                Reconsume(HtmlTokenizerState.BeforeAttributeName);
                break;
        }
    }

    // 13.2.5.41
    private void BogusCommentState()
    {
        int c = Consume();
        switch (c)
        {
            case '>':
                State = HtmlTokenizerState.Data;
                EmitComment();
                break;
            case Eof:
                EmitComment();
                EmitEndOfFile();
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                _data.Append(ReplacementCharacter);
                break;
            default:
                _data.Append((char)c);
                break;
        }
    }

    // 13.2.5.42: looks ahead without consuming.
    private void MarkupDeclarationOpenState()
    {
        ReadOnlySpan<char> rest = _input[_position..];
        if (rest.StartsWith("--"))
        {
            _position += 2;
            _data.Clear();
            State = HtmlTokenizerState.CommentStart;
            return;
        }

        if (rest.Length >= 7 && Ascii.EqualsIgnoreCase(rest[..7], "DOCTYPE"))
        {
            _position += 7;
            State = HtmlTokenizerState.Doctype;
            return;
        }

        if (rest.StartsWith("[CDATA["))
        {
            _position += 7;
            if (InForeignContent)
            {
                State = HtmlTokenizerState.CdataSection;
                return;
            }

            Error(HtmlParseError.CdataInHtmlContent);
            _data.Clear();
            _data.Append("[CDATA[");
            State = HtmlTokenizerState.BogusComment;
            return;
        }

        Error(HtmlParseError.IncorrectlyOpenedComment);
        _data.Clear();
        State = HtmlTokenizerState.BogusComment;
    }

    // 13.2.5.43 to 13.2.5.52
    private void CommentStates()
    {
        if (State == HtmlTokenizerState.Comment && TryCopyRun(s_commentStops, _data))
        {
            return;
        }

        int c = Consume();
        switch (State)
        {
            case HtmlTokenizerState.CommentStart:
                if (c == '-')
                {
                    State = HtmlTokenizerState.CommentStartDash;
                }
                else if (c == '>')
                {
                    Error(HtmlParseError.AbruptClosingOfEmptyComment);
                    State = HtmlTokenizerState.Data;
                    EmitComment();
                }
                else
                {
                    Reconsume(HtmlTokenizerState.Comment);
                }

                break;
            case HtmlTokenizerState.CommentStartDash:
                if (c == '-')
                {
                    State = HtmlTokenizerState.CommentEnd;
                }
                else if (c == '>')
                {
                    Error(HtmlParseError.AbruptClosingOfEmptyComment);
                    State = HtmlTokenizerState.Data;
                    EmitComment();
                }
                else if (c == Eof)
                {
                    EndOfFileInComment();
                }
                else
                {
                    _data.Append('-');
                    Reconsume(HtmlTokenizerState.Comment);
                }

                break;
            case HtmlTokenizerState.Comment:
                CommentState(c);
                break;
            case HtmlTokenizerState.CommentLessThanSign:
                if (c == '!')
                {
                    _data.Append('!');
                    State = HtmlTokenizerState.CommentLessThanSignBang;
                }
                else if (c == '<')
                {
                    _data.Append('<');
                }
                else
                {
                    Reconsume(HtmlTokenizerState.Comment);
                }

                break;
            case HtmlTokenizerState.CommentLessThanSignBang:
                if (c == '-')
                {
                    State = HtmlTokenizerState.CommentLessThanSignBangDash;
                }
                else
                {
                    Reconsume(HtmlTokenizerState.Comment);
                }

                break;
            case HtmlTokenizerState.CommentLessThanSignBangDash:
                if (c == '-')
                {
                    State = HtmlTokenizerState.CommentLessThanSignBangDashDash;
                }
                else
                {
                    Reconsume(HtmlTokenizerState.CommentEndDash);
                }

                break;
            case HtmlTokenizerState.CommentLessThanSignBangDashDash:
                if (c is not ('>' or Eof))
                {
                    Error(HtmlParseError.NestedComment);
                }

                Reconsume(HtmlTokenizerState.CommentEnd);
                break;
            case HtmlTokenizerState.CommentEndDash:
                if (c == '-')
                {
                    State = HtmlTokenizerState.CommentEnd;
                }
                else if (c == Eof)
                {
                    EndOfFileInComment();
                }
                else
                {
                    _data.Append('-');
                    Reconsume(HtmlTokenizerState.Comment);
                }

                break;
            case HtmlTokenizerState.CommentEnd:
                CommentEndState(c);
                break;
            default:
                CommentEndBangState(c);
                break;
        }
    }

    // 13.2.5.45
    private void CommentState(int c)
    {
        switch (c)
        {
            case '<':
                _data.Append('<');
                State = HtmlTokenizerState.CommentLessThanSign;
                break;
            case '-':
                State = HtmlTokenizerState.CommentEndDash;
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                _data.Append(ReplacementCharacter);
                break;
            case Eof:
                EndOfFileInComment();
                break;
            default:
                _data.Append((char)c);
                break;
        }
    }

    // 13.2.5.51
    private void CommentEndState(int c)
    {
        switch (c)
        {
            case '>':
                State = HtmlTokenizerState.Data;
                EmitComment();
                break;
            case '!':
                State = HtmlTokenizerState.CommentEndBang;
                break;
            case '-':
                _data.Append('-');
                break;
            case Eof:
                EndOfFileInComment();
                break;
            default:
                _data.Append("--");
                Reconsume(HtmlTokenizerState.Comment);
                break;
        }
    }

    // 13.2.5.52
    private void CommentEndBangState(int c)
    {
        switch (c)
        {
            case '-':
                _data.Append("--!");
                State = HtmlTokenizerState.CommentEndDash;
                break;
            case '>':
                Error(HtmlParseError.IncorrectlyClosedComment);
                State = HtmlTokenizerState.Data;
                EmitComment();
                break;
            case Eof:
                EndOfFileInComment();
                break;
            default:
                _data.Append("--!");
                Reconsume(HtmlTokenizerState.Comment);
                break;
        }
    }

    private void EndOfFileInComment()
    {
        Error(HtmlParseError.EofInComment);
        EmitComment();
        EmitEndOfFile();
    }

    // 13.2.5.53 to 13.2.5.68
    private void DoctypeStates()
    {
        int c = Consume();
        switch (State)
        {
            case HtmlTokenizerState.Doctype:
                if (IsWhitespace(c))
                {
                    State = HtmlTokenizerState.BeforeDoctypeName;
                }
                else if (c == '>')
                {
                    Reconsume(HtmlTokenizerState.BeforeDoctypeName);
                }
                else if (c == Eof)
                {
                    Error(HtmlParseError.EofInDoctype);
                    CreateDoctype();
                    _forceQuirks = true;
                    EmitDoctype();
                    EmitEndOfFile();
                }
                else
                {
                    Error(HtmlParseError.MissingWhitespaceBeforeDoctypeName);
                    Reconsume(HtmlTokenizerState.BeforeDoctypeName);
                }

                break;
            case HtmlTokenizerState.BeforeDoctypeName:
                BeforeDoctypeNameState(c);
                break;
            case HtmlTokenizerState.DoctypeName:
                DoctypeNameState(c);
                break;
            case HtmlTokenizerState.AfterDoctypeName:
                AfterDoctypeNameState(c);
                break;
            case HtmlTokenizerState.AfterDoctypePublicKeyword:
            case HtmlTokenizerState.AfterDoctypeSystemKeyword:
                AfterDoctypeKeywordState(c, State == HtmlTokenizerState.AfterDoctypeSystemKeyword);
                break;
            case HtmlTokenizerState.BeforeDoctypePublicIdentifier:
            case HtmlTokenizerState.BeforeDoctypeSystemIdentifier:
                BeforeDoctypeIdentifierState(c, State == HtmlTokenizerState.BeforeDoctypeSystemIdentifier);
                break;
            case HtmlTokenizerState.DoctypePublicIdentifierDoubleQuoted:
            case HtmlTokenizerState.DoctypePublicIdentifierSingleQuoted:
            case HtmlTokenizerState.DoctypeSystemIdentifierDoubleQuoted:
            case HtmlTokenizerState.DoctypeSystemIdentifierSingleQuoted:
                DoctypeIdentifierState(c);
                break;
            case HtmlTokenizerState.AfterDoctypePublicIdentifier:
            case HtmlTokenizerState.BetweenDoctypePublicAndSystemIdentifiers:
                AfterDoctypePublicIdentifierState(c, between: State == HtmlTokenizerState.BetweenDoctypePublicAndSystemIdentifiers);
                break;
            case HtmlTokenizerState.AfterDoctypeSystemIdentifier:
                if (IsWhitespace(c))
                {
                    break;
                }

                if (c == '>')
                {
                    State = HtmlTokenizerState.Data;
                    EmitDoctype();
                }
                else if (c == Eof)
                {
                    EndOfFileInDoctype();
                }
                else
                {
                    Error(HtmlParseError.UnexpectedCharacterAfterDoctypeSystemIdentifier);
                    Reconsume(HtmlTokenizerState.BogusDoctype);
                }

                break;
            default:
                BogusDoctypeState(c);
                break;
        }
    }

    private void CreateDoctype()
    {
        _name.Clear();
        _publicIdentifier.Clear();
        _systemIdentifier.Clear();
        _hasDoctypeName = false;
        _hasPublicIdentifier = false;
        _hasSystemIdentifier = false;
        _forceQuirks = false;
    }

    private void EndOfFileInDoctype()
    {
        Error(HtmlParseError.EofInDoctype);
        _forceQuirks = true;
        EmitDoctype();
        EmitEndOfFile();
    }

    // 13.2.5.54
    private void BeforeDoctypeNameState(int c)
    {
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                CreateDoctype();
                _hasDoctypeName = true;
                _name.Append(ReplacementCharacter);
                State = HtmlTokenizerState.DoctypeName;
                break;
            case '>':
                Error(HtmlParseError.MissingDoctypeName);
                CreateDoctype();
                _forceQuirks = true;
                State = HtmlTokenizerState.Data;
                EmitDoctype();
                break;
            case Eof:
                CreateDoctype();
                EndOfFileInDoctype();
                break;
            default:
                CreateDoctype();
                _hasDoctypeName = true;
                _name.Append(IsAsciiUpper(c) ? ToLower(c) : (char)c);
                State = HtmlTokenizerState.DoctypeName;
                break;
        }
    }

    // 13.2.5.55
    private void DoctypeNameState(int c)
    {
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                State = HtmlTokenizerState.AfterDoctypeName;
                break;
            case '>':
                State = HtmlTokenizerState.Data;
                EmitDoctype();
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                _name.Append(ReplacementCharacter);
                break;
            case Eof:
                EndOfFileInDoctype();
                break;
            default:
                _name.Append(IsAsciiUpper(c) ? ToLower(c) : (char)c);
                break;
        }
    }

    // 13.2.5.56
    private void AfterDoctypeNameState(int c)
    {
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                return;
            case '>':
                State = HtmlTokenizerState.Data;
                EmitDoctype();
                return;
            case Eof:
                EndOfFileInDoctype();
                return;
            default:
                break;
        }

        // The six characters starting from the current input character, which is _input[_position - 1]: it is neither a newline nor the end.
        int start = _position - 1;
        ReadOnlySpan<char> six = _input.Length - start >= 6 ? _input.Slice(start, 6) : [];
        if (!six.IsEmpty && Ascii.EqualsIgnoreCase(six, "PUBLIC"))
        {
            _position = start + 6;
            State = HtmlTokenizerState.AfterDoctypePublicKeyword;
        }
        else if (!six.IsEmpty && Ascii.EqualsIgnoreCase(six, "SYSTEM"))
        {
            _position = start + 6;
            State = HtmlTokenizerState.AfterDoctypeSystemKeyword;
        }
        else
        {
            Error(HtmlParseError.InvalidCharacterSequenceAfterDoctypeName);
            _forceQuirks = true;
            Reconsume(HtmlTokenizerState.BogusDoctype);
        }
    }

    // 13.2.5.57 and 13.2.5.63
    private void AfterDoctypeKeywordState(int c, bool system)
    {
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                State = system ? HtmlTokenizerState.BeforeDoctypeSystemIdentifier : HtmlTokenizerState.BeforeDoctypePublicIdentifier;
                break;
            case '"' or '\'':
                Error(system ? HtmlParseError.MissingWhitespaceAfterDoctypeSystemKeyword : HtmlParseError.MissingWhitespaceAfterDoctypePublicKeyword);
                StartDoctypeIdentifier(system, c);
                break;
            case '>':
                Error(system ? HtmlParseError.MissingDoctypeSystemIdentifier : HtmlParseError.MissingDoctypePublicIdentifier);
                _forceQuirks = true;
                State = HtmlTokenizerState.Data;
                EmitDoctype();
                break;
            case Eof:
                EndOfFileInDoctype();
                break;
            default:
                Error(system ? HtmlParseError.MissingQuoteBeforeDoctypeSystemIdentifier : HtmlParseError.MissingQuoteBeforeDoctypePublicIdentifier);
                _forceQuirks = true;
                Reconsume(HtmlTokenizerState.BogusDoctype);
                break;
        }
    }

    // 13.2.5.58 and 13.2.5.64
    private void BeforeDoctypeIdentifierState(int c, bool system)
    {
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                break;
            case '"' or '\'':
                StartDoctypeIdentifier(system, c);
                break;
            case '>':
                Error(system ? HtmlParseError.MissingDoctypeSystemIdentifier : HtmlParseError.MissingDoctypePublicIdentifier);
                _forceQuirks = true;
                State = HtmlTokenizerState.Data;
                EmitDoctype();
                break;
            case Eof:
                EndOfFileInDoctype();
                break;
            default:
                Error(system ? HtmlParseError.MissingQuoteBeforeDoctypeSystemIdentifier : HtmlParseError.MissingQuoteBeforeDoctypePublicIdentifier);
                _forceQuirks = true;
                Reconsume(HtmlTokenizerState.BogusDoctype);
                break;
        }
    }

    // Sets the identifier to the empty string (not missing) and switches to its quoted state.
    private void StartDoctypeIdentifier(bool system, int quote)
    {
        if (system)
        {
            _hasSystemIdentifier = true;
            _systemIdentifier.Clear();
            State = quote == '"' ? HtmlTokenizerState.DoctypeSystemIdentifierDoubleQuoted : HtmlTokenizerState.DoctypeSystemIdentifierSingleQuoted;
        }
        else
        {
            _hasPublicIdentifier = true;
            _publicIdentifier.Clear();
            State = quote == '"' ? HtmlTokenizerState.DoctypePublicIdentifierDoubleQuoted : HtmlTokenizerState.DoctypePublicIdentifierSingleQuoted;
        }
    }

    // 13.2.5.59, 13.2.5.60, 13.2.5.65 and 13.2.5.66
    private void DoctypeIdentifierState(int c)
    {
        bool system = State is HtmlTokenizerState.DoctypeSystemIdentifierDoubleQuoted or HtmlTokenizerState.DoctypeSystemIdentifierSingleQuoted;
        char quote = State is HtmlTokenizerState.DoctypePublicIdentifierDoubleQuoted or HtmlTokenizerState.DoctypeSystemIdentifierDoubleQuoted ? '"' : '\'';
        CharBuffer identifier = system ? _systemIdentifier : _publicIdentifier;
        if (c == quote)
        {
            State = system ? HtmlTokenizerState.AfterDoctypeSystemIdentifier : HtmlTokenizerState.AfterDoctypePublicIdentifier;
            return;
        }

        switch (c)
        {
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                identifier.Append(ReplacementCharacter);
                break;
            case '>':
                Error(system ? HtmlParseError.AbruptDoctypeSystemIdentifier : HtmlParseError.AbruptDoctypePublicIdentifier);
                _forceQuirks = true;
                State = HtmlTokenizerState.Data;
                EmitDoctype();
                break;
            case Eof:
                EndOfFileInDoctype();
                break;
            default:
                identifier.Append((char)c);
                break;
        }
    }

    // 13.2.5.61 and 13.2.5.62
    private void AfterDoctypePublicIdentifierState(int c, bool between)
    {
        switch (c)
        {
            case '\t' or '\n' or '\f' or ' ':
                if (!between)
                {
                    State = HtmlTokenizerState.BetweenDoctypePublicAndSystemIdentifiers;
                }

                break;
            case '>':
                State = HtmlTokenizerState.Data;
                EmitDoctype();
                break;
            case '"' or '\'':
                if (!between)
                {
                    Error(HtmlParseError.MissingWhitespaceBetweenDoctypePublicAndSystemIdentifiers);
                }

                StartDoctypeIdentifier(system: true, c);
                break;
            case Eof:
                EndOfFileInDoctype();
                break;
            default:
                Error(HtmlParseError.MissingQuoteBeforeDoctypeSystemIdentifier);
                _forceQuirks = true;
                Reconsume(HtmlTokenizerState.BogusDoctype);
                break;
        }
    }

    // 13.2.5.68
    private void BogusDoctypeState(int c)
    {
        switch (c)
        {
            case '>':
                State = HtmlTokenizerState.Data;
                EmitDoctype();
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                break;
            case Eof:
                EmitDoctype();
                EmitEndOfFile();
                break;
            default:
                break;
        }
    }

    // 13.2.5.69 to 13.2.5.71
    private void CdataStates()
    {
        int c = Consume();
        switch (State)
        {
            case HtmlTokenizerState.CdataSection:
                if (c == ']')
                {
                    State = HtmlTokenizerState.CdataSectionBracket;
                }
                else if (c == Eof)
                {
                    Error(HtmlParseError.EofInCdata);
                    EmitEndOfFile();
                }
                else
                {
                    EmitCharacter((char)c);
                }

                break;
            case HtmlTokenizerState.CdataSectionBracket:
                if (c == ']')
                {
                    State = HtmlTokenizerState.CdataSectionEnd;
                }
                else
                {
                    EmitCharacter(']');
                    Reconsume(HtmlTokenizerState.CdataSection);
                }

                break;
            default:
                if (c == ']')
                {
                    EmitCharacter(']');
                }
                else if (c == '>')
                {
                    State = HtmlTokenizerState.Data;
                }
                else
                {
                    EmitCharacters("]]");
                    Reconsume(HtmlTokenizerState.CdataSection);
                }

                break;
        }
    }

    // 13.2.5.72 to 13.2.5.76
    private void ProcessingInstructionStates()
    {
        int c = Consume();
        switch (State)
        {
            case HtmlTokenizerState.ProcessingInstructionOpen:
                if (IsAsciiAlpha(c) || c == '_')
                {
                    Reconsume(HtmlTokenizerState.ProcessingInstructionTarget);
                }
                else if (c == Eof)
                {
                    Error(HtmlParseError.EofInProcessingInstruction);
                    EmitEndOfFile();
                }
                else
                {
                    Error(HtmlParseError.InvalidFirstCharacterOfProcessingInstructionTarget);
                    ConvertTemporaryBufferToComment();
                    Reconsume(HtmlTokenizerState.BogusComment);
                }

                break;
            case HtmlTokenizerState.ProcessingInstructionTarget:
                ProcessingInstructionTargetState(c);
                break;
            case HtmlTokenizerState.AfterProcessingInstructionTarget:
                if (!IsWhitespace(c))
                {
                    Reconsume(HtmlTokenizerState.ProcessingInstructionData);
                }

                break;
            case HtmlTokenizerState.ProcessingInstructionData:
                if (c == '?')
                {
                    State = HtmlTokenizerState.ProcessingInstructionQuestionable;
                }
                else if (c == '>')
                {
                    State = HtmlTokenizerState.Data;
                    EmitToken(HtmlToken.ProcessingInstruction(_processingInstructionTarget, _data.ToString()));
                }
                else if (c == Eof)
                {
                    Error(HtmlParseError.EofInProcessingInstruction);
                    EmitEndOfFile();
                }
                else
                {
                    _data.Append((char)c);
                }

                break;
            default:
                if (c == '>')
                {
                    State = HtmlTokenizerState.Data;
                    EmitToken(HtmlToken.ProcessingInstruction(_processingInstructionTarget, _data.ToString()));
                }
                else if (c == Eof)
                {
                    Error(HtmlParseError.EofInProcessingInstruction);
                    EmitEndOfFile();
                }
                else
                {
                    _data.Append('?');
                    Reconsume(HtmlTokenizerState.ProcessingInstructionData);
                }

                break;
        }
    }

    // 13.2.5.73
    private void ProcessingInstructionTargetState(int c)
    {
        if (IsWhitespace(c) || c is '?' or '>')
        {
            ReadOnlySpan<char> target = _temp.AsSpan();
            if (Ascii.EqualsIgnoreCase(target, "xml") || Ascii.EqualsIgnoreCase(target, "xml-stylesheet"))
            {
                Error(HtmlParseError.DisallowedProcessingInstructionTarget);
                ConvertTemporaryBufferToComment();
                Reconsume(HtmlTokenizerState.BogusComment);
                return;
            }

            _processingInstructionTarget = target.ToString();
            _data.Clear();
            Reconsume(HtmlTokenizerState.AfterProcessingInstructionTarget);
            return;
        }

        if (IsAsciiAlphanumeric(c) || c is '-' or '_')
        {
            _temp.Append((char)c);
            return;
        }

        if (c == Eof)
        {
            Error(HtmlParseError.EofInProcessingInstruction);
            EmitEndOfFile();
            return;
        }

        Error(HtmlParseError.InvalidProcessingInstructionTarget);
        ConvertTemporaryBufferToComment();
        Reconsume(HtmlTokenizerState.BogusComment);
    }

    // "Convert the temporary buffer to a comment": a comment token whose data is "?" and the temporary buffer.
    private readonly void ConvertTemporaryBufferToComment()
    {
        _data.Clear();
        _data.Append('?');
        _data.Append(_temp.AsSpan());
    }

    // 13.2.5.77 to 13.2.5.84
    private void CharacterReferenceStates()
    {
        switch (State)
        {
            case HtmlTokenizerState.CharacterReference:
                CharacterReferenceState();
                break;
            case HtmlTokenizerState.NamedCharacterReference:
                NamedCharacterReferenceState();
                break;
            case HtmlTokenizerState.AmbiguousAmpersand:
                AmbiguousAmpersandState();
                break;
            case HtmlTokenizerState.NumericCharacterReference:
                NumericCharacterReferenceState();
                break;
            case HtmlTokenizerState.HexadecimalCharacterReferenceStart:
                int c = Consume();
                if (c != Eof && char.IsAsciiHexDigit((char)c))
                {
                    Reconsume(HtmlTokenizerState.HexadecimalCharacterReference);
                }
                else
                {
                    AbsenceOfDigits();
                }

                break;
            case HtmlTokenizerState.HexadecimalCharacterReference:
            case HtmlTokenizerState.DecimalCharacterReference:
                DigitsState(State == HtmlTokenizerState.HexadecimalCharacterReference);
                break;
            default:
                NumericCharacterReferenceEndState();
                break;
        }
    }

    // 13.2.5.77
    private void CharacterReferenceState()
    {
        _temp.Clear();
        _temp.Append('&');
        int c = Consume();
        if (IsAsciiAlphanumeric(c))
        {
            Reconsume(HtmlTokenizerState.NamedCharacterReference);
        }
        else if (c == '#')
        {
            _temp.Append('#');
            State = HtmlTokenizerState.NumericCharacterReference;
        }
        else
        {
            FlushCodePointsConsumedAsCharacterReference();
            Reconsume(_returnState);
        }
    }

    // 13.2.5.78: entered by reconsuming the first ASCII alphanumeric, which is _input[_position - 1].
    private void NamedCharacterReferenceState()
    {
        _reconsume = false;
        int start = _position - 1;
        if (!CharacterReferences.TryMatchNamed(_input[start..], out int length, out ReadOnlySpan<char> value))
        {
            // Nothing matched: no character is consumed beyond the ampersand, and the ambiguous ampersand state reads the alphanumerics.
            _position = start;
            FlushCodePointsConsumedAsCharacterReference();
            State = HtmlTokenizerState.AmbiguousAmpersand;
            return;
        }

        ReadOnlySpan<char> name = _input.Slice(start, length);
        _position = start + length;
        _temp.Append(name);
        _current = name[^1];
        bool endsWithSemicolon = name[^1] == ';';
        if (IsAttributeValueState(_returnState) && !endsWithSemicolon && _position < _input.Length && (_input[_position] == '=' || IsAsciiAlphanumeric(_input[_position])))
        {
            // For historical reasons the reference stays literal in an attribute value (FR-IMP-343).
            FlushCodePointsConsumedAsCharacterReference();
            State = _returnState;
            return;
        }

        if (!endsWithSemicolon)
        {
            Error(HtmlParseError.MissingSemicolonAfterCharacterReference);
        }

        _temp.Clear();
        _temp.Append(value);
        FlushCodePointsConsumedAsCharacterReference();
        State = _returnState;
    }

    // 13.2.5.79
    private void AmbiguousAmpersandState()
    {
        int c = Consume();
        if (IsAsciiAlphanumeric(c))
        {
            if (IsAttributeValueState(_returnState))
            {
                AppendToAttributeValue((char)c);
            }
            else
            {
                EmitCharacter((char)c);
            }

            return;
        }

        if (c == ';')
        {
            Error(HtmlParseError.UnknownNamedCharacterReference);
        }

        Reconsume(_returnState);
    }

    // 13.2.5.80
    private void NumericCharacterReferenceState()
    {
        _code = 0;
        int c = Consume();
        if (c is 'x' or 'X')
        {
            _temp.Append((char)c);
            State = HtmlTokenizerState.HexadecimalCharacterReferenceStart;
        }
        else if (c is >= '0' and <= '9')
        {
            Reconsume(HtmlTokenizerState.DecimalCharacterReference);
        }
        else
        {
            AbsenceOfDigits();
        }
    }

    // The "anything else" of 13.2.5.80 and 13.2.5.81; the current input character is reconsumed in the return state.
    private void AbsenceOfDigits()
    {
        Error(HtmlParseError.AbsenceOfDigitsInNumericCharacterReference);
        FlushCodePointsConsumedAsCharacterReference();
        Reconsume(_returnState);
    }

    // 13.2.5.82 and 13.2.5.83; the code saturates above U+10FFFF so that it cannot overflow.
    private void DigitsState(bool hexadecimal)
    {
        int c = Consume();
        int digit = c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'A' and <= 'F' when hexadecimal => c - 0x37,
            >= 'a' and <= 'f' when hexadecimal => c - 0x57,
            _ => -1,
        };
        if (digit >= 0)
        {
            _code = Math.Min((_code * (hexadecimal ? 16 : 10)) + digit, CharacterReferences.Saturated);
            return;
        }

        if (c == ';')
        {
            State = HtmlTokenizerState.NumericCharacterReferenceEnd;
            return;
        }

        Error(HtmlParseError.MissingSemicolonAfterCharacterReference);
        Reconsume(HtmlTokenizerState.NumericCharacterReferenceEnd);
    }

    // 13.2.5.84: consumes nothing, so a pending reconsume carries over to the return state.
    private void NumericCharacterReferenceEndState()
    {
        int codePoint = CharacterReferences.ResolveNumeric(_code, out HtmlParseError error);
        if (error != HtmlParseError.None)
        {
            Error(error);
        }

        _temp.Clear();
        Span<char> utf16 = stackalloc char[2];
        int length = new Rune(codePoint).EncodeToUtf16(utf16);
        _temp.Append(utf16[..length]);
        FlushCodePointsConsumedAsCharacterReference();
        State = _returnState;
    }

    private readonly void FlushCodePointsConsumedAsCharacterReference()
    {
        if (IsAttributeValueState(_returnState))
        {
            if (_attributeKept)
            {
                _attributeValue.Append(_temp.AsSpan());
            }
        }
        else
        {
            _text.Append(_temp.AsSpan());
        }
    }
}

/// <summary>A growable buffer of characters for the tokens that the tokenizer builds; it grows to at most the length of the input it copies from.</summary>
internal sealed class CharBuffer
{
    private char[] _chars = new char[16];

    /// <summary>Gets the number of characters in the buffer.</summary>
    public int Length { get; private set; }

    /// <summary>Gets the characters.</summary>
    /// <returns>The characters, valid until the buffer changes.</returns>
    public ReadOnlySpan<char> AsSpan()
    {
        return _chars.AsSpan(0, Length);
    }

    /// <summary>Appends a character.</summary>
    /// <param name="c">The character.</param>
    public void Append(char c)
    {
        if (Length == _chars.Length)
        {
            Grow(1);
        }

        _chars[Length++] = c;
    }

    /// <summary>Appends characters.</summary>
    /// <param name="characters">The characters.</param>
    public void Append(ReadOnlySpan<char> characters)
    {
        if (characters.Length > _chars.Length - Length)
        {
            Grow(characters.Length);
        }

        characters.CopyTo(_chars.AsSpan(Length));
        Length += characters.Length;
    }

    /// <summary>Empties the buffer and keeps its storage.</summary>
    public void Clear()
    {
        Length = 0;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Length == 0 ? string.Empty : new string(_chars, 0, Length);
    }

    private void Grow(int extra)
    {
        int needed = checked(Length + extra);
        int doubled = (int)Math.Min((long)_chars.Length * 2, Array.MaxLength);
        char[] larger = new char[Math.Max(needed, doubled)];
        _chars.AsSpan(0, Length).CopyTo(larger);
        _chars = larger;
    }
}

/// <summary>The names of common elements and attributes, so that the tokenizer hands out one string instance per name instead of allocating one per tag.</summary>
internal static class HtmlNames
{
    private static readonly FrozenSet<string> s_names = FrozenSet.Create(
        StringComparer.Ordinal,
        "a", "abbr", "address", "area", "article", "aside", "b", "base", "bdi", "bdo", "big", "blockquote", "body", "br", "button", "caption", "center",
        "cite", "code", "col", "colgroup", "dd", "del", "dfn", "div", "dl", "dt", "em", "embed", "figcaption", "figure", "font", "footer", "form", "h1",
        "h2", "h3", "h4", "h5", "h6", "head", "header", "hr", "html", "i", "iframe", "img", "input", "ins", "kbd", "label", "li", "link", "main", "mark",
        "math", "menu", "meta", "nav", "noembed", "noframes", "noscript", "ol", "option", "p", "picture", "plaintext", "pre", "q", "s", "samp", "script",
        "section", "select", "small", "source", "span", "strike", "strong", "style", "sub", "sup", "svg", "table", "tbody", "td", "template", "textarea",
        "tfoot", "th", "thead", "title", "tr", "track", "tt", "u", "ul", "var", "wbr", "xmp",
        "align", "alt", "bgcolor", "border", "cellpadding", "cellspacing", "charset", "class", "color", "colspan", "content", "dir", "face", "height",
        "href", "http-equiv", "id", "lang", "name", "rel", "reversed", "rowspan", "size", "src", "srcset", "start", "target", "type", "valign", "value",
        "width");

    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> s_lookup = s_names.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Gets the string of a name: the shared instance of a common name, else a new string.</summary>
    /// <param name="name">The lowercased name.</param>
    /// <returns>The name as a string.</returns>
    public static string Intern(ReadOnlySpan<char> name)
    {
        return s_lookup.TryGetValue(name, out string? shared) ? shared : name.ToString();
    }
}
