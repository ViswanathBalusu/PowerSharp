# Namespaces that extended charts require

What `mc:Choice@Requires` has to name for each layout of an extended chart (T16.14.01, spec 16 table 5.2.2, open question 9).

| Layouts | Prefix | Namespace |
|---|---|---|
| treemap, sunburst, histogram, Pareto, box and whisker, waterfall | `cx1` | `http://schemas.microsoft.com/office/drawing/2015/9/8/chartex` |
| funnel | `cx2` | `http://schemas.microsoft.com/office/drawing/2015/10/21/chartex` |
| region map | `cx4` | `http://schemas.microsoft.com/office/drawing/2016/5/10/chartex` |

State: the namespaces are those of [MS-ODRAWXML]. They are **not observed**. The only PowerPoint that was available on 2026-12-22 (16.0 build 20625, 32-bit) cannot make extended charts: `Shapes.AddChart2` fails for all of their types, and every presentation with a `cx:` part was refused with error 0x80070570. The table counts as verified when a file with each layout, saved by a PowerPoint that can make them, is in the corpus.
