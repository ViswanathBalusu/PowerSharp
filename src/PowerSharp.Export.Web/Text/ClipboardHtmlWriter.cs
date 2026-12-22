// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web.Text;

// The bytes of a fragment (FR-WEB-137, FR-WEB-138, spec 30 section 6.7).
internal static class ClipboardHtmlWriter
{
    private const string Before = "<html><body><!--StartFragment-->";
    private const string After = "<!--EndFragment--></body></html>";

    // Code pages such as windows-1252 and shift_jis come from their provider, which the library does not register for the process.
    public static Encoding GetEncoding(string name)
    {
        return CodePagesEncodingProvider.Instance.GetEncoding(name) ?? Encoding.GetEncoding(name);
    }

    public static byte[] Encode(string fragment, TextToHtmlOptions options, DiagnosticsReporter reporter)
    {
        Encoding requested = GetEncoding(options.Encoding);
        if (options.ClipboardFragmentHeader)
        {
            if (requested.CodePage != Encoding.UTF8.CodePage)
            {
                reporter.Report(DiagnosticDescriptors.ClipboardFormatForcedUTF8);
            }

            return Wrap(fragment);
        }

        var references = new ReferenceFallback();
        var encoding = (Encoding)requested.Clone();
        encoding.EncoderFallback = references;
        byte[] bytes = encoding.GetBytes(fragment);
        if (references.IsUsed)
        {
            reporter.Report(DiagnosticDescriptors.OutputEncodingCannotRepresentSomeCharacters);
        }

        return bytes;
    }

    // Version, then four offsets of 10 digits, so that the length of the header is known before the offsets are.
    private static string GetHeader(int start, int end, int fragmentStart, int fragmentEnd)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Version:0.9\r\nStartHTML:{start:D10}\r\nEndHTML:{end:D10}\r\nStartFragment:{fragmentStart:D10}\r\nEndFragment:{fragmentEnd:D10}\r\n");
    }

    private static byte[] Wrap(string fragment)
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        int start = GetHeader(0, 0, 0, 0).Length;
        int fragmentStart = start + Before.Length;
        int fragmentEnd = fragmentStart + utf8.GetByteCount(fragment);
        string header = GetHeader(start, fragmentEnd + After.Length, fragmentStart, fragmentEnd);
        return utf8.GetBytes(header + Before + fragment + After);
    }

    // Writes a character that an encoding does not have as a numeric character reference.
    private sealed class ReferenceFallback : EncoderFallback
    {
        public bool IsUsed { get; set; }

        public override int MaxCharCount => 10;

        public override EncoderFallbackBuffer CreateFallbackBuffer()
        {
            return new Buffer(this);
        }

        private sealed class Buffer(ReferenceFallback owner) : EncoderFallbackBuffer
        {
            private string _text = string.Empty;
            private int _position;

            public override int Remaining => _text.Length - _position;

            public override bool Fallback(char charUnknown, int index)
            {
                return Set(charUnknown);
            }

            public override bool Fallback(char charUnknownHigh, char charUnknownLow, int index)
            {
                return Set(char.ConvertToUtf32(charUnknownHigh, charUnknownLow));
            }

            public override char GetNextChar()
            {
                return _position < _text.Length ? _text[_position++] : '\0';
            }

            public override bool MovePrevious()
            {
                if (_position == 0)
                {
                    return false;
                }

                _position--;
                return true;
            }

            private bool Set(int codePoint)
            {
                _text = string.Create(CultureInfo.InvariantCulture, $"&#{codePoint};");
                _position = 0;
                owner.IsUsed = true;
                return true;
            }
        }
    }
}
