# 3D models

`Model3DFrame` (spec 15 section 4.13) is tested with a deck that the tests build and with a deck made in PowerPoint. No model or deck is in this folder: decks are in the corpus store and are named here only.

| Corpus deck | Content | Made with |
|---|---|---|
| `team-authored/model3d-views` | One cube (872 bytes of binary glTF, made by the team) twice: with the first view of PowerPoint, and turned by 30, 40 and 10 degrees | PowerPoint 16.0 build 20625, 32-bit, Office Home & Business 2019 retail installation (not a Microsoft 365 subscription) |

What PowerPoint wrote in that deck, and what the mapping relies on:

- `mc:AlternateContent` with `mc:Choice Requires="am3d"` around a `p:graphicFrame`, and a `p:pic` with the same identifier, name, size and picture in `mc:Fallback`.
- `am3d:model3d@r:embed` leads to `/ppt/media/model3d1.glb` (`model/gltf.binary`) by a relationship of type `http://schemas.microsoft.com/office/2017/06/relationships/model3d`. Both frames share the part. The part is not the file that was inserted: PowerPoint writes the model again, and `asset.generator` is then `Microsoft GLTF Exporter 2.8.3.99`.
- The poster is `am3d:raster/am3d:blip`; the raster names the renderer and its version.
- `am3d:rot` holds the turns about the x, y and z axes in 60,000ths of a degree, and has no attributes for a model that was not turned.
- Ratios have the denominator 1,000,000.

The names and types are those of [MS-ODRAWXML] sections 2.31 and 5.29.