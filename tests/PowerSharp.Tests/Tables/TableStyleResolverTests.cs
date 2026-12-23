// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>Which definition a table has (FR-TBL-063, FR-TBL-067) and what its references to the style matrix give (FR-TBL-068).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-063")]
[Requirement("FR-TBL-067")]
[Requirement("FR-TBL-068")]
public sealed class TableStyleResolverTests
{
    [TestMethod]
    public void PartStyle_Resolves_AndUnknownIdentifierReportsPS1303()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 2);
        CollectingDiagnosticsSink sink = new();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        TableStyle style = presentation.TableStyles.AddCustom("Mine");

        table.Style = new TableStyleIdReference(style.StyleId);
        Assert.AreSame(style, TableStyleResolver.Resolve(table));

        table.Style = new TableStyleIdReference(new Guid("11111111-2222-3333-4444-555555555555"));
        Assert.IsNull(TableStyleResolver.Resolve(table));
        Assert.IsTrue(sink.Diagnostics.Any(d => d.Code.ToString() == "PS1303"));
    }

    [TestMethod]
    public void NoStyle_GivesNone_AndABuiltInOneItsDefinition()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 2);

        Assert.IsNull(TableStyleResolver.Resolve(table));
        table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1);
        Assert.AreEqual(BuiltInTableStyle.MediumStyle2Accent1, TableStyleResolver.Resolve(table)?.BuiltIn);
    }

    [TestMethod]
    public void DefaultReference_FollowsTheDefOfThePart()
    {
        using Presentation presentation = NewPresentation();
        Assert.AreEqual(
            new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1),
            TableStyleResolver.DefaultReference(presentation.TableStyles));

        var id = new Guid("11111111-2222-3333-4444-555555555555");
        presentation.TableStyles.DefaultStyleId = id;
        Assert.AreEqual(new TableStyleIdReference(id), TableStyleResolver.DefaultReference(presentation.TableStyles));
    }

    [TestMethod]
    public void References_ResolveThroughTheThemeWithTheirColor()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 1, 1);
        EffectiveTheme theme = TableStyleResolver.PageOf(table)!.GetEffectiveTheme();
        var accent = ColorSpec.FromScheme(SchemeColor.Accent2);

        Fill fill = TableStyleResolver.ResolveFill(new ReferencedStyledFill(1, accent), theme);
        LineProperties line = TableStyleResolver.ResolveLine(new ReferencedStyledLine(1, accent), theme)!;

        // The first entries of the theme lists are solid in the placeholder color.
        Assert.AreEqual(accent, ((SolidFill)fill).Color);
        Assert.AreEqual(accent.Scheme, ((SolidFill)line.Fill!).Color.Scheme);
        Assert.AreEqual(Fill.None, TableStyleResolver.ResolveFill(new ReferencedStyledFill(0, accent), theme));
        Assert.IsNull(TableStyleResolver.ResolveLine(new ReferencedStyledLine(0, accent), theme));
    }
}
