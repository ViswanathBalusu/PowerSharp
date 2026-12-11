// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The safe XML reader that every XML part goes through (spec 06 section 6.15): <see cref="SafeXml.CreateReader(Stream, SafeXmlReaderOptions, OperationScope)"/>,
/// read to the end with every attribute. Malformed XML and a document type declaration are the reader's documented
/// <see cref="XmlException"/>, which the target reports as an outcome; limits are <c>ResourceLimitExceededException</c>s.
/// </summary>
internal sealed class SafeXmlTarget : IFuzzTarget
{
    public string Name => "safe-xml";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><p:cSld><p:spTree><a:t xml:space=\"preserve\"> a &amp; b </a:t></p:spTree></p:cSld></p:sld>",
        "<root><!-- c --><?pi data?><![CDATA[<x>]]><e a='1' b=\"&#x41;\"/></root>",
        "<?xml version=\"1.1\"?><r/>",
        "<?xml version=\"1.0\" encoding=\"windows-1252\"?><r>\u00E9</r>",
        "<!DOCTYPE r [<!ENTITY e \"x\">]><r>&e;</r>");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<", ">", "</", "/>", "<?xml version=\"1.0\"?>", "<?xml version=\"1.1\"?>", " encoding=\"UTF-16\"", " encoding=\"ISO-8859-1\"",
        "<!DOCTYPE", "<!ENTITY", "<![CDATA[", "]]>", "<!--", "-->", "<?", "?>", "xmlns=\"", "xmlns:a=\"", "a:", "xml:space=\"preserve\"",
        "=\"", "\"", "'", "&amp;", "&lt;", "&#0;", "&#x10FFFF;", "&#xD800;", "&undefined;", "mc:AlternateContent", "mc:Choice Requires=\"a\"",
        "mc:Fallback", "mc:Ignorable=\"a\"",
    ];

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        int nodes = 0;
        try
        {
            using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope);
            while (reader.Read())
            {
                nodes++;
                while (reader.MoveToNextAttribute())
                {
                    nodes++;
                }
            }
        }
        catch (XmlException)
        {
            return new FuzzRunResult(nodes, "xml-error");
        }

        return new FuzzRunResult(nodes, TextInput.Ok);
    }
}
