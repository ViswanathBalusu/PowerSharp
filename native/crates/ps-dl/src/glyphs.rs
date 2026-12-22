//! `GLYPH_RUNS` and `GLYPHS` (docs/formats/psdl.md section 5.8). The glyph-run information (`RUN_INFO`, `GLYPH_INFO`,
//! `RUN_TEXT`) describes the runs for the managed decoder and is skipped.

use core::f32::consts::FRAC_PI_2;

use crate::alloc::Memory;
use crate::error::Error;
use crate::header::{Layout, SectionKind};
use crate::model::{Glyph, GlyphForm, GlyphOrientation, GlyphRun};
use crate::paths::Tiling;

pub(crate) fn read(
    layout: &Layout<'_>,
    memory: &mut Memory,
) -> Result<(Vec<GlyphRun>, Vec<Glyph>), Error> {
    let section = layout.section(SectionKind::GlyphRuns);
    let glyph_section = layout.section(SectionKind::Glyphs);
    let outlines = layout.count(SectionKind::GlyphOutlines);
    let mut glyphs = memory.vec(glyph_section.count, &glyph_section)?;
    for record in glyph_section.iter() {
        let record = record?;
        record.zero(29, 3, "a reserved field is not 0")?;
        glyphs.push(Glyph {
            outline: record.index(0, outlines)?,
            transform: record.matrix(4, "the glyph matrix is not finite")?,
            form: record.member(28)?,
        });
    }

    let mut tiling = Tiling::new(glyph_section);
    let mut runs = memory.vec(section.count, &section)?;
    for record in section.iter() {
        let record = record?;
        record.zero(21, 3, "a reserved field is not 0")?;
        let run = GlyphRun {
            glyphs: tiling.next(&record, 0)?,
            em_size: record.positive(8, "the em size is not a finite number greater than 0")?,
            bold_width: record
                .non_negative(12, "the bold width is not a finite number of at least 0")?,
            oblique_angle: record.f32_where(
                16,
                "the oblique angle is not between -pi/2 and pi/2",
                |angle| angle.abs() < FRAC_PI_2,
            )?,
            orientation: record.member(20)?,
        };
        if run.orientation == GlyphOrientation::Horizontal {
            for (glyph, index) in run.glyphs.of(&glyphs).iter().zip(run.glyphs.first..) {
                if glyph.form != GlyphForm::Upright {
                    return Err(glyph_section
                        .record(index)?
                        .malformed(28, "a glyph of a horizontal run is not upright"));
                }
            }
        }
        runs.push(run);
    }
    tiling.finish()?;
    Ok((runs, glyphs))
}
