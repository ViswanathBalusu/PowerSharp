// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>A page of 200 by 100 points whose content was interpreted.</summary>
internal sealed class PdfContentRun : IDisposable
{
    private readonly PdfTestDocument _document;

    /// <summary>Interprets content. Further objects start at 5.</summary>
    public PdfContentRun(string content, string resources = "", PdfImportLimits? limits = null, params (string Text, byte[]? Data)[] objects)
    {
        _document = PdfTestDocument.Page(content, resources, limits, objects);
        Interpreter = new ContentInterpreter(_document.Document);
        Page = Interpreter.Interpret(_document.Document.Pages.Pages.Single());
    }

    public ContentInterpreter Interpreter { get; }

    public PageContent Page { get; }

    public GraphicsState State => Interpreter.State;

    public PathMark Path => (PathMark)Page.Marks.Single();

    public PdfTestDocument Document => _document;

    /// <summary>Asserts that nothing was reported but the codes that are given with their counts, and PS3101, because the test files have no cross-reference table.</summary>
    public void AssertReported(params (string Code, long Count)[] expected)
    {
        string actual = string.Join(' ', _document.Context.Aggregator.Counts.Where(static pair => pair.Key.ToString() != "PS3101").Select(static pair => $"{pair.Key}:{pair.Value}").Order());
        Assert.AreEqual(string.Join(' ', expected.Select(static pair => $"{pair.Code}:{pair.Count}").Order()), actual);
    }

    /// <summary>Writes a path with the letters of SVG.</summary>
    public static string Text(PdfPath path)
    {
        List<string> parts = [];
        int point = 0;
        foreach (PdfPathVerb verb in path.Verbs)
        {
            int count = verb switch { PdfPathVerb.Close => 0, PdfPathVerb.Cubic => 3, _ => 1 };
            string letter = verb switch { PdfPathVerb.Move => "M", PdfPathVerb.Line => "L", PdfPathVerb.Cubic => "C", _ => "Z" };
            parts.Add(string.Join(' ', path.Points.Skip(point).Take(count).Select(static p => string.Create(CultureInfo.InvariantCulture, $"{p.X:0.###},{p.Y:0.###}")).Prepend(letter)));
            point += count;
        }

        return string.Join(' ', parts);
    }

    public void Dispose()
    {
        _document.Dispose();
    }
}
