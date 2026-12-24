//! Display lists that are valid by construction, from the bytes of an input.
//!
//! Every resource is made when a command needs it, or is one that was made before. A sub-list therefore only refers to what was
//! made before it was finished, which keeps the references free of cycles, and a layer has one `PushLayer`, as the format asks.

use crate::psdl::{
    Bytes, DASHES, EFFECTS, File, GLYPH_OUTLINES, GLYPH_RUNS, GLYPHS, GRADIENT_STOPS,
    IMAGE_EFFECTS, IMAGES, LAYERS, MASKS, NONE, PAGE, PAINTS, PATH_POINTS, PATH_VERBS, PATHS,
    STROKES, op,
};
use crate::source::Source;

/// The most commands of the page, without those that close a scope.
const PAGE_COMMANDS: usize = 24;
/// The most commands of a sub-list. Lists that draw each other multiply.
const LIST_COMMANDS: usize = 6;
const SUB_LISTS: usize = 3;

/// The entries of one table.
#[derive(Default)]
struct Table {
    records: Bytes,
    count: u32,
}

impl Table {
    /// Adds a record and returns its index.
    fn add(&mut self, record: Bytes) -> u32 {
        self.records.0.extend(record.0);
        self.count += 1;
        self.count - 1
    }
}

/// The tables of a list that is being made.
#[derive(Default)]
struct Scene {
    path_records: Vec<[u32; 4]>,
    outline_records: Vec<Option<[u32; 4]>>,
    path_shapes: Vec<Shape>,
    outline_shapes: Vec<Shape>,
    dashes: Table,
    strokes: Table,
    stops: Table,
    paints: Table,
    images: Table,
    image_effects: Table,
    glyphs: Table,
    runs: Table,
    effects: Table,
    masks: Table,
    layers: Table,
    /// The sub-lists that are finished.
    lists: Vec<Vec<Bytes>>,
}

/// A path as its verbs and points.
#[derive(Default)]
struct Shape {
    verbs: Vec<u8>,
    points: Vec<f32>,
}

/// The bytes of the list that an input describes.
#[must_use]
pub fn scene(source: &mut Source<'_>) -> Vec<u8> {
    let mut scene = Scene::default();
    for _ in 0..source.below(SUB_LISTS + 1) {
        let commands = scene.stream(source, LIST_COMMANDS);
        scene.lists.push(commands);
    }
    let page = scene.stream(source, PAGE_COMMANDS);
    let background = source.flag().then(|| scene.color(source));
    scene.file(&page, background)
}

impl Scene {
    fn color(&self, source: &mut Source<'_>) -> [f32; 4] {
        // Colors are straight and may be out of gamut.
        if source.below(16) == 15 {
            return core::array::from_fn(|_| source.number());
        }
        core::array::from_fn(|_| source.unit())
    }

    /// The color of an effect, whose alpha is in range.
    fn effect_color(&self, source: &mut Source<'_>) -> [f32; 4] {
        let [r, g, b, _] = self.color(source);
        [r, g, b, source.unit()]
    }

    fn shape(source: &mut Source<'_>) -> Shape {
        let mut shape = Shape::default();
        for _ in 0..=source.below(3) {
            shape.verbs.push(0);
            shape.points.extend([source.number(), source.number()]);
            for _ in 0..=source.below(6) {
                let verb = 1 + source.below(3) as u8;
                shape.verbs.push(verb);
                shape.points.extend((0..2 * verb).map(|_| source.number()));
            }
            if source.flag() {
                shape.verbs.push(4);
            }
        }
        shape
    }

    /// A path that was made before, or a new one.
    fn path(&mut self, source: &mut Source<'_>) -> u32 {
        let known = self.path_shapes.len();
        let choice = source.below(2 * known + 2);
        if choice < known {
            return choice as u32;
        }
        let shape = match source.below(16) {
            0..=11 => Self::shape(source),
            12 | 13 => {
                let (x, y) = (source.number(), source.number());
                let (right, bottom) = (x + source.length(), y + source.length());
                let points = vec![x, y, right, y, right, bottom, x, bottom];
                let is_finite = right.is_finite() && bottom.is_finite();
                Shape {
                    verbs: vec![0, 1, 1, 1, 4],
                    points: if is_finite { points } else { vec![0.0; 8] },
                }
            }
            // One that is as long as the numbers go, which is where dashes are many.
            14 => Shape {
                verbs: vec![0, 1],
                points: vec![
                    0.0,
                    source.number(),
                    source.number() * 4096.0,
                    source.number(),
                ],
            },
            _ => Shape::default(),
        };
        let shape = if shape.points.iter().all(|value| value.is_finite()) {
            shape
        } else {
            Shape::default()
        };
        self.path_shapes.push(shape);
        known as u32
    }

    fn stroke(&mut self, source: &mut Source<'_>) -> u32 {
        let known = self.strokes.count as usize;
        let choice = source.below(known + 3);
        if choice < known {
            return choice as u32;
        }
        let width = if source.below(6) == 5 {
            0.0
        } else {
            source.length() / 8.0
        };
        let miter_limit = 1.0 + source.length().min(1e6);
        let offset = source.number();
        let pairs = [0, 0, 1, 1, 2, 3][source.below(6)];
        let first = self.dashes.count;
        for _ in 0..2 * pairs {
            // The sum of the lengths is finite.
            let length = (source.positive() / 16.0).clamp(1e-9, 1e30);
            self.dashes.add(Bytes::new().f32(&[length]));
        }
        let record = Bytes::new()
            .f32(&[width, miter_limit, offset])
            .u32(first)
            .u32(2 * pairs)
            .u8(source.below(3) as u8)
            .u8(source.below(3) as u8)
            .u8(u8::from(source.flag()))
            .u8(0);
        self.strokes.add(record)
    }

    /// The first stop of a new gradient and their number.
    fn gradient(&mut self, source: &mut Source<'_>) -> (u32, u32) {
        let first = self.stops.count;
        let count = 1 + source.below(5) as u32;
        let mut offset = 0.0_f32;
        for index in 0..count {
            offset = match source.below(4) {
                // A hard stop, or all stops at one place.
                0 => offset,
                1 if index + 1 == count => 1.0,
                _ => (offset + source.unit()).min(1.0),
            };
            let color = self.color(source);
            self.stops.add(Bytes::new().f32(&[offset]).f32(&color));
        }
        (first, count)
    }

    /// A rect of finite edges; one that is not empty when `min` is above 0.
    fn rect(source: &mut Source<'_>, min: f32) -> [f32; 4] {
        let mut side = || (source.length() / 4.0).clamp(min, 1e18);
        let (width, height) = (side(), side());
        let mut corner = || source.number().clamp(-1e18, 1e18);
        [corner(), corner(), width, height]
    }

    fn paint(&mut self, source: &mut Source<'_>) -> u32 {
        let known = self.paints.count as usize;
        let choice = source.below(known + 3);
        if choice < known {
            return choice as u32;
        }
        let kind = [0, 0, 1, 2, 3, 4, 5, 6, 7, 1, 2, 5][source.below(12)];
        let mut modes = [0_u8; 6];
        let mut stops = (0, 0);
        let mut reference = 0;
        let mut geometry = [0.0_f32; 8];
        if !matches!(kind, 0 | 5 | 6) {
            stops = self.gradient(source);
            let extends = if matches!(kind, 1 | 2 | 7) { 3 } else { 1 };
            modes[0] = source.below(extends) as u8;
            modes[1] = source.below(2) as u8;
            modes[2] = source.below(2) as u8;
        }
        match kind {
            0 => geometry[..4].copy_from_slice(&self.color(source)),
            1 | 7 => geometry[..4].fill_with(|| source.number()),
            2 => {
                geometry[..4].fill_with(|| source.number());
                geometry[4..6].fill_with(|| source.length());
            }
            3 => {
                geometry[..4].copy_from_slice(&Self::rect(source, 0.0));
                geometry[4..].copy_from_slice(&Self::rect(source, 0.0));
            }
            4 => {
                reference = self.path(source);
                geometry[..4].copy_from_slice(&Self::rect(source, 0.0));
            }
            5 => {
                geometry[..4].copy_from_slice(&Self::rect(source, 1e-3));
                if self.lists.is_empty() || source.flag() {
                    modes[5] = 1;
                    reference = self.image(source);
                } else {
                    reference = source.below(self.lists.len()) as u32;
                }
            }
            _ => {
                reference = self.image(source);
                modes[3] = source.below(5) as u8;
                modes[4] = source.below(9) as u8;
                geometry[..2].fill_with(|| source.positive() / 32.0);
                for scale in &mut geometry[..2] {
                    *scale = scale.max(f32::MIN_POSITIVE);
                }
            }
        }
        let transform = if kind == 0 { [0.0; 6] } else { source.matrix() };
        let mut record = Bytes::new().u8(kind);
        record.0.extend(modes);
        let record = record.u8(0).u32(stops.0).u32(stops.1).u32(reference).u32(0);
        self.paints.add(record.f32(&transform).f32(&geometry))
    }

    fn image(&mut self, source: &mut Source<'_>) -> u32 {
        let known = self.images.count as usize;
        let choice = source.below(known + 2);
        if choice < known {
            return choice as u32;
        }
        let handle = 7 + self.images.count;
        let first = self.image_effects.count;
        let count = u32::from(source.below(4) == 3);
        if count == 1 {
            // A grayscale picture. The managed side applies the effects, so the core only sees that there are some.
            self.image_effects.add(Bytes::new().u8(13).zeros(47));
        }
        let crop = [0.0, 0.0, 1.0, 1.0];
        let is_vector = !self.lists.is_empty() && source.flag();
        let record = if is_vector {
            Bytes::new()
                .u8(8)
                .u8(0)
                .u8(1)
                .u8(0)
                .u32(handle)
                .zeros(16)
                .f32(&crop)
                .u32(first)
                .u32(count)
                .u32(source.below(self.lists.len()) as u32)
                .f32(&[source.positive(), source.positive()])
        } else {
            Bytes::new()
                .zeros(4)
                .u32(handle)
                .u32(1 + u32::from(source.byte()))
                .u32(1 + u32::from(source.byte()))
                .f32(&[96.0, 96.0])
                .f32(&crop)
                .u32(first)
                .u32(count)
                .u32(NONE)
                .zeros(8)
        };
        self.images.add(record.zeros(4).fill(0xAB, 32).zeros(32))
    }

    fn run(&mut self, source: &mut Source<'_>) -> u32 {
        let first = self.glyphs.count;
        let is_vertical = source.below(4) == 3;
        let count = source.below(5) as u32;
        for index in 0..count {
            let outline = self.outline(source);
            let size = source.number() / 4.0;
            let transform = match source.below(4) {
                0 => source.matrix(),
                _ => [
                    size,
                    0.0,
                    0.0,
                    -size,
                    source.number() + (index as f32 * size),
                    source.number(),
                ],
            };
            let transform = transform.map(|value| if value.is_finite() { value } else { 0.0 });
            let form = if is_vertical {
                source.below(2) as u8
            } else {
                0
            };
            self.glyphs
                .add(Bytes::new().u32(outline).f32(&transform).u8(form).zeros(3));
        }
        let em_size = source.positive();
        let bold = if source.below(4) == 3 {
            source.length() / 16.0
        } else {
            0.0
        };
        let oblique = if source.below(4) == 3 {
            (source.unit() - 0.5) * 3.1
        } else {
            0.0
        };
        let record = Bytes::new()
            .u32(first)
            .u32(count)
            .f32(&[em_size, bold, oblique]);
        self.runs.add(record.u8(u8::from(is_vertical)).zeros(3))
    }

    fn outline(&mut self, source: &mut Source<'_>) -> u32 {
        let known = self.outline_shapes.len();
        let choice = source.below(known + 2);
        if choice < known {
            return choice as u32;
        }
        // The callback gives those that are not embedded.
        let is_embedded = source.flag();
        let mut shape = if is_embedded {
            Self::shape(source)
        } else {
            Shape::default()
        };
        for value in &mut shape.points {
            *value /= 256.0;
        }
        self.outline_shapes.push(shape);
        self.outline_records.push(is_embedded.then_some([0; 4]));
        known as u32
    }

    fn effect(&mut self, source: &mut Source<'_>) -> Bytes {
        let kind = source.below(7) as u8;
        let radius = source.length() / 16.0;
        let record = Bytes::new().u8(kind);
        let turn = |source: &mut Source<'_>| source.unit() * core::f32::consts::TAU;
        let record = match kind {
            // The outer shadow and the reflection.
            0 | 4 => {
                let record = record
                    .u8(source.below(9) as u8)
                    .u8(source.below(2) as u8)
                    .zeros(5);
                let record = if kind == 0 {
                    let color = self.effect_color(source);
                    record
                        .f32(&color)
                        .f32(&[radius, source.length(), turn(source)])
                } else {
                    let ranges = core::array::from_fn::<f32, 4, _>(|_| source.unit());
                    let record = record.f32(&[radius]).f32(&ranges);
                    record.f32(&[source.length(), turn(source), turn(source)])
                };
                let skews = [source.unit() - 0.5, source.unit() - 0.5];
                record.f32(&[source.factor(), source.factor()]).f32(&skews)
            }
            1 => {
                let color = self.effect_color(source);
                record
                    .zeros(7)
                    .f32(&color)
                    .f32(&[radius, source.length(), turn(source)])
            }
            2 => {
                let color = self.effect_color(source);
                record.zeros(7).f32(&color).f32(&[radius])
            }
            3 => record.zeros(7).f32(&[radius]),
            5 => record
                .u8(0)
                .u8(source.below(2) as u8)
                .zeros(5)
                .f32(&[radius]),
            _ => {
                let paint = self.paint(source);
                record.zeros(2).u8(source.below(16) as u8).u32(paint)
            }
        };
        let length = record.0.len();
        record.zeros(56 - length)
    }

    fn mask(&mut self, source: &mut Source<'_>) -> Option<u32> {
        if self.lists.is_empty() || source.below(3) != 2 {
            return None;
        }
        let kind = source.below(2) as u8;
        let has_table = source.flag();
        let list = source.below(self.lists.len()) as u32;
        let backdrop =
            core::array::from_fn::<f32, 4, _>(|_| if kind == 0 { 0.0 } else { source.unit() });
        let mut record = Bytes::new().u8(kind).u8(u8::from(has_table)).zeros(2);
        record = record.u32(list).f32(&backdrop).zeros(8);
        record = if has_table {
            let (start, step) = (source.byte(), source.byte());
            (0..=255_u8).fold(record, |record, at| {
                record.u8(start.wrapping_add(at.wrapping_mul(step)))
            })
        } else {
            record.zeros(256)
        };
        Some(self.masks.add(record))
    }

    fn layer(&mut self, source: &mut Source<'_>) -> u32 {
        let opacity = if source.flag() { source.unit() } else { 1.0 };
        let blend = if source.flag() {
            source.below(16) as u8
        } else {
            0
        };
        let is_isolated = source.below(4) != 3;
        let clip = if source.below(4) == 3 {
            self.path(source)
        } else {
            NONE
        };
        let mask = self.mask(source).unwrap_or(NONE);
        let effects: Vec<Bytes> = (0..source.below(6).saturating_sub(2))
            .map(|_| self.effect(source))
            .collect();
        let first = self.effects.count;
        let count = effects.len() as u32;
        for effect in effects {
            self.effects.add(effect);
        }
        let bounds = (source.below(4) == 3).then(|| Self::rect(source, 0.0));
        let operator = if source.below(4) == 3 {
            source.below(13) as u8
        } else {
            0
        };
        let record = Bytes::new()
            .f32(&[opacity])
            .u8(blend)
            .u8(u8::from(is_isolated))
            .u8(u8::from(bounds.is_some()))
            .u8(0)
            .u32(clip)
            .u32(mask)
            .u32(first)
            .u32(count)
            .f32(&bounds.unwrap_or_default());
        self.layers.add(record.u8(operator).zeros(3))
    }

    /// The commands of a stream, whose scopes are closed.
    fn stream(&mut self, source: &mut Source<'_>, most: usize) -> Vec<Bytes> {
        let mut commands = Vec::new();
        let mut scopes = Vec::new();
        for _ in 0..source.below(most + 1) {
            let command = match source.below(32) {
                0..=8 => {
                    let (path, paint) = (self.path(source), self.paint(source));
                    op(8).u32(path).u32(paint).u8(source.below(2) as u8)
                }
                9..=13 => {
                    let (path, stroke) = (self.path(source), self.stroke(source));
                    let paint = self.paint(source);
                    op(9).u32(path).u32(stroke).u32(paint)
                }
                14 | 15 => self.picture(source),
                16 | 17 => {
                    let run = self.run(source);
                    let choice = source.below(4);
                    let fill = if choice == 1 {
                        NONE
                    } else {
                        self.paint(source)
                    };
                    let (stroke, paint) = if choice == 0 {
                        (NONE, NONE)
                    } else {
                        (self.stroke(source), self.paint(source))
                    };
                    op(11).u32(run).u32(fill).u32(stroke).u32(paint)
                }
                18 | 19 if !self.lists.is_empty() => {
                    let list = source.below(self.lists.len()) as u32;
                    op(12).u32(list).f32(&source.matrix())
                }
                20 | 21 => {
                    scopes.push(2);
                    op(1).f32(&source.matrix())
                }
                22 | 23 => {
                    scopes.push(5);
                    let path = self.path(source);
                    op(3)
                        .u32(path)
                        .u8(source.below(2) as u8)
                        .u8(source.below(2) as u8)
                }
                24 => {
                    scopes.push(5);
                    op(4).u32(self.run(source))
                }
                25..=28 => {
                    scopes.push(7);
                    op(6).u32(self.layer(source))
                }
                29 => {
                    scopes.push(16);
                    op(15).u8(source.below(3) as u8)
                }
                _ => match scopes.pop() {
                    Some(closer) => op(closer),
                    None => continue,
                },
            };
            commands.push(command);
        }
        commands.extend(scopes.into_iter().rev().map(op));
        commands
    }

    fn picture(&mut self, source: &mut Source<'_>) -> Bytes {
        let image = self.image(source);
        let placement = match source.below(3) {
            0 => source.matrix(),
            _ => [
                source.number(),
                0.0,
                0.0,
                source.number(),
                source.number(),
                source.number(),
            ],
        };
        let part = match source.below(4) {
            0 => {
                let [x, y] = [source.unit(), source.unit()];
                [x, y, (1.0 - x) * source.unit(), (1.0 - y) * source.unit()]
            }
            1 => Self::rect(source, 0.0),
            _ => [0.0, 0.0, 1.0, 1.0],
        };
        let command = op(10).u32(image).f32(&placement).f32(&part);
        command.f32(&[source.unit()]).u8(source.below(4) as u8)
    }

    /// Lays the tables out as a file.
    fn file(mut self, page: &[Bytes], background: Option<[f32; 4]>) -> Vec<u8> {
        let mut file = File::minimal();
        file.minor = 2;
        file.patch(PAGE, 0, Bytes::new().f32(&[256.0, 256.0]));
        if let Some(color) = background {
            file.patch(PAGE, 8, Bytes::new().f32(&color).u8(1));
        }

        // The paths and then the outlines share two arrays.
        let (mut verbs, mut points) = (Vec::new(), Bytes::new());
        let mut place = |shape: &Shape| {
            let record = [
                verbs.len() as u32,
                shape.verbs.len() as u32,
                points.0.len() as u32 / 8,
                shape.points.len() as u32 / 2,
            ];
            verbs.extend_from_slice(&shape.verbs);
            points.0.extend(Bytes::new().f32(&shape.points).0);
            record
        };
        self.path_records
            .extend(self.path_shapes.iter().map(&mut place));
        for (record, shape) in self.outline_records.iter_mut().zip(&self.outline_shapes) {
            if let Some(record) = record {
                *record = place(shape);
            }
        }
        let words = |record: Bytes, values: &[u32]| values.iter().fold(record, |r, &v| r.u32(v));
        let paths = self
            .path_records
            .iter()
            .fold(Bytes::new(), |all, record| words(all, record));
        let outlines = self
            .outline_records
            .iter()
            .fold(Bytes::new(), |all, record| match record {
                Some(record) => words(all.u32(1), record).zeros(4),
                None => all.zeros(24),
            });

        let tables = [
            (PATHS, 16, paths),
            (PATH_VERBS, 1, Bytes(verbs)),
            (PATH_POINTS, 8, points),
            (STROKES, 24, self.strokes.records),
            (DASHES, 4, self.dashes.records),
            (PAINTS, 80, self.paints.records),
            (GRADIENT_STOPS, 20, self.stops.records),
            (IMAGES, 128, self.images.records),
            (IMAGE_EFFECTS, 48, self.image_effects.records),
            (GLYPH_OUTLINES, 24, outlines),
            (GLYPH_RUNS, 24, self.runs.records),
            (GLYPHS, 32, self.glyphs.records),
            (LAYERS, 44, self.layers.records),
            (EFFECTS, 56, self.effects.records),
            (MASKS, 288, self.masks.records),
        ];
        for (kind, stride, records) in tables {
            if !records.0.is_empty() {
                file.put(kind, stride, records);
            }
        }
        let lists: Vec<&[Bytes]> = self.lists.iter().map(Vec::as_slice).collect();
        file.streams(page, &lists);
        file.bytes()
    }
}
