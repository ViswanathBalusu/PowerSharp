# Picture corrections

What `PictureCorrections` of `PowerSharp.Imaging` does (T10.13.01, FR-FMT-170), where the formulas come from, and what is not known. [MS-ODRAWXML] names the corrections and the ranges of their values (`a14:brightnessContrast`, `a14:saturation`, `a14:colorTemperature`, `a14:sharpenSoften`), not what they do to a pixel.

**No correction of Office was measured yet.** The formulas are the team's own. The similarity to PowerPoint that the task asks for (SSIM 0.97 on a reference set) is open.

## Formulas

All of them work on straight sRGB bytes, leave the alpha alone, and round half to even unless noted.

| Correction | Formula | Source |
|---|---|---|
| Brightness b, contrast c, from -1 to 1 | k = 1 / max(1 - c, 0.001) for c >= 0, else 1 + c; h = 127.5 b; v' = floor((v + h - 127.5) k + 127.5 + h) | The formula of `a:lum`, which was measured in PowerPoint (spec 10 section 6.11). Assumed to be that of the correction too |
| Saturation s, from 0 to 4 | G = (2125 R + 7154 G + 721 B) / 10000; v' = G + (v - G) s | The gray of PowerPoint (spec 10 section 6.11, P1); the linear step is assumed |
| Temperature T, from 1,500 to 11,500 K | On linear light: the Bradford adaptation from the white of a black body of T to that of 6,500 K | ICC.1:2022 annex E; the black body by M. Krystek, Color Research and Application 10 (1985) |
| Sharpness a, from -1 to 1 | v' = v + (v - B) f, where B is the picture blurred with the weights 1 4 6 4 1 in both directions, f = 2a for a > 0 and f = a below | Unsharp masking; the size of the blur and the factor 2 are assumed |

A temperature is that of the light in the picture, so a low one makes the picture bluer. The blur is one of the premultiplied colors; beyond the edges the pixels of the edge go on.

## How to settle them

1. A deck with a photograph, a gray wedge, the 27 swatches of the image-effect measurements and a sharp black edge, each once for every correction at -100, -50, -20, 20, 50 and 100 percent, and at 4,700, 5,300, 5,900, 7,200, 8,800 and 11,200 K. PowerPoint has to apply the corrections itself (`PictureFormat.Brightness`, `PictureFormat.Contrast` and the picture effects of the object model), because it shows the baked picture of a file and not the values beside it.
2. Save, and take the baked `image*.png` out of the package. These are exact pixels, without the scaling of an export.
3. Fit the swatches first: they show whether the brightness formula is that of `a:lum`, and whether saturation and temperature work on linear or on encoded values. The edge gives the size of the blur.
4. Then compare the photographs: SSIM of at least 0.97.
