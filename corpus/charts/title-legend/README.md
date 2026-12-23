# Titles, legends and manual layouts

The deck `charts-title-legend` of the [visual corpus](../README.md): a clustered column chart on each of 23 slides. `manifest.json` names the variants.

| Slides | Content | What PowerPoint does (spec 17 section 6.2) |
|---|---|---|
| 1, 2 | Automatic title, with one and with several series | The name of the only series is the title; several series have the placeholder text |
| 3 | `c:autoTitleDeleted`, one series | No title and no room for it |
| 4, 5 | A short and a long title | The long one wraps at 0.8 of the width less `TitleSidePadding` |
| 6 | Title with `c:overlay` | The plot area keeps the room of a chart without a title |
| 7 to 16 | The five positions of the legend, each with and without `c:overlay` | An overlaid legend takes no room; one at the top right takes room at both sides |
| 17 to 20 | Manual layout of the inner and the outer plot area, as factor and as edge | `edge` gives the far side, `factor` the size |
| 21 to 23 | Moved title, by edge and by factor, and moved legend | The plot area keeps the room of the automatic place |

Our boxes of title, legend and plot area agree with PowerPoint's within 0.5 points on every slide, and every picture has an SSIM of at least 0.97.
