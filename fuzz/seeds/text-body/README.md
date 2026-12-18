# Seeds of the target `text-body`

Hand-written `p:txBody` and `a:txBody` fragments for the text body reader and writer (T11.25.03, FR-TXT-345, TR-TXT-012); no file of another party is among them. The target puts each input under a
root that declares the prefixes `a`, `p`, `r`, `mc`, `a14`, `m` and `x`, so a seed is the fragment alone. The relationships `rId1` and `rId2` are external hyperlinks and `rId3` is a sound.

| Seed content | What it covers |
|---|---|
| title slide | body properties, one run with run properties, end of paragraph properties |
| bullets and levels | autofit, indents, bullet fonts, characters and auto numbers, levels, line break with properties |
| fields and footer | fields with and without identifier, `a:pPr` of a field, cached text |
| hyperlinks | click and mouse-over links, a file link, a jump without relationship, a sound |
| line ends and spaces | CR, LF, CR LF, U+2028, U+2029 and U+000B in `a:t`, kept white space, empty runs and paragraphs |
| unknown content | unknown attributes and elements at every level, preserved at their places |
| alternate content | `mc:AlternateContent` among the items of a paragraph, with the choice and the fallback selected |
| math item | an `a14:m` item next to a run |
| strict class | the Strict namespace with percentage strings and run effects |
| right to left and scripts | text warp, columns, right-to-left paragraphs, Arabic, Japanese and characters outside the BMP |
| rich run properties | fills, outlines, effects, highlight, fonts and every underline and strike value |

They were written with `PowerSharp.Fuzz seeds text-body --from <folder of the fragments> --no-minimize --no-distill` and are kept whole, because the engine's own seeds already cover the
small cases and the mutators need large inputs to find the interactions.
