// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Builds a deck from the template Contoso.potx with the classes that PowerSharp.Generators makes of its layouts. A layout or placeholder that the template loses is an error of the build.

using PowerSharp;
using PowerSharp.Charts;
using PowerSharp.Samples.TypedTemplate.Contoso;
using PowerSharp.Tables;
using PowerSharp.Templates;

using var deck = Presentation.Load(Path.Combine(AppContext.BaseDirectory, "Contoso.potx"));

var first = TitleSlide.AddSlide(deck);
first.Title.Text = "Quarterly results";
first.Subtitle.Text = "Contoso, third quarter";

var points = TitleAndContent.AddSlide(deck);
points.Title.Text = "What changed";
points.Content.Text = "Revenue grew by 12%\nTwo new regions";

var sales = SalesReport.AddSlide(deck);
sales.Title.Text = "Sales by region";
_ = sales.Trend.Insert(ChartType.ClusteredColumn, new NewChartData(["North", "South"], [new NewChartSeries("Sales", [4.5, 3.2])]));
Table table = sales.Numbers.Insert(3, 2);
string[,] cells = { { "Region", "Sales" }, { "North", "4.5" }, { "South", "3.2" } };
for (int row = 0; row < 3; row++)
{
    for (int column = 0; column < 2; column++)
    {
        table[row, column].EnsureTextBody().SetText(cells[row, column]);
    }
}

foreach (Slide slide in deck.Slides)
{
    Console.WriteLine($"{slide.Number}. {slide.Layout!.Name}: {slide.GetTitle()}");
}

// A presentation from another template does not have this layout.
using var other = Presentation.Create();
try
{
    _ = SalesReport.AddSlide(other);
}
catch (TemplateMismatchException mismatch)
{
    Console.WriteLine(mismatch.Message);
}

if (args.Length > 0)
{
    deck.Save(Path.Combine(args[0], "results.pptx"));
}
