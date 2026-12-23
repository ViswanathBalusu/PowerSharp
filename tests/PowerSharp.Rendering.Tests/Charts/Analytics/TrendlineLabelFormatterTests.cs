// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Tests.Charts.Analytics;

/// <summary>T17.18.03: the texts that PowerPoint 16.0 build 20625 shows for these data, read from its PDF export.</summary>
[TestClass]
public sealed class TrendlineLabelFormatterTests
{
    private static readonly double[] s_x = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly double[] s_y = [2.1, 3.9, 4.2, 6.8, 7.1, 8.9, 8.2, 9.7];

    // Left out: labels of exact data, in which PowerPoint shows its rounding errors such as "- 3E-14", and numbers in the middle between two texts.
    [TestMethod]
    public void GetEquation_EveryTypeAndNumber_IsThatOfPowerPoint()
    {
        string file = PowerSharp.Tests.Diagnostics.RepositoryFiles.Path("tests/PowerSharp.Rendering.Tests/Charts/Analytics/Reference/trendline-labels.json");
        using var reference = JsonDocument.Parse(File.ReadAllText(file));
        var differences = new List<string>();
        int count = 0;
        foreach (JsonElement item in reference.RootElement.GetProperty("labels").EnumerateArray())
        {
            JsonElement data = reference.RootElement.GetProperty("data").GetProperty(item.GetProperty("data").GetString()!);
            var spec = new TrendlineSpec(Enum.Parse<TrendlineType>(item.GetProperty("type").GetString()!))
            {
                Order = item.GetProperty("order").GetInt32(),
                Intercept = item.GetProperty("intercept").ValueKind == JsonValueKind.Null ? null : item.GetProperty("intercept").GetDouble(),
            };
            FittedTrendline fit = TrendlineMath.Fit(Numbers(data.GetProperty("x")), Numbers(data.GetProperty("y")), spec)!;
            var formatter = new TrendlineLabelFormatter(item.GetProperty("format").GetString());

            string expected = item.GetProperty("equation").GetString() + " | " + item.GetProperty("rSquared").GetString();
            string actual = TrendlineLabelFormatter.ToText(formatter.GetEquation(fit)) + " | " + TrendlineLabelFormatter.ToText(formatter.GetRSquared(fit));
            if (expected != actual)
            {
                differences.Add($"{item.GetProperty("data")} {spec.Type} {spec.Order}: {expected} but {actual}");
            }

            count++;
        }

        Assert.AreEqual(string.Empty, string.Join('\n', differences));
        Assert.AreEqual(88, count);

        static double[] Numbers(JsonElement list)
        {
            return [.. list.EnumerateArray().Select(static number => number.GetDouble())];
        }
    }

    [TestMethod]
    public void GetEquation_MovingAverage_IsNone()
    {
        TrendlineFit fit = ChartMath.FitTrendline(s_x, s_y, new TrendlineSpec(TrendlineType.MovingAverage))!;

        Assert.AreEqual(string.Empty, fit.EquationText);
        Assert.IsNull(fit.RSquaredText);
    }

    // Six characters without the sign, at most four decimals; else one digit and an exponent.
    [TestMethod]
    [DataRow(0.0, "0")]
    [DataRow(1.543, "1.543")]
    [DataRow(-13.002, "13.002")]
    [DataRow(3931.14, "3931.1")]
    [DataRow(797014.2, "797014")]
    [DataRow(1234567.0, "1E+06")]
    [DataRow(0.00012, "0.0001")]
    [DataRow(0.00002, "2E-05")]
    public void Format_General_FitsIntoSixCharacters(double value, string expected)
    {
        Assert.AreEqual(expected, new TrendlineLabelFormatter(null).Format(value));
        Assert.AreEqual(expected, new TrendlineLabelFormatter("General").Format(value));
    }

    [TestMethod]
    [DataRow("y = x + 2", 2.0, 1.0)]
    [DataRow("y = -x", 0.0, -1.0)]
    [DataRow("y = 0", 0.0, 0.0)]
    [DataRow("y = 3", 3.0, 0.0)]
    [DataRow("y = x^2 - 3", -3.0, 0.0, 1.0)]
    public void GetEquation_ZeroAndOne_AreLeftOut(string expected, params double[] coefficients)
    {
        var fit = new FittedTrendline(TrendlineType.Polynomial, coefficients, 1, 0, 1, null, []);

        Assert.AreEqual(expected, TrendlineLabelFormatter.ToText(new TrendlineLabelFormatter(null).GetEquation(fit)));
    }

    [TestMethod]
    public void CreateBody_Exponents_AreRaisedRuns()
    {
        FittedTrendline fit = TrendlineMath.Fit(s_x, s_y, new TrendlineSpec(TrendlineType.Polynomial))!;
        var formatter = new TrendlineLabelFormatter(null);

        TextBody body = TrendlineLabelFormatter.CreateBody([formatter.GetEquation(fit), formatter.GetRSquared(fit)]);

        Assert.HasCount(2, body.Paragraphs);
        ChartTestDeck.AssertItems("y = -0.0839x|2| + 1.8161x + 0.3304", body.Paragraphs[0].Items.Cast<Run>().Select(static run => run.Text));
        ChartTestDeck.AssertItems("|raised|", body.Paragraphs[0].Items.Cast<Run>().Select(static run => run.Properties.Baseline == PowerSharp.Primitives.Ratio.FromPercent(30) ? "raised" : string.Empty));
    }
}
