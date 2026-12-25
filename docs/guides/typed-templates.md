# Typed templates

When your program fills the same template again and again, a renamed layout or placeholder should stop the build and not show up as an empty slide in production. The package `PowerSharp.Generators` makes C# classes from the layouts of a template.

The code of this guide is the program [samples/PowerSharp.Samples.TypedTemplate](../../samples/PowerSharp.Samples.TypedTemplate/Program.cs). Its [project file](../../samples/PowerSharp.Samples.TypedTemplate/PowerSharp.Samples.TypedTemplate.csproj) shows how a template is given to the generator:

```xml
<AdditionalFiles Include="Contoso.potx" PowerSharpTemplate="true" />
```

```bash
dotnet run --project samples/PowerSharp.Samples.TypedTemplate -c Release
```

## Add slides

Each layout of the template is a class, and each placeholder is a property of it.

<!-- snippet: fragment -->
```csharp
using var deck = Presentation.Load(Path.Combine(AppContext.BaseDirectory, "Contoso.potx"));

var first = TitleSlide.AddSlide(deck);
first.Title.Text = "Quarterly results";
first.Subtitle.Text = "Contoso, third quarter";
```

A placeholder for a chart or a table has a method that fills it:

<!-- snippet: fragment -->
```csharp
_ = sales.Trend.Insert(ChartType.ClusteredColumn, new NewChartData(["North", "South"], [new NewChartSeries("Sales", [4.5, 3.2])]));
Table table = sales.Numbers.Insert(3, 2);
```

## A deck of another template

The classes belong to their template. A deck that does not have the layout gets an exception that says so.

<!-- snippet: fragment -->
```csharp
try
{
    _ = SalesReport.AddSlide(other);
}
catch (TemplateMismatchException mismatch)
{
    Console.WriteLine(mismatch.Message);
}
```

## With an agent

An agent does not use these classes: it reads the layouts and placeholders with the tool `describe_template` and fills them with the operation `addSlide`. To fill a deck with data without writing code, see [Template binding](template-binding.md).
