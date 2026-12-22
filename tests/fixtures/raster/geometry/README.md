# Raster geometry goldens

`hashes.txt` holds the SHA-256 of the premultiplied RGBA8 pixels of each scene of `GeometryGoldenTests` (TR-RAS-002, T25.14.02): fill rules,
clips, hairlines, thin strokes, dashes, joins and caps. Every scene also has an analytic check in the test, so a golden only records what
the check already accepts. No image files are stored.

Rewrite the hashes on purpose with `POWERSHARP_UPDATE_SNAPSHOTS=1` and review why they changed.
