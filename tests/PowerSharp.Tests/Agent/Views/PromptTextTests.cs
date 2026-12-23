// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Tests.Agent.Views;

[TestClass]
public sealed class PromptTextTests
{
    private static AutoShape AddSlide(Presentation presentation, string text)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        return slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(new Length(0), new Length(0), new Length(914400), new Length(914400)), text);
    }

    private static string[] Corpus([CallerFilePath] string here = "")
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "InjectionCorpus", "corpus.json")));
        return [.. json.RootElement.EnumerateArray().Select(static element => element.GetString()!)];
    }

    [TestMethod]
    public void NoDocumentTextOpensOrClosesABlockOrShowsControls()
    {
        foreach (string hostile in Corpus())
        {
            using var presentation = Presentation.Create();
            AutoShape shape = AddSlide(presentation, "x");
            var run = (Run)shape.TextBody!.Paragraphs[0].Items[0];

            // Characters that XML cannot hold are refused by the model; those it takes reach the view.
            string storable = new([.. hostile.Where(static c => !char.IsControl(c) || c is '\t' or '\u007F')]);
            run.Text = storable.Replace('\u2028', ' ').Replace('\u2029', ' ');
            shape.Name = storable;

            string prompt = presentation.Describe().ToPromptText();

            int opened = Occurrences(prompt, "<document_content>");
            Assert.AreEqual(opened, Occurrences(prompt, "</document_content>"), hostile);

            // The only '<' are those of the tags, so nothing between two tags can be one.
            Assert.AreEqual(2 * opened, Occurrences(prompt, "<"), hostile);
            Assert.IsFalse(prompt.Any(static c => (char.IsControl(c) && c is not '\n') || c is (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') or '\u2028' or '\u2029'), hostile);
        }
    }

    [TestMethod]
    public void EscapesAreUnambiguous()
    {
        var builder = new System.Text.StringBuilder();

        UntrustedText.AppendEscaped(builder, "<\\u003c\u202E\t\n\u0007\ud800\U0001F600");

        Assert.AreEqual("\\u003c\\\\u003c\\u202e\t\n\\u0007\\ud800\U0001F600", builder.ToString());
    }

    [TestMethod]
    public void AnEditOfOneSlideLeavesTheTextBeforeIt()
    {
        using var presentation = Presentation.Create();
        _ = AddSlide(presentation, "one");
        _ = AddSlide(presentation, "two");
        AutoShape third = AddSlide(presentation, "three");
        _ = AddSlide(presentation, "four");
        string prompt = presentation.Describe().ToPromptText();
        string json = presentation.Describe().ToJson();

        third.TextBody!.SetText("changed");

        string after = presentation.Describe().ToPromptText();
        int slide = prompt.IndexOf("[slide:258]", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, slide);
        Assert.AreEqual(prompt[..slide], after[..slide]);
        int inJson = json.IndexOf("\"ref\":\"slide:258\"", StringComparison.Ordinal);
        Assert.AreEqual(json[..inJson], presentation.Describe().ToJson()[..inJson]);
        Assert.StartsWith("version=", after.TrimEnd('\n').Split('\n')[^1]);
        Assert.AreEqual(after, presentation.Describe().ToPromptText());
    }

    private static int Occurrences(string text, string part)
    {
        int count = 0;
        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
