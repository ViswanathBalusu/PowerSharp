# How PowerPoint stores and shows Office Math

Evidence for the deviation register of [spec 19 section 6.9](../../spec/19-math.md#69-powerpoint-deviation-register) (T19.02.06).

## Sources and method

- [MS-OI29500], all 74 entries of ECMA-376-1 section 22.1, read on 2026-12-22 from <https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oi29500/>. The notes describe Word, and sometimes "Office"; they are summarised here in our words.
- PowerPoint 16.0 build 20625, 32-bit, Office Home and Business 2019. Files made by us: math written into a presentation as XML, opened through COM, exported as PNG and saved again. The files are not in the repository.

## Observations in PowerPoint

| Input | Result |
|---|---|
| Plain Latin and Greek letters in `m:t`, no `m:rPr` | Saved as mathematical alphanumeric characters, for example `g` as U+1D454. Capital Gamma, Delta and Omega become U+1D6E4, U+1D6E5 and U+1D6FA (italic), and are drawn italic. |
| `a:rPr` in runs and `m:ctrlPr` | Kept. |
| `w:rPr` with `w:i` on a run and no `a:rPr` | Saved as `a:rPr`; `w:rPr` is not written back. |
| Shape in `mc:AlternateContent` (`a14`), shape moved and saved | The fallback is rewritten as a locked shape with a picture fill (`a:blipFill`). A shape that was not edited kept the fallback that was read. |
| `m:nary` without `m:limLoc`, display | U+222B, U+2233, U+2A0C, U+2A1C, U+222C: limits beside the operator. U+2211, U+220F, U+22C3, U+2A01: limits under and over. `m:limLoc` is not added on save. |
| `m:nary` in inline math | Limits beside the operator, also for U+2211 with `m:limLoc` `undOvr`. |
| Display equation wider than the box | Wrapped before binary operators; the operator starts the next line, which begins at the left edge. |
| `m:oMathPara` with two `m:oMath` and no justification | The zones share their left edge and the group is centred. |
| `m:bar` without `m:barPr` | Drawn and saved as a bottom bar. |
| `m:groupChr` without properties | Saved with U+23DF, `pos` `bot`, `vertJc` `top`. |
| `m:m` without `m:mPr` | `m:count` 2 and centre alignment are added for two columns. |
| Matrix with 65 columns | Opened and saved with 65 columns. |
| `m:oMath` inside an argument; `m:sty` without `m:val` | Both open. |

Not observed: `noBreak`, phantom, `smallFrac`, `maxDist`, `objDist`, `rSp`, `degHide` with a degree, break `alnAt`.

## [MS-OI29500] entries

Entries of section 22.1 that document no behaviour of their own refer to another entry: `cGp` to `ST_UnSignedInteger`, `cGpRule` to `rSpRule`, and `acc`, `bar`, `borderBox`, `box`, `deg`, `den`, `e`, `f`, `fName`, `func`, `groupChr`, `limLow`, `limUpp`, `nary`, `num`, `phant`, `rad`, `sPre`, `sSub` and `sSubSup` to `oMath` (c): these elements may hold `w:hyperlink` and `w:smartTag`. Elements of section 22.1 without an entry have no documented deviation.

| Entry | Documented Office behaviour | Register row |
|---|---|---|
| aln | Only on an operator-emulator box; also on math runs | 16 |
| barPr, pos | The default position is bottom; `pos` also places the `groupChr` character | 8 |
| baseJc | Also on equation arrays; baseline alignment with the surrounding content | 11, 16 |
| brk | `alnAt` below the index of the first broken operator, relative to the first line; ignored on runs that do not start with an operator | 13, 16 |
| count | Default 1; 1 to 64 | 12, 13 |
| cSp | At most 31680 | 13 |
| ctrlPr | First control character in the object properties, the others in the arguments | 16 |
| d, eqArr, m, mcs, mr | Upper limits on the number of children (1651564, 64, 256, 64, 64) | 13 |
| defJc, dispDef, interSp, intraSp, preSp, postSp | Document settings: `defJc` requires `val`; `dispDef` off ignores margins and justification; the spacing settings are ignored | 15 |
| mathFont | At most 31 characters, `val` required, used only for new math | 13, 15 |
| degHide, subHide, supHide | A hidden argument that is not empty is shown elsewhere; an omitted `supHide` shows the upper limit | 11, 16 |
| grow, shp | `grow` also applies to delimiters, per object; `shp` is ignored when `grow` is off; `match` means the height | 16 |
| intLim, naryLim | Apply when `m:limLoc` is omitted | 4 |
| jc, ST_Jc | An omitted value comes from `defJc`; `centerGroup` left-aligns the zones and centres the group inside the margins | 10 |
| lim, sub, sup, sSup | Used by several parents; the prose of `sSup` describes a subscript by mistake | 11 |
| maxDist, objDist | Need alignment points, or `maxObj` | 16 |
| mc | Describes a set of adjacent columns | 11 |
| noBreak, opEmu | Default on; ignored for an operator emulator, which is a binary operator | 9 |
| oMath, oMathPara, r, t | Adjacent zones and paragraphs are merged; nesting and placement outside a paragraph fail; hyperlinks, smart tags and revision marks are allowed; `br`, `cr` and `tab` are refused or ignored; `w:rPr` bold and italic move to `m:rPr`; spaces are always kept | 14 |
| rSp, rSpRule | Also in matrices and equation arrays; rows, not columns; default 0; units of twips, half ems or half lines | 11, 12, 16 |
| scr, sty | `val` required; defaults roman and italic; both choose the alphanumeric character | 1, 12 |
| smallFrac | Reduces bar and no-bar fractions nested in fractions, in display math | 16 |
| transp | Off removes only the special spacing; needs a nested function | 16 |
| ST_BreakBin, ST_TopBot | `before` and `after` say where the break is relative to the operator; `ST_TopBot` takes its meaning from the parent | 16 |
| ST_UnSignedInteger | Limited to `unsignedShort` | 13 |
