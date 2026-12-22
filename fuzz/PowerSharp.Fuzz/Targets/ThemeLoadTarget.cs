// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Themes;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The theme file reader (T08.06.01, SR-THM-050): <see cref="Theme.Load"/> reads a theme package, theme XML or a presentation package. A load that refuses its input ends the run with a
/// <see cref="PowerSharpException"/>, which the oracle accepts; a theme that loads is saved and loaded again. The digest holds the saved parts, for the determinism check of FR-TST-213.
/// </summary>
internal sealed class ThemeLoadTarget : IFuzzTarget
{
    public string Name => "theme-load";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = BuildSeeds();

    public IReadOnlyList<string> Dictionary { get; } = ["<a:theme", "<a:themeElements>", "<a:objectDefaults>", "<a:spDef>", "<a:extraClrSchemeLst>", "<a:custClrLst>", "r:embed=\"rId1\"", "themeManager"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var options = new ThemeLoadOptions { Limits = scope.Limits };
        var theme = Theme.Load(new MemoryStream(input.ToArray(), writable: false), options);
        using var saved = new MemoryStream();
        theme.Save(saved);
        saved.Position = 0;
        var again = Theme.Load(saved, options);
        string digest = string.Create(CultureInfo.InvariantCulture, $"{theme.Name}|{again.Name}|{theme.CustomColors.Count}|{theme.ExtraColorSchemes.Count}|{saved.Length}");
        return new FuzzRunResult(1, TextInput.Ok, ZipFuzz.HashOf(digest));
    }

    private static ReadOnlyMemory<byte>[] BuildSeeds()
    {
        var theme = new Theme { Name = "Seed" };
        theme.CustomColors.Add(new CustomColor("c", ColorSpec.FromSrgb(1, 2, 3)));
        _ = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "v" }, new ColorMap());
        theme.ObjectDefaults.Shape = new ShapeDefaults();
        using var package = new MemoryStream();
        theme.Save(package);
        byte[] xml = Encoding.UTF8.GetBytes("<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"x\"><a:themeElements/></a:theme>");
        return [package.ToArray(), xml];
    }
}
