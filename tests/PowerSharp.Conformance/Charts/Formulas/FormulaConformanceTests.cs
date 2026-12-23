// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Conformance.Charts.Formulas;

/// <summary>
/// The formula conformance suite (T16.03.03, TR-CHM-011): <c>corpus/charts/formulas/manifest.json</c> holds the data of one workbook and what Excel computed for each formula; the suite
/// builds the workbook, recalculates it fully and compares every cell. Numbers agree to 15 significant digits, texts and errors exactly.
/// </summary>
[TestClass]
public sealed class FormulaConformanceTests
{
    private static readonly JsonElement s_root = JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "formulas-manifest.json")));

    // Where the engine follows the specification and not Excel; each entry names why. Nothing else may differ.
    private static readonly Dictionary<string, string> s_documented = new(StringComparer.Ordinal)
    {
        ["ROW(E1:F5)"] = "The engine has dynamic arrays, so the rows of the area spill; this Excel takes the first one.",
        ["POWER(-8,1/3)"] = "Spec 16 section 6.11: a negative number to a fraction is #NUM!; Excel takes the odd root.",
        ["COUNTIF(B1:B8,12)"] = "Spec 16 section 6.11.9: a number criterion matches numbers only; Excel also counts the text 12.",
    };

    private static readonly Dictionary<CellError, string> s_errors = new()
    {
        [CellError.Null] = "#NULL!",
        [CellError.Div0] = "#DIV/0!",
        [CellError.Value] = "#VALUE!",
        [CellError.Ref] = "#REF!",
        [CellError.Name] = "#NAME?",
        [CellError.Num] = "#NUM!",
        [CellError.NA] = "#N/A",
        [CellError.GettingData] = "#GETTING_DATA",
        [CellError.Spill] = "#SPILL!",
        [CellError.Calc] = "#CALC!",
    };

    [TestMethod]
    public void EveryFormula_HasTheValueOfExcel()
    {
        using var presentation = Presentation.Create();
        ChartFrame frame = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddChart(ChartType.ClusteredColumn, new Rect2D(Length.FromPoints(0), Length.FromPoints(0), Length.FromPoints(400), Length.FromPoints(300)));
        ChartWorkbook workbook = frame.Chart.Data.GetWorkbook();
        workbook.Clear(0);
        foreach (JsonProperty cell in s_root.GetProperty("data").EnumerateObject())
        {
            Cell target = workbook.GetCell("Sheet1!" + cell.Name);
            switch (cell.Value.ValueKind)
            {
                case JsonValueKind.Number:
                    target.SetValue(cell.Value.GetDouble());
                    break;
                case JsonValueKind.True or JsonValueKind.False:
                    target.SetValue(cell.Value.GetBoolean());
                    break;
                default:
                    target.SetValue(cell.Value.GetString());
                    break;
            }
        }

        string[] fixedCells = [.. s_root.GetProperty("formulaCells").EnumerateArray().Select(static item => item.GetString()!)];
        for (int i = 0; i < fixedCells.Length; i += 2)
        {
            workbook.GetCell("Sheet1!" + fixedCells[i]).SetFormula(fixedCells[i + 1]);
        }

        JsonElement[] cases = [.. s_root.GetProperty("cases").EnumerateArray()];
        for (int i = 0; i < cases.Length; i++)
        {
            workbook.GetCell(Address(i)).SetFormula("=" + cases[i].GetProperty("formula").GetString());
        }

        _ = workbook.Recalculate(new RecalculationOptions { Full = true, IncludeVolatile = true });

        var differences = new List<string>();
        for (int i = 0; i < cases.Length; i++)
        {
            string formula = cases[i].GetProperty("formula").GetString()!;
            CellValue value = workbook.GetCell(Address(i)).Value;
            if (!Matches(cases[i], value) && !s_documented.ContainsKey(formula))
            {
                differences.Add($"{formula}: expected {cases[i].GetProperty("kind")} {(cases[i].TryGetProperty("value", out JsonElement expected) ? expected.ToString() : string.Empty)}, got {Describe(value)}");
            }
        }

        Assert.IsGreaterThan(330, cases.Length);
        Assert.IsEmpty(differences, Environment.NewLine + string.Join(Environment.NewLine, differences));
    }

    private static string Address(int index)
    {
        return "Sheet1!K" + (index + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static string Describe(CellValue value)
    {
        return value.Kind switch
        {
            CellValueKind.Number => "number " + value.Number.ToString("R", CultureInfo.InvariantCulture),
            CellValueKind.Text => "text " + value.Text,
            CellValueKind.Boolean => "boolean " + value.Boolean,
            CellValueKind.Error => "error " + s_errors[value.Error],
            _ => "blank",
        };
    }

    private static bool Matches(JsonElement expected, CellValue value)
    {
        switch (expected.GetProperty("kind").GetString())
        {
            case "number":
                double number = double.Parse(expected.GetProperty("value").GetString()!, CultureInfo.InvariantCulture);
                return value.Kind == CellValueKind.Number && number.ToString("G15", CultureInfo.InvariantCulture) == value.Number.ToString("G15", CultureInfo.InvariantCulture);
            case "text":
                return value.Kind == CellValueKind.Text && value.Text == expected.GetProperty("value").GetString();
            case "boolean":
                return value.Kind == CellValueKind.Boolean && value.Boolean == expected.GetProperty("value").GetBoolean();
            case "error":
                return value.Kind == CellValueKind.Error && s_errors[value.Error] == expected.GetProperty("value").GetString();
            default:
                return value.IsEmpty || (value.Kind == CellValueKind.Text && value.Text!.Length == 0);
        }
    }
}
