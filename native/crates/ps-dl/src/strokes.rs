//! `STROKES` and `DASHES` (docs/formats/psdl.md section 5.5).

use crate::alloc::Memory;
use crate::error::Error;
use crate::header::{Layout, SectionKind};
use crate::model::Stroke;
use crate::paths::Tiling;

pub(crate) fn read(
    layout: &Layout<'_>,
    memory: &mut Memory,
) -> Result<(Vec<Stroke>, Vec<f32>), Error> {
    let section = layout.section(SectionKind::Strokes);
    let dash_section = layout.section(SectionKind::Dashes);
    let mut dashes: Vec<f32> = memory.vec(dash_section.count, &dash_section)?;
    for record in dash_section.iter() {
        dashes.push(record?.positive(0, "a dash entry is not a finite number greater than 0")?);
    }

    let mut tiling = Tiling::new(dash_section);
    let mut strokes = memory.vec(section.count, &section)?;
    for record in section.iter() {
        let record = record?;
        let stroke = Stroke {
            width: record
                .non_negative(0, "the stroke width is not a finite number of at least 0")?,
            miter_limit: record.f32_where(
                4,
                "the miter limit is not a finite number of at least 1",
                |limit| limit >= 1.0,
            )?,
            dash_offset: record.f32(8, "the dash offset is not finite")?,
            dashes: tiling.next(&record, 12)?,
            cap: record.member(20)?,
            join: record.member(21)?,
            caps_on_dashes: record.flag(22)?,
        };
        record.zero(23, 1, "a reserved field is not 0")?;
        if !stroke.dashes.count.is_multiple_of(2) {
            return Err(record.malformed(16, "the number of dash entries is odd"));
        }
        let sum: f32 = stroke.dashes.of(&dashes).iter().sum();
        if !sum.is_finite() {
            return Err(record.malformed(12, "the sum of the dash entries is not finite"));
        }
        strokes.push(stroke);
    }
    tiling.finish()?;
    Ok((strokes, dashes))
}
