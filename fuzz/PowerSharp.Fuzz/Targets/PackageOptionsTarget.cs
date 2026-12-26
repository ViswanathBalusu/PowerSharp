// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Options;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The <c>package</c> object in the save options of an agent (spec 06 FR-PKG-501): <see cref="PackageOptionsParser"/> reads the input, once alone and once for a deck that needs Zip64 records and
/// has content that Strict cannot hold.
/// </summary>
/// <remarks>
/// A run fails (an <see cref="InvalidOperationException"/>, which the oracle does not accept) when the parser gives options and errors or neither, an error has another code than those of the
/// chapter, a pointer that is none, or a control character in its text, or the options hold a compression level that ZIP does not have.
/// </remarks>
internal sealed class PackageOptionsTarget : IFuzzTarget
{
    // Independent of the parser: the codes of the package chapter (spec 06 section 12).
    private static readonly string[] s_codes = ["PSA0601", "PSA0602", "PSA0603", "PSA0604"];

    private static readonly PackageDeckFacts s_deck = new(70_000, 10, 10, static () => [("/ppt/slides/slide1.xml", "v:shape")]);

    public string Name => "package-options";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        """{"zip64":"always","compressionLevel":9,"conformance":"strict","allowContentLoss":true}""",
        """{"zip64":"never","conformance":"strict"}""",
        """{"zip64":"ifNecessary","compressionLevel":10,"conformance":"transitional"}""",
        """{"compressionLevel":0.5,"allowContentLoss":"yes"}""",
        """{"compressionLevel":"6","zip64":1,"conformance":null}""",
        """{"zip46":"always","a/b~c":1,"\u0000":2}""",
        """{"compressionLevel":1,"compressionLevel":2}""",
        "[]",
        "{}");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\"zip64\"", "\"compressionLevel\"", "\"conformance\"", "\"allowContentLoss\"", "\"always\"", "\"never\"", "\"ifNecessary\"", "\"strict\"", "\"transitional\"", "true", "false", "null", "0", "9", "10",
        "-1", "1e999", "2147483648", "{", "}", "[", "]", ":", ",", "~", "/", "\\u0000", "\\ud800", "\"\"",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(input.ToArray());
        }
        catch (JsonException)
        {
            return new FuzzRunResult(0, "not-json", string.Empty);
        }

        using (document)
        {
            var digest = new StringBuilder();
            int kinds = Check(document.RootElement, null, digest);
            kinds |= Check(document.RootElement, s_deck, digest) << s_codes.Length + 1;
            return new FuzzRunResult(digest.Length, "read-" + kinds.ToString("x", System.Globalization.CultureInfo.InvariantCulture), digest.ToString());
        }
    }

    // Gives one bit for each code that was reported, and one for options.
    private static int Check(JsonElement json, PackageDeckFacts? deck, StringBuilder digest)
    {
        PackageWriteOptions? options = PackageOptionsParser.Parse(json, deck, out IReadOnlyList<OpError> errors);
        Require(options is null == errors.Count > 0, "The parser gives options and errors, or neither.");
        if (options is not null)
        {
            Require(options.CompressionLevel is >= ZipWriteOptions.MinCompressionLevel and <= ZipWriteOptions.MaxCompressionLevel, "The compression level is out of range.");
            _ = digest.Append(options.Zip64).Append(options.CompressionLevel).Append(options.Conformance).Append('\n');
            return 1;
        }

        int kinds = 0;
        foreach (OpError error in errors)
        {
            int code = Array.IndexOf(s_codes, error.Code);
            Require(code >= 0, "The code " + error.Code + " is not one of the chapter.");
            Require(error.JsonPointer.Length == 0 || error.JsonPointer[0] == '/', "The pointer is none.");
            string text = error.JsonPointer + error.Message + error.Found + error.Hint;
            Require(!text.Any(char.IsControl), "A control character of the input is in an error.");
            _ = digest.Append(error.Code).Append(error.JsonPointer).Append(error.Message).Append('\n');
            kinds |= 2 << code;
        }

        return kinds;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
