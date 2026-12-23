// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Rendering.Tests.Fonts;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>
/// The deck and fonts of the font operation tests: a text box with "ab" in the font Kept, one with long text, and the installed fonts Kept (regular and
/// bold) and Closed, which forbids embedding. Every character is half an em wide.
/// </summary>
internal sealed class FontOps : IDisposable
{
    public const string Family = "Kept";
    public const string Forbidden = "Closed";

    private readonly FitTestDeck _deck = new();
    private readonly FontProvider _provider = EmbeddingTestFont.CreateProvider(
        EmbeddingTestFont.Create(Family), EmbeddingTestFont.Create(Family, bold: true), EmbeddingTestFont.Create(Forbidden, fsType: 2), FitTestDeck.CreateFont("Fit"));

    public FontOps()
    {
        Short = _deck.AddTextBox("ab");
        EmbeddingTestFont.SetFont(Short, Family);
        Long = _deck.AddTextBox("aaaa aaaa aaaa aaaa aaaa aaaa aaaa aaaa", 200, 60, new Autofit.None());
        EmbeddingTestFont.SetFont(Long, Family);
        Services = RenderingLayoutServices.Create(_provider);
    }

    public Presentation Presentation => _deck.Presentation;

    public TextBody Short { get; }

    public TextBody Long { get; }

    public LayoutServices Services { get; }

    public static string Data(byte[] font)
    {
        return "data:font/ttf;base64," + Convert.ToBase64String(font);
    }

    public string Json(string json)
    {
        return "{ \"ops\": [ " + json.Replace("@Long", ElementRef.Of(Long.Parent!).ToString(), StringComparison.Ordinal).Replace("@Short", ElementRef.Of(Short.Parent!).ToString(), StringComparison.Ordinal)
            .Replace("@S", ElementRef.Of(_deck.Slide).ToString(), StringComparison.Ordinal) + " ] }";
    }

    public ApplyResult Apply(string json, bool dryRun = false, LayoutServices? layout = null)
    {
        RequestReadResult read = RequestReader.Read(Json(json), OperationRegistry.Core, null);
        Assert.IsNotNull(read.Request, string.Join("; ", read.Errors));
        return Presentation.Apply(read.Request.Operations, new ApplyOptions(DryRun: dryRun) { Layout = layout ?? Services });
    }

    public ApplyResult Applied(string json)
    {
        ApplyResult result = Apply(json);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.Message)));
        return result;
    }

    public void Dispose()
    {
        _deck.Dispose();
        _provider.Dispose();
    }
}
