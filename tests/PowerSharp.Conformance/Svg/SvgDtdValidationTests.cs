// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Conformance.Svg;

/// <summary>
/// The exports of the corpus in the profile SVG 1.1 against the DTD of the W3C (T29.16.02, spec 29 TR-SVG-003), which comes from the standards cache. Only this test processes a document
/// type; nothing is read from the network, and what the DTD could name outside itself is an error.
/// </summary>
/// <remarks>
/// The DTD knows no attributes of other specifications. <c>data-*</c> (HTML), <c>role</c> and <c>aria-*</c> (WAI-ARIA), which FR-SVG-015 and the accessibility section ask for in every profile,
/// are taken away before the validation, and so is <c>vector-effect</c>, which spec 29 section 3.1 adds to the profile (FR-SVG-026). Nothing else is.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-SVG-003")]
public sealed class SvgDtdValidationTests
{
    private const string Suite = "w3c-svg-1.1-dtd";
    private const string SystemId = "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd";

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [DataRow(SvgTextMode.Text)]
    [DataRow(SvgTextMode.Outlines)]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void ExportsOfTheCorpus_AreValid(SvgTextMode text)
    {
        byte[] dtd = ReadDtd();
        CorpusFile[] files = [.. Corpus.Default.Files.Where(static file => file.Format == "pptx" && file.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        SvgExportOptions options = SvgExportOptions.Default with { Profile = SvgProfile.Svg11, Text = text };
        var errors = new SortedDictionary<string, string>(StringComparer.Ordinal);
        int documents = 0;
        foreach (CorpusFile file in files)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            Presentation presentation;
            try
            {
                presentation = Presentation.Load(file.CachePath);
            }
            catch (PowerSharpException)
            {
                // What cannot be loaded has no export; the loading tests cover it.
                continue;
            }

            using (presentation)
            {
                foreach (Slide slide in presentation.Slides)
                {
                    using var output = new MemoryStream();
                    _ = slide.SaveAsSvg(output, options);
                    documents++;
                    foreach (string error in Validate(output.ToArray(), dtd))
                    {
                        // The first place of each message.
                        _ = errors.TryAdd(error, FormattableString.Invariant($"{file.Id} slide {slide.Number}"));
                    }
                }
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"{documents} documents of {files.Length} files."));
        Assert.IsGreaterThan(0, documents);
        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors.Take(30).Select(static error => error.Value + ": " + error.Key)));
    }

    [TestMethod]
    [DataRow("<rect width=\"1\" height=\"1\"/>", 0)]
    [DataRow("<g id=\"a\" data-ref=\"slide:256\" role=\"img\" aria-label=\"x\"/>", 0)]
    [DataRow("<g id=\"a\"/><g id=\"a\"/>", 1, DisplayName = "An ID twice")]
    [DataRow("<use xlink:href=\"#a\" onbroken=\"1\"/>", 1, DisplayName = "An attribute that is not in the DTD")]
    [DataRow("<rect width=\"1\"/>", 1, DisplayName = "A required attribute is missing")]
    [DataRow("<linearGradient><rect width=\"1\" height=\"1\"/></linearGradient>", 1, DisplayName = "An element in the wrong place")]
    [DataRow("<path d=\"M0 0\" stroke-linecap=\"flat\"/>", 1, DisplayName = "A value that is not in the list")]
    public void TheValidator_FindsWhatTheDtdForbids(string content, int expected)
    {
        byte[] dtd = ReadDtd();
        string document = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" version=\"1.1\">" + content + "</svg>";

        Assert.HasCount(expected, Validate(System.Text.Encoding.UTF8.GetBytes(document), dtd).ToArray());
    }

    internal static byte[] ReadDtd()
    {
        try
        {
            return ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory)).Read(Suite).Single();
        }
        catch (SuiteNotCachedException exception)
        {
            Assert.Inconclusive(exception.Message);
            throw;
        }
    }

    internal static List<string> Validate(byte[] document, byte[] dtd)
    {
        XElement root;
        using (var input = new MemoryStream(document))
        {
            root = XDocument.Load(input).Root!;
        }

        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.Attributes().Where(static attribute => attribute.Name.NamespaceName.Length == 0 && IsOfAnotherSpecification(attribute.Name.LocalName)).Remove();
        }

        var errors = new List<string>();
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Parse,
            ValidationType = ValidationType.DTD,
            XmlResolver = new DtdResolver(dtd),
            MaxCharactersFromEntities = 0,
        };
        settings.ValidationEventHandler += (_, arguments) => errors.Add(arguments.Severity + ": " + arguments.Message);
        using var text = new StringReader("<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"" + SystemId + "\">" + root.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        using var reader = XmlReader.Create(text, settings);
        while (reader.Read())
        {
        }

        return errors;
    }

    private static bool IsOfAnotherSpecification(string name)
    {
        return name is "role" or "vector-effect" || name.StartsWith("data-", StringComparison.Ordinal) || name.StartsWith("aria-", StringComparison.Ordinal);
    }

    // Gives the cached DTD and nothing else.
    private sealed class DtdResolver(byte[] dtd) : XmlResolver
    {
        public override object GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            return absoluteUri.OriginalString == SystemId ? new MemoryStream(dtd, writable: false) : throw new XmlException("The DTD asks for " + absoluteUri + ", which is not in the cache.");
        }
    }
}
