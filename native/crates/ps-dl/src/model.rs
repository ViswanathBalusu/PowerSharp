//! The decoded display list.
//!
//! The model holds what the core draws. It has the flat layout of the file: one array per resource kind, and [`Range`]s
//! into shared arrays for points, dashes, stops, glyphs and effects. Indices were checked by the decoder, so a consumer
//! that looks one up with `get` always finds an entry. Text, links, tags and element annotations have no effect on pixels:
//! they are validated and only their counts are kept.

use crate::commands::Commands;
use crate::error::Stream;
use crate::features::FeatureSet;
use crate::header::{SECTION_KINDS, SectionInfo};
use crate::reader::wire_enum;

/// x, y.
pub type Point = [f32; 2];
/// x, y, width, height.
pub type Rect = [f32; 4];
/// Red, green, blue, alpha: non-linear sRGB, straight alpha.
pub type Color = [f32; 4];
/// M11, M12, M21, M22, M31, M32 of a row-vector matrix, `p' = p x M`.
pub type Matrix = [f32; 6];

/// The identity matrix.
pub const IDENTITY: Matrix = [1.0, 0.0, 0.0, 1.0, 0.0, 0.0];

/// Consecutive entries of a shared array.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct Range {
    /// The first entry.
    pub first: u32,
    /// The number of entries.
    pub count: u32,
}

impl Range {
    /// The entries of `array` in this range; empty when the range does not lie in it.
    #[must_use]
    pub fn of<T>(self, array: &[T]) -> &[T] {
        usize::try_from(self.first)
            .ok()
            .zip(usize::try_from(self.count).ok())
            .and_then(|(first, count)| array.get(first..first.checked_add(count)?))
            .unwrap_or_default()
    }
}

wire_enum! {
    /// What a page is.
    PageKind { Slide = 0, NotesPage = 1, HandoutPage = 2, ShapeThumbnail = 3, Other = 4 }
}
wire_enum! {
    /// A path verb; it consumes 1, 1, 2, 3 and 0 points.
    Verb { MoveTo = 0, LineTo = 1, QuadTo = 2, CubicTo = 3, Close = 4 }
}
wire_enum! {
    /// The rule that decides what is inside a path.
    FillRule { NonZero = 0, EvenOdd = 1 }
}
wire_enum! {
    /// The end of an open subpath or dash.
    StrokeCap { Flat = 0, Square = 1, Round = 2 }
}
wire_enum! {
    /// The corner of a stroke.
    StrokeJoin { Miter = 0, Round = 1, Bevel = 2 }
}
wire_enum! {
    /// The kind of a paint.
    PaintKind {
        Solid = 0,
        LinearGradient = 1,
        RadialGradient = 2,
        RectGradient = 3,
        ShapeGradient = 4,
        Pattern = 5,
        Image = 6,
        SweepGradient = 7,
    }
}
wire_enum! {
    /// How the result of a layer is composited with its backdrop (FR-DLS-047).
    CompositeOperator {
        SourceOver = 0,
        Clear = 1,
        Copy = 2,
        Destination = 3,
        DestinationOver = 4,
        SourceIn = 5,
        DestinationIn = 6,
        SourceOut = 7,
        DestinationOut = 8,
        SourceAtop = 9,
        DestinationAtop = 10,
        Xor = 11,
        PlusLighter = 12,
    }
}
wire_enum! {
    /// What a gradient does outside its stops.
    ExtendMode { Pad = 0, Repeat = 1, Reflect = 2 }
}
wire_enum! {
    /// The space in which stops are interpolated.
    GradientSpace { Srgb = 0, LinearSrgb = 1 }
}
wire_enum! {
    /// Whether stops are interpolated premultiplied.
    AlphaInterpolation { Premultiplied = 0, Straight = 1 }
}
wire_enum! {
    /// How an image paint repeats.
    ImageTileMode { None = 0, Tile = 1, FlipX = 2, FlipY = 3, FlipXy = 4 }
}
wire_enum! {
    /// One of nine positions: of an image paint or of an effect.
    Alignment {
        TopLeft = 0,
        Top = 1,
        TopRight = 2,
        Left = 3,
        Center = 4,
        Right = 5,
        BottomLeft = 6,
        Bottom = 7,
        BottomRight = 8,
    }
}
wire_enum! {
    /// The blend mode of a layer or a fill overlay.
    BlendMode {
        Normal = 0,
        Multiply = 1,
        Screen = 2,
        Overlay = 3,
        Darken = 4,
        Lighten = 5,
        ColorDodge = 6,
        ColorBurn = 7,
        HardLight = 8,
        SoftLight = 9,
        Difference = 10,
        Exclusion = 11,
        Hue = 12,
        Saturation = 13,
        Color = 14,
        Luminosity = 15,
    }
}
wire_enum! {
    /// How an image is sampled.
    ImageInterpolation { Bilinear = 0, Nearest = 1, Bicubic = 2, HighQuality = 3 }
}
wire_enum! {
    /// Whether a run is set horizontally.
    GlyphOrientation { Horizontal = 0, Vertical = 1 }
}
wire_enum! {
    /// The form of a glyph of a vertical run; its matrix already contains it.
    GlyphForm { Upright = 0, Rotated90 = 1 }
}
wire_enum! {
    /// What a soft mask takes from its content.
    MaskKind { Alpha = 0, Luminosity = 1 }
}
wire_enum! {
    /// The kind of a layer effect.
    EffectKind {
        OuterShadow = 0,
        InnerShadow = 1,
        Glow = 2,
        SoftEdge = 3,
        Reflection = 4,
        Blur = 5,
        FillOverlay = 6,
    }
}
wire_enum! {
    /// The kind of an artifact scope.
    ArtifactKind { Background = 0, Pagination = 1, Layout = 2 }
}

/// The page.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Page {
    /// Width in points.
    pub width: f32,
    /// Height in points.
    pub height: f32,
    /// The background, or `None` for a transparent page.
    pub background: Option<Color>,
    /// What the page is.
    pub kind: PageKind,
    /// The zero-based page index.
    pub index: u32,
    /// The stream of the page.
    pub stream: StreamRange,
}

/// A command stream: bytes of [`DisplayList::commands`] and the number of commands in them.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct StreamRange {
    /// The bytes.
    pub bytes: Range,
    /// The number of commands.
    pub commands: u32,
}

/// A path: ranges of [`DisplayList::verbs`] and [`DisplayList::points`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Path {
    /// The verbs; a canonical sequence (FR-DLS-022).
    pub verbs: Range,
    /// The points that the verbs consume.
    pub points: Range,
}

/// A stroke style.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Stroke {
    /// Width in user-space points; 0 is a hairline.
    pub width: f32,
    /// At least 1.
    pub miter_limit: f32,
    /// Where the dash pattern starts.
    pub dash_offset: f32,
    /// Dash and gap lengths in [`DisplayList::dashes`]; empty for a solid stroke.
    pub dashes: Range,
    /// The cap.
    pub cap: StrokeCap,
    /// The join.
    pub join: StrokeJoin,
    /// Whether the cap applies to every dash.
    pub caps_on_dashes: bool,
}

/// A gradient stop.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct GradientStop {
    /// In [0, 1], not below the stop before it.
    pub offset: f32,
    /// The color.
    pub color: Color,
}

/// What every gradient has.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Gradient {
    /// At least one entry of [`DisplayList::stops`].
    pub stops: Range,
    /// `Pad` for the kinds without a mode.
    pub extend: ExtendMode,
    /// The interpolation space.
    pub space: GradientSpace,
    /// The alpha mode.
    pub alpha: AlphaInterpolation,
}

/// The tile of a pattern.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Tile {
    /// A sub-list.
    SubList(u32),
    /// An image.
    Image(u32),
}

/// The geometry and colors of a paint.
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum PaintSource {
    /// One color.
    Solid(Color),
    /// Along a line.
    Linear {
        /// The start.
        start: Point,
        /// The end.
        end: Point,
        /// The colors.
        gradient: Gradient,
    },
    /// Between two circles.
    Radial {
        /// The center of the focal circle.
        focal_center: Point,
        /// Its radius.
        focal_radius: f32,
        /// The center of the outer circle.
        center: Point,
        /// Its radius.
        radius: f32,
        /// The colors.
        gradient: Gradient,
    },
    /// From a rectangle to the rectangle around it.
    Rect {
        /// The inner rectangle.
        focus: Rect,
        /// The outer rectangle.
        bounds: Rect,
        /// The colors.
        gradient: Gradient,
    },
    /// From a rectangle to a path around it.
    Shape {
        /// The path.
        boundary: u32,
        /// The inner rectangle.
        focus: Rect,
        /// The colors.
        gradient: Gradient,
    },
    /// Colors by the angle around `center`, from the positive x axis toward the positive y axis of the paint space, in radians.
    Sweep {
        center: Point,
        start_angle: f32,
        end_angle: f32,
        gradient: Gradient,
    },
    /// A repeated tile.
    Pattern {
        /// The content.
        tile: Tile,
        /// The tile rectangle.
        rect: Rect,
    },
    /// An image.
    Image {
        /// The image.
        image: u32,
        /// How it repeats.
        tile_mode: ImageTileMode,
        /// Where the grid starts.
        alignment: Alignment,
        /// The scale of each axis.
        scale: [f32; 2],
    },
}

/// A paint.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Paint {
    /// The paint transform; the identity for a solid paint.
    pub transform: Matrix,
    /// The rest.
    pub source: PaintSource,
}

impl Paint {
    /// The kind.
    #[must_use]
    pub const fn kind(&self) -> PaintKind {
        match self.source {
            PaintSource::Solid(_) => PaintKind::Solid,
            PaintSource::Linear { .. } => PaintKind::LinearGradient,
            PaintSource::Radial { .. } => PaintKind::RadialGradient,
            PaintSource::Rect { .. } => PaintKind::RectGradient,
            PaintSource::Shape { .. } => PaintKind::ShapeGradient,
            PaintSource::Sweep { .. } => PaintKind::SweepGradient,
            PaintSource::Pattern { .. } => PaintKind::Pattern,
            PaintSource::Image { .. } => PaintKind::Image,
        }
    }
}

/// The drawing of a vector image.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct VectorContent {
    /// The sub-list that draws it.
    pub sub_list: u32,
    /// The intrinsic size in points.
    pub size: [f32; 2],
}

/// An image, whose pixels the caller supplies by handle.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Image {
    /// The handle to pass to `get_image`; unique in the file.
    pub handle: u32,
    /// The intrinsic width in pixels.
    pub width: u32,
    /// The intrinsic height in pixels.
    pub height: u32,
    /// The resolution, 0 when not stated.
    pub dpi: [f32; 2],
    /// The crop in the unit square of the image; `get_image` has applied it.
    pub crop: Rect,
    /// The sub-list of a vector image.
    pub vector: Option<VectorContent>,
    /// Whether the image has effects, which `get_image` applies.
    pub has_effects: bool,
}

/// A glyph outline in em units, +y up.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum GlyphOutline {
    /// The path is in the file.
    Embedded(Path),
    /// The path comes from `get_glyph_outline`, with the index of this entry as the outline ID.
    Requested,
}

/// A glyph.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Glyph {
    /// The outline.
    pub outline: u32,
    /// Outline space to page space.
    pub transform: Matrix,
    /// Information only.
    pub form: GlyphForm,
}

/// A glyph run.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct GlyphRun {
    /// The glyphs in [`DisplayList::glyphs`].
    pub glyphs: Range,
    /// The em size in points.
    pub em_size: f32,
    /// The synthetic bold width that the outlines already have.
    pub bold_width: f32,
    /// The synthetic slant that the matrices already have.
    pub oblique_angle: f32,
    /// Information only.
    pub orientation: GlyphOrientation,
}

/// The parameters of a layer.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Layer {
    /// In [0, 1].
    pub opacity: f32,
    /// The blend mode.
    pub blend: BlendMode,
    /// Whether the group is isolated.
    pub isolated: bool,
    /// The path that clips the group.
    pub clip_path: Option<u32>,
    /// The soft mask.
    pub mask: Option<u32>,
    /// The effect stack in [`DisplayList::effects`].
    pub effects: Range,
    /// The bounds hint.
    pub bounds: Option<Rect>,
    /// The operator that composites the blended result; `SourceOver` in a file of minor version 0.
    pub composite: CompositeOperator,
}

/// A layer effect. Radii and distances are at least 0, angles are radians.
#[derive(Debug, Clone, Copy, PartialEq)]
#[allow(
    missing_docs,
    reason = "the fields are those of docs/formats/psdl.md section 5.9"
)]
pub enum Effect {
    /// A shadow behind the content.
    OuterShadow {
        color: Color,
        blur_radius: f32,
        distance: f32,
        direction: f32,
        scale: [f32; 2],
        skew: [f32; 2],
        alignment: Alignment,
        rotate_with_shape: bool,
    },
    /// A shadow inside the content.
    InnerShadow {
        color: Color,
        blur_radius: f32,
        distance: f32,
        direction: f32,
    },
    /// A colored halo.
    Glow { color: Color, radius: f32 },
    /// A faded edge.
    SoftEdge { radius: f32 },
    /// A mirrored copy.
    Reflection {
        blur_radius: f32,
        opacity: [f32; 2],
        position: [f32; 2],
        distance: f32,
        direction: f32,
        fade_direction: f32,
        scale: [f32; 2],
        skew: [f32; 2],
        alignment: Alignment,
        rotate_with_shape: bool,
    },
    /// A blur of the content.
    Blur { radius: f32, grow: bool },
    /// A paint blended over the content.
    FillOverlay { paint: u32, blend: BlendMode },
}

impl Effect {
    /// The kind.
    #[must_use]
    pub const fn kind(&self) -> EffectKind {
        match self {
            Self::OuterShadow { .. } => EffectKind::OuterShadow,
            Self::InnerShadow { .. } => EffectKind::InnerShadow,
            Self::Glow { .. } => EffectKind::Glow,
            Self::SoftEdge { .. } => EffectKind::SoftEdge,
            Self::Reflection { .. } => EffectKind::Reflection,
            Self::Blur { .. } => EffectKind::Blur,
            Self::FillOverlay { .. } => EffectKind::FillOverlay,
        }
    }

    /// The radius in points; 0 for an effect without one.
    #[must_use]
    pub const fn radius(&self) -> f32 {
        match *self {
            Self::OuterShadow { blur_radius, .. }
            | Self::InnerShadow { blur_radius, .. }
            | Self::Reflection { blur_radius, .. } => blur_radius,
            Self::Glow { radius, .. } | Self::SoftEdge { radius } | Self::Blur { radius, .. } => {
                radius
            }
            Self::FillOverlay { .. } => 0.0,
        }
    }
}

/// A soft mask.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Mask {
    /// The kind.
    pub kind: MaskKind,
    /// The sub-list that draws the mask.
    pub sub_list: u32,
    /// The backdrop of a luminosity mask; all 0 for an alpha mask.
    pub backdrop: Color,
    /// Replaces mask value i by entry i.
    pub table: Option<[u8; 256]>,
}

/// The number of entries of each table that a command can name.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
#[allow(
    missing_docs,
    reason = "each field is the count of the table of the same name"
)]
pub struct TableCounts {
    pub paths: u32,
    pub paints: u32,
    pub strokes: u32,
    pub images: u32,
    pub glyph_runs: u32,
    pub sub_lists: u32,
    pub layers: u32,
    pub links: u32,
    pub tags: u32,
    pub elements: u32,
}

impl TableCounts {
    const EMPTY: Self = Self {
        paths: 0,
        paints: 0,
        strokes: 0,
        images: 0,
        glyph_runs: 0,
        sub_lists: 0,
        layers: 0,
        links: 0,
        tags: 0,
        elements: 0,
    };
}

/// A decoded, validated display list, independent of the bytes it was read from.
#[derive(Debug)]
pub struct DisplayList {
    /// The minor version of the file.
    pub minor: u16,
    /// The sections of the file in kind order.
    pub sections: [Option<SectionInfo>; SECTION_KINDS],
    /// The page.
    pub page: Page,
    /// The command streams; read them with [`DisplayList::page_commands`] and [`DisplayList::sub_list_commands`].
    pub commands: Vec<u8>,
    /// The streams of the sub-lists.
    pub sub_lists: Vec<StreamRange>,
    /// The paths.
    pub paths: Vec<Path>,
    /// The verbs of all paths and embedded outlines.
    pub verbs: Vec<Verb>,
    /// The points of all paths and embedded outlines.
    pub points: Vec<Point>,
    /// The stroke styles.
    pub strokes: Vec<Stroke>,
    /// The dash arrays.
    pub dashes: Vec<f32>,
    /// The paints.
    pub paints: Vec<Paint>,
    /// The gradient stops.
    pub stops: Vec<GradientStop>,
    /// The images.
    pub images: Vec<Image>,
    /// The glyph outlines.
    pub outlines: Vec<GlyphOutline>,
    /// The glyph runs.
    pub glyph_runs: Vec<GlyphRun>,
    /// The glyphs of all runs.
    pub glyphs: Vec<Glyph>,
    /// The layers; a `PushLayer` command names one, and no two commands name the same.
    pub layers: Vec<Layer>,
    /// The effects of all layers.
    pub effects: Vec<Effect>,
    /// The soft masks.
    pub masks: Vec<Mask>,
    /// The table sizes, links, tags and element annotations included.
    pub counts: TableCounts,
    /// What the list uses.
    pub features: FeatureSet,
}

impl DisplayList {
    /// A list of an empty page of size 0.
    #[must_use]
    pub const fn empty() -> Self {
        Self {
            minor: 0,
            sections: [None; SECTION_KINDS],
            page: Page {
                width: 0.0,
                height: 0.0,
                background: None,
                kind: PageKind::Slide,
                index: 0,
                stream: StreamRange {
                    bytes: Range { first: 0, count: 0 },
                    commands: 0,
                },
            },
            commands: Vec::new(),
            sub_lists: Vec::new(),
            paths: Vec::new(),
            verbs: Vec::new(),
            points: Vec::new(),
            strokes: Vec::new(),
            dashes: Vec::new(),
            paints: Vec::new(),
            stops: Vec::new(),
            images: Vec::new(),
            outlines: Vec::new(),
            glyph_runs: Vec::new(),
            glyphs: Vec::new(),
            layers: Vec::new(),
            effects: Vec::new(),
            masks: Vec::new(),
            counts: TableCounts::EMPTY,
            features: FeatureSet::EMPTY,
        }
    }

    /// The commands of the page.
    #[must_use]
    pub fn page_commands(&self) -> Commands<'_> {
        Commands::new(self, self.page.stream, Stream::Page)
    }

    /// The commands of a sub-list, or `None` when there is no such sub-list.
    #[must_use]
    pub fn sub_list_commands(&self, sub_list: u32) -> Option<Commands<'_>> {
        let stream = *self.sub_lists.get(usize::try_from(sub_list).ok()?)?;
        Some(Commands::new(self, stream, Stream::SubList(sub_list)))
    }

    /// The bytes of memory that the arrays of the list hold.
    #[must_use]
    pub fn memory_bytes(&self) -> usize {
        fn bytes<T>(vec: &Vec<T>) -> usize {
            vec.capacity().saturating_mul(size_of::<T>())
        }
        [
            bytes(&self.commands),
            bytes(&self.sub_lists),
            bytes(&self.paths),
            bytes(&self.verbs),
            bytes(&self.points),
            bytes(&self.strokes),
            bytes(&self.dashes),
            bytes(&self.paints),
            bytes(&self.stops),
            bytes(&self.images),
            bytes(&self.outlines),
            bytes(&self.glyph_runs),
            bytes(&self.glyphs),
            bytes(&self.layers),
            bytes(&self.effects),
            bytes(&self.masks),
        ]
        .into_iter()
        .fold(0, usize::saturating_add)
    }
}
