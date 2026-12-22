# Zoom fixtures

The decks are in the corpus store, not in git. `corpus/manifest/team-authored.json` lists them; fetch them with `dotnet run --project tools/corpus -c Release -- fetch`.

| Entry | Purpose |
|---|---|
| `zoom-slide-section` | A slide zoom and a section zoom that PowerSharp wrote, opened and saved again by PowerPoint 16.0 build 20625 |

## Markup

The names come from [MS-PPTX] sections 2.2.15 and 5.7 to 5.9. The deck above confirms those marked "seen".

| Item | Value | Seen |
|---|---|---|
| Slide zoom namespace and `a:graphicData@uri` | `http://schemas.microsoft.com/office/powerpoint/2016/slidezoom` (`pslz`) | yes |
| Section zoom namespace and `a:graphicData@uri` | `http://schemas.microsoft.com/office/powerpoint/2016/sectionzoom` (`psez`) | yes |
| Shared properties namespace | `http://schemas.microsoft.com/office/powerpoint/2016/6/main` (`p166`) | yes |
| Slide zoom | `pslz:sldZm/pslz:sldZmObj[@sldId, @cId]/pslz:zmPr` | yes |
| Section zoom | `psez:sectionZm/psez:sectionZmObj[@sectionId]/psez:zmPr` | yes |
| `zmPr` attributes | `id`, `returnToParent` (default true), `imageType` (`preview` by default, `cover`), `transitionDur`, `showBg` (default true) | `id`, `returnToParent`, `transitionDur` |
| `zmPr` children | `p166:blipFill`, `p166:spPr` | yes |
| Fallback | `p:pic` with `a:hlinkClick[@action="ppaction://hlinksldjump"]` to the target slide | yes |

The duration has the type `ST_UniversalTimeOffset`; a number without a unit is in milliseconds.
