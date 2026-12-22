// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>
/// Reads every object of a PDF/A-1, PDF/A-2 or PDF/A-3 file while it is written and fails the export for one that the part does not allow
/// (spec 27 FR-PDF-043, FR-PDF-291, FR-PDF-302 to FR-PDF-305; ISO 19005-1, 19005-2 and 19005-3 section 6).
/// </summary>
/// <remarks>
/// The writers avoid all of this by construction, so a finding is a defect of the exporter. It fails the export in every build, because the
/// file would claim a standard that it does not meet.
/// </remarks>
internal sealed class PdfAConstraintChecker : IPdfValueObserver
{
    /// <summary>The most indirect objects of a file.</summary>
    public const int MaxObjects = 8_388_607;

    private const int MaxArrayElements = 8_191;
    private const int MaxDictionaryEntries = 4_095;
    private const int PrintFlag = 4;

    // Invisible, Hidden, NoView and ToggleNoView (ISO 32000-1 Table 165).
    private const int ForbiddenFlags = 1 | 2 | 32 | 256;

    private static readonly HashSet<string> s_forbiddenKeys = new(StringComparer.Ordinal)
    {
        "AA", "JS", "JavaScript", "OPI", "Alternates", "FFilter", "FDecodeParms", "NeedAppearances", "XFA", "PresSteps", "Encrypt",
    };

    // What came after PDF 1.4 and that a dictionary is known by.
    private static readonly HashSet<string> s_keysAfterPdf14 = new(StringComparer.Ordinal)
    {
        "OCProperties", "OC", "EF", "AF", "AFRelationship", "UF", "UserUnit", "Collection", "QuadPoints", "Extensions", "DSS", "SMaskInData", "XRefStm",
    };

    private static readonly HashSet<string> s_forbiddenActions = new(StringComparer.Ordinal)
    {
        "JavaScript", "Launch", "Sound", "Movie", "ResetForm", "ImportData", "Hide", "SetOCGState", "Rendition", "Trans", "GoTo3DView",
    };

    private static readonly HashSet<string> s_forbiddenAnnotations = new(StringComparer.Ordinal)
    {
        "3D", "Sound", "Screen", "Movie", "RichMedia",
    };

    private readonly int _part;
    private readonly string? _conformance;
    private readonly DiagnosticsReporter? _reporter;
    private readonly List<Frame> _frames = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private Frame? _closed;
    private int _depth;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="part">The part, 1 to 3.</param>
    /// <param name="conformance">The level as in XMP: <c>A</c>, <c>B</c> or <c>U</c>.</param>
    /// <param name="reporter">Receives the error, or <see langword="null"/>.</param>
    public PdfAConstraintChecker(int part, string? conformance, DiagnosticsReporter? reporter)
    {
        _part = part;
        _conformance = conformance;
        _reporter = reporter;
    }

    private enum ValueKind : byte
    {
        Other,
        Name,
        Number,
        String,
        Container,
    }

    /// <summary>Gets the most bytes of a string (ISO 19005-1 section 6.1.12, ISO 19005-2 section 6.1.13).</summary>
    public static int GetMaxStringBytes(int part)
    {
        return part == 1 ? 65_535 : 32_767;
    }

    /// <summary>Creates the checker for an identification, or <see langword="null"/> when it claims none of the three parts.</summary>
    public static PdfAConstraintChecker? Create(XmpIdentification? identification, DiagnosticsReporter? reporter)
    {
        return identification is { PdfAPart: >= 1 and <= 3 } ? new PdfAConstraintChecker(identification.PdfAPart, identification.PdfAConformance, reporter) : null;
    }

    /// <inheritdoc />
    public void OnName(ReadOnlySpan<byte> name)
    {
        string text = Encoding.UTF8.GetString(name);
        if (_depth > 0 && _frames[_depth - 1] is { IsDictionary: true, Key: null } frame)
        {
            frame.Key = text;
            return;
        }

        if (text is "LZWDecode" or "DeviceCMYK" || (_part == 1 && text == "JPXDecode"))
        {
            Fail("/" + text);
        }

        Add(new Value(ValueKind.Name, text, 0));
    }

    /// <inheritdoc />
    public void OnNumber(double value)
    {
        if (_part == 1 && Math.Abs(value) > (Math.Floor(value) == value ? int.MaxValue : 32_767d))
        {
            Fail("a number beyond the limits");
        }

        Add(new Value(ValueKind.Number, null, value));
    }

    /// <inheritdoc />
    public void OnString(int length)
    {
        if (length > GetMaxStringBytes(_part))
        {
            Fail("a string of " + length.ToString(CultureInfo.InvariantCulture) + " bytes");
        }

        Add(new Value(ValueKind.String, null, length));
    }

    /// <inheritdoc />
    public void OnOther()
    {
        Add(default);
    }

    /// <inheritdoc />
    public void OnBegin(bool isDictionary)
    {
        Add(new Value(ValueKind.Container, null, 0));
        if (_frames.Count == _depth)
        {
            _frames.Add(new Frame());
        }

        _frames[_depth++].Start(isDictionary);
    }

    /// <inheritdoc />
    public void OnEnd()
    {
        Frame frame = _frames[--_depth];
        if (frame.IsDictionary)
        {
            CheckDictionary(frame);
            _closed = frame;
        }
        else if (_part == 1 && frame.Count > MaxArrayElements)
        {
            Fail("an array of more than 8,191 elements");
        }
    }

    /// <inheritdoc />
    public void OnStream(ReadOnlySpan<byte> data)
    {
        Frame stream = _closed!;
        if (stream.Has("F"))
        {
            Fail("the data of a stream in another file");
        }

        // The stream of an ICCBased color space or an output intent has /N and no type.
        if (stream.Has("N") && !stream.Has("Type"))
        {
            bool valid = data.Length >= 128 && data.Slice(36, 4).SequenceEqual("acsp"u8);
            if (!valid || data[8] > (_part == 1 ? 2 : 4))
            {
                Fail("an ICC profile that is damaged or of a later version");
            }
        }
    }

    /// <summary>Checks at the end of the file what it must have.</summary>
    /// <param name="objectCount">The number of indirect objects.</param>
    public void Finish(int objectCount)
    {
        if (objectCount > MaxObjects)
        {
            Fail("more than 8,388,607 objects");
        }

        Require("Metadata", "XMP metadata");
        Require("OutputIntents", "an output intent");
        if (_conformance == "A")
        {
            Require("StructTreeRoot", "a structure tree");
            Require("MarkInfo", "/MarkInfo");
            Require("Lang", "a language");
        }
    }

    private void Require(string key, string what)
    {
        if (!_seen.Contains(key))
        {
            FailWith("it has not got " + what);
        }
    }

    private void Add(Value value)
    {
        if (_depth == 0)
        {
            return;
        }

        Frame frame = _frames[_depth - 1];
        frame.Count++;
        if (frame.IsDictionary)
        {
            frame.Values[frame.Key!] = value;
            frame.Key = null;
        }
    }

    private void CheckDictionary(Frame dictionary)
    {
        if (_part == 1 && dictionary.Count > MaxDictionaryEntries)
        {
            Fail("a dictionary of more than 4,095 entries");
        }

        string? type = dictionary.Name("Type");
        foreach (string key in dictionary.Values.Keys)
        {
            // The names in a resource dictionary and the like are not keys with a meaning, but the writer does not use these ones there.
            if (s_forbiddenKeys.Contains(key) || (_part == 1 && s_keysAfterPdf14.Contains(key)) || (_part == 2 && key == "EF"))
            {
                Fail("/" + key);
            }
        }

        string? action = dictionary.Name("S");
        if (type is null or "Action" && action is not null && (s_forbiddenActions.Contains(action)
            || (action == "Named" && dictionary.Name("N") is not ("NextPage" or "PrevPage" or "FirstPage" or "LastPage"))))
        {
            Fail("an action of type " + action);
        }

        if (dictionary.Name("Subtype") is "PS" || dictionary.Name("Subtype2") is "PS" || (type == "XObject" && dictionary.Has("PS")))
        {
            Fail("a PostScript XObject");
        }

        if (dictionary.Number("Interpolate") == 1)
        {
            Fail("/Interpolate true");
        }

        switch (type)
        {
            case "ExtGState":
                if (dictionary.Has("TR") || dictionary.Has("HT") || dictionary.Has("TR2"))
                {
                    Fail("a transfer function or a halftone");
                }

                break;
            case "Annot":
                CheckAnnotation(dictionary);
                break;
            case "Font":
                CheckFont(dictionary);
                break;
            case "FontDescriptor" when !dictionary.Has("FontFile") && !dictionary.Has("FontFile2") && !dictionary.Has("FontFile3"):
                Fail("a font that is not embedded");
                break;
            case "Filespec" when dictionary.Has("EF") && !(dictionary.Has("F") && dictionary.Has("UF") && dictionary.Has("AFRelationship")):
                Fail("an embedded file without its names or its relationship");
                break;
            case "EmbeddedFile" when !dictionary.Has("Subtype"):
                Fail("an embedded file without a media type");
                break;
            case "Catalog":
                foreach (string key in dictionary.Values.Keys)
                {
                    _ = _seen.Add(key);
                }

                break;
            default:
                break;
        }

        if (_part == 1)
        {
            CheckPart1(dictionary, type);
        }
    }

    private void CheckPart1(Frame dictionary, string? type)
    {
        bool isTransparent = dictionary.Name("S") == "Transparency"
            || (dictionary.Has("SMask") && dictionary.Name("SMask") != "None")
            || (dictionary.Has("CA") && dictionary.Number("CA") != 1)
            || (dictionary.Has("ca") && dictionary.Number("ca") != 1)
            || (type == "ExtGState" && dictionary.Has("BM") && dictionary.Name("BM") is not ("Normal" or "Compatible"));
        if (isTransparent)
        {
            Fail("transparency");
        }

        if (type is "ObjStm" or "XRef")
        {
            Fail("an object stream or a cross-reference stream");
        }
    }

    private void CheckAnnotation(Frame annotation)
    {
        string? subtype = annotation.Name("Subtype");
        if (subtype is null || s_forbiddenAnnotations.Contains(subtype) || (subtype == "FileAttachment" && _part < 3))
        {
            Fail("an annotation of type " + subtype);
        }

        int flags = (int)annotation.Number("F").GetValueOrDefault();
        if (subtype != "Popup" && ((flags & PrintFlag) == 0 || (flags & ForbiddenFlags) != 0))
        {
            Fail("an annotation that is not printed or is hidden");
        }
    }

    private void CheckFont(Frame font)
    {
        string? subtype = font.Name("Subtype");
        if (subtype == "Type0")
        {
            if (_conformance is "A" or "U" && !font.Has("ToUnicode"))
            {
                Fail("a font without a Unicode mapping");
            }
        }
        else if (subtype != "Type3" && !font.Has("FontDescriptor"))
        {
            Fail("a font that is not embedded");
        }

        if (subtype == "CIDFontType2" && !font.Has("CIDToGIDMap"))
        {
            Fail("a font without /CIDToGIDMap");
        }
    }

    private void Fail(string what)
    {
        FailWith("it has " + what);
    }

    private void FailWith(string what)
    {
        PdfExportException.Throw(
            _reporter,
            DiagnosticDescriptors.OptionConflictsWithResolvedProfile,
            "The file cannot claim " + PdfAProfile.GetName(_part, _conformance) + ", because " + what + ".");
    }

    private readonly record struct Value(ValueKind Kind, string? Name, double Number);

    private sealed class Frame
    {
        public bool IsDictionary { get; private set; }

        public string? Key { get; set; }

        public int Count { get; set; }

        public Dictionary<string, Value> Values { get; } = new(StringComparer.Ordinal);

        public void Start(bool isDictionary)
        {
            IsDictionary = isDictionary;
            Key = null;
            Count = 0;
            Values.Clear();
        }

        public bool Has(string key)
        {
            return Values.ContainsKey(key);
        }

        public string? Name(string key)
        {
            return Values.TryGetValue(key, out Value value) ? value.Name : null;
        }

        public double? Number(string key)
        {
            return Values.TryGetValue(key, out Value value) && value.Kind == ValueKind.Number ? value.Number : null;
        }
    }
}
