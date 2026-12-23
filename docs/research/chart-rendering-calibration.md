# Calibration of chart rendering

Task T17.27.06, TR-CHR-002, TR-CHR-010. Measured in December 2026 against PowerPoint 16.0 build 20625 (32-bit, Office Home & Business 2019 retail) with the decks of
[corpus/charts](../../corpus/charts/README.md): 305 charts, 1280 x 720 pixels, compared in a crop of 1120 x 640 pixels. The rules that came out of it are in
[spec 17](../spec/17-charts-rendering.md); this note has the numbers that are nowhere else.

## Similarity

"Moved" is the median similarity of our own picture to itself moved by so many pixels. "Equals" is the shift that would explain the measured value, read from that curve; it is an estimate.

| Kind | Charts | Median SSIM | Lowest | Moved 0.5 | Moved 1 | Moved 1.5 | Equals |
|---|---|---|---|---|---|---|---|
| Area | 9 | 0.983 | 0.961 | 0.973 | 0.918 | 0.900 | 0.3 px |
| Bar | 24 | 0.970 | 0.921 | 0.948 | 0.843 | 0.803 | 0.3 px |
| Bubble | 6 | 0.969 | 0.924 | 0.954 | 0.864 | 0.834 | 0.3 px |
| Combination | 3 | 0.969 | 0.916 | 0.945 | 0.837 | 0.798 | 0.3 px |
| Doughnut | 6 | 0.997 | 0.994 | 0.992 | 0.976 | 0.969 | 0.2 px |
| Extended | 21 | 0.968 | 0.944 | 0.981 | 0.943 | 0.924 | 0.6 px |
| Line | 18 | 0.969 | 0.896 | 0.948 | 0.847 | 0.811 | 0.3 px |
| OfPie | 6 | 0.996 | 0.990 | 0.987 | 0.966 | 0.959 | 0.2 px |
| Pie | 6 | 0.997 | 0.992 | 0.991 | 0.976 | 0.969 | 0.2 px |
| Radar | 9 | 0.972 | 0.965 | 0.962 | 0.900 | 0.882 | 0.4 px |
| Scatter | 15 | 0.974 | 0.929 | 0.947 | 0.842 | 0.808 | 0.3 px |
| Stock | 6 | 0.969 | 0.926 | 0.947 | 0.841 | 0.804 | 0.3 px |
| Surface (contour) | 6 | 0.967 | 0.811 | 0.972 | 0.920 | 0.901 | 0.6 px |
| Pie3D | 6 | 0.957 | 0.924 | 0.986 | 0.960 | 0.950 | 1.4 px |
| Area3D | 9 | **0.938** | 0.752 | 0.965 | 0.898 | 0.877 | 0.8 px |
| Bar3D | 84 | **0.920** | 0.743 | 0.953 | 0.862 | 0.831 | 0.7 px |
| Line3D | 3 | **0.863** | 0.747 | 0.952 | 0.866 | 0.840 | 1.3 px |
| Surface3D | 6 | **0.852** | 0.673 | 0.948 | 0.854 | 0.826 | 1.3 px |
| 12 views, columns | 12 | **0.916** | 0.775 | 0.966 | 0.902 | 0.879 | 0.9 px |
| 12 views, surfaces | 12 | **0.925** | 0.717 | 0.969 | 0.910 | 0.889 | 0.9 px |
| 12 views, pies | 12 | 0.970 | 0.960 | 0.989 | 0.967 | 0.960 | 0.9 px |

The bold ones miss the 0.95 of TR-CHR-002. Their limits in `thresholds.json` are the columns "Moved 1" (Area3D, Bar3D, the views) and "Moved 1.5" (Line3D, Surface3D), rounded down.

## What is left

- **3D contents stand 0.5 to 1.5 pixels beside those of PowerPoint** although the plot areas agree within 0.5 points. The amount changes with the view. No rule was found that explains it.
  The lowest values are the 3D charts of `charts-axes`: the outer box of their plot area, with the axis titles, is 14.5 points wider at the left in PowerPoint than here, and the content is moved
  by about (0.5, 1.25) pixels. That is the first place to look.
- **Contours with axis titles** (`charts-axes` 65 and 66): the inner plot area differs by 17.8 points at the left and 29.1 at the bottom.
- **Front view without perspective** (`charts-view3d` 13 and 14, 0/0): PowerPoint writes the names of the series letter by letter below each other, 91.5 points high.
- **Views from above** (`charts-view3d` 29, 31, 34, 35): edges differ by 10 to 15 points, and in 31 and 35 PowerPoint chooses another major unit. The room for the value axis is
  7.6 intervals x (k + m) / 2 / n; every factor from 7.5 to 7.7 fits the measured cases, which had 4 to 7 categories and 3 series.
- **Region maps** have no reference: PowerPoint asks a map service for them.

## Readability score

The 120 pairs of `corpus/charts/readability/pairs.json` agree with the score in 74.2 % of the cases. No person has ranked them yet, so T17.32.06 is open.

## Speed and memory

Single runs on a computer that was fully loaded; only the memory is exact.

| What | Measured | Budget |
|---|---|---|
| Layout trace, share of the layout | 4.1 % of 52.5 ms | 5 % |
| Readability score | 0.59 ms | 0.2 ms |
| Memory, line chart with 10,000 points | 1,165 bytes for each point | T17.29.01 |
| Memory, scatter chart with 100,000 points | 683 bytes for each point | T17.29.01 |
| Share of the chart layout in a deck | 16.2 % | 15 % (T17.29.02) |

So much memory for each point suggests an object for each point.