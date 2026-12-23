// Transitions (FR-WEB-168). Each kind says how the slide that goes (out) and the slide that comes (in) look at a time p from 0 to 1.
// The numbers are those of the transition composer of PowerSharp (docs/spec/20-animation-transitions.md section 6.10).
const maskName = CSS.supports("mask-image", "none") ? "mask" : "webkitMask";
const clamp = p => Math.min(1, Math.max(0, p));
const smooth = p => { p = clamp(p); return p * p * (3 - 2 * p); };
const sigmoid = (p, center, slope) => {
  const curve = x => 1 / (1 + Math.exp((center - x) * slope));
  return (curve(p) - curve(0)) / (curve(1) - curve(0));
};

// How much of the slide that comes shows at a distance from where it starts, behind a front of a width.
const cover = (distance, width, p) => smooth(((1 + width) * p - distance) / width);

// The stops of a gradient whose alpha is a function of the way from 0 to 1.
const stops = (alpha, place, count) => {
  const list = [];
  for (let i = 0; i <= count; i++) {
    list.push("rgba(0,0,0," + alpha(i / count).toFixed(3) + ") " + (place(i / count) * 100).toFixed(3) + "%");
  }
  return list.join();
};
const same = t => t;
const line = (side, alpha) => "linear-gradient(to " + side + "," + stops(alpha, same, 48) + ")";
const middle = t => Math.abs(2 * t - 1);
const sides = { left: [-1, 0], right: [1, 0], up: [0, -1], down: [0, 1], leftUp: [-1, -1], rightUp: [1, -1], leftDown: [-1, 1], rightDown: [1, 1] };
const cssSides = { left: "left", right: "right", up: "top", down: "bottom" };
const move = (side, part) => ({ transform: "translate(" + side[0] * part * 100 + "%," + side[1] * part * 100 + "%)" });
const masked = image => ({ in: { [maskName + "Image"]: image }, out: {} });

// The random numbers of the composer: SplitMix64.
const randomOf = seed => {
  const start = BigInt(seed);
  const cut = n => BigInt.asUintN(64, n);
  return index => {
    let z = cut(start + BigInt(index + 1) * 0x9E3779B97F4A7C15n);
    z = cut((z ^ (z >> 30n)) * 0xBF58476D1CE4E5B9n);
    z = cut((z ^ (z >> 27n)) * 0x94D049BB133111EBn);
    return Number((z ^ (z >> 31n)) >> 11n) / 2 ** 53;
  };
};

// The angles are those of a square: a turn on another page is bent.
const turn = (count, alpha, w, h) => {
  const bend = t => {
    const angle = t * 2 * Math.PI;
    const own = Math.atan2(w * Math.sin(angle), h * Math.cos(angle)) / (2 * Math.PI);
    return t === 1 ? 1 : (own + 1) % 1;
  };
  const parts = [];
  for (let i = 0; i < count; i++) {
    parts.push(stops(alpha, t => bend((i + t) / count), count > 4 ? 24 : 64));
  }
  return "conic-gradient(" + parts.join() + ")";
};

const kinds = {
  cut: transition => p => transition.variant && p < .5 ? { in: { opacity: 0 }, out: { opacity: 0 } } : { in: { opacity: 1 }, out: { opacity: 0 } },
  fade: transition => p => transition.variant
    ? { in: { opacity: clamp(2 * p - 1) }, out: { opacity: clamp(1 - 2 * p) } }
    : { in: { opacity: smooth(p) }, out: { opacity: 1 } },
  push: transition => p => {
    const q = p < .5 ? 2 * p * p : 1 - 2 * (1 - p) * (1 - p);
    return { in: move(sides[transition.direction], q - 1), out: move(sides[transition.direction], q) };
  },
  cover: transition => p => {
    const side = sides[transition.direction];
    return { in: move(side, (side[0] && side[1] ? sigmoid(p, .272, 9.1) : sigmoid(p, .5, 12.5)) - 1), out: {} };
  },
  uncover: transition => p => {
    const side = sides[transition.direction];
    return { in: {}, out: move(side, side[0] && side[1] ? sigmoid(p, .249, 23.7) : sigmoid(p, .5, 11)) };
  },
  wipe: transition => p => masked(line(cssSides[transition.direction], t => cover(t, 1, p))),
  split: transition => p => masked(line(transition.variant === "vertical" ? "right" : "bottom", t => cover(transition.direction === "in" ? 1 - middle(t) : middle(t), 1, p))),
  zoom: transition => p => {
    const isIn = transition.direction === "in";
    const edge = 50 - 50 * clamp(isIn ? 1 - 2 * p : 2 * p - 1);
    return { in: {}, out: {}, [isIn ? "out" : "in"]: { clipPath: "inset(" + edge + "%)" } };
  },
  reveal: transition => p => {
    const isFirst = p < .5;
    const isBlack = transition.variant === "black";
    const q = clamp(isFirst ? p / (isBlack ? .5 : .47) : (p - (isBlack ? .49 : .53)) / .47);
    const fromRight = isFirst !== isBlack;
    const image = line(transition.direction === "left" ? "left" : "right", t => {
      const alpha = smooth((5 * q - (fromRight ? t : 1 - t)) / 4);
      return isFirst ? 1 - alpha : alpha;
    });
    const name = maskName + "Image";
    return { in: { opacity: isFirst ? 0 : 1, [name]: isFirst ? "none" : image }, out: { opacity: isFirst ? 1 : 0, [name]: isFirst ? image : "none" } };
  },
  shape: (transition, w, h) => p => {
    const alpha = t => cover(t, 1 / 3, p);
    if (transition.variant === "circle") {
      return masked("radial-gradient(circle " + Math.hypot(w, h) / 2 + "px at 50% 50%," + stops(alpha, same, 48) + ")");
    }
    if (transition.variant === "plus") {
      return masked(line("right", t => alpha(middle(t))) + "," + line("bottom", t => alpha(middle(t))));
    }
    // A quarter of the page for each corner. The places are in the keyframes: Chromium drops those of a style whose image comes from an animation only.
    return {
      in: {
        [maskName + "Image"]: ["top left", "top right", "bottom left", "bottom right"].map(corner => line(corner, alpha)).join(),
        [maskName + "Size"]: "50% 50%",
        [maskName + "Position"]: "0 0,100% 0,0 100%,100% 100%",
        [maskName + "Repeat"]: "no-repeat"
      },
      out: {}
    };
  },
  clock: (transition, w, h) => p => {
    if (transition.variant === "wedge") {
      return masked(turn(1, t => cover(1 - middle(t), 1 / 3, p), w, h));
    }
    return masked(turn(Number(transition.variant), t => cover(transition.direction ? 1 - t : t, 1 / 8, p), w, h));
  },
  randomBars: (transition, w, h) => {
    const isUpright = transition.variant === "vertical";
    const count = Math.min(512, Math.max(2, Math.round(72 * (isUpright ? w : h) / Math.min(w, h))));
    const random = randomOf(transition.seed);
    const times = Array.from({ length: count }, (_, i) => random(i));
    return p => masked("linear-gradient(to " + (isUpright ? "right" : "bottom") + "," + stops(t => cover(times[Math.round(t * (count - 1))], 1, p), same, count - 1) + ")");
  },
  dissolve: (transition, w, h) => {
    const random = randomOf(transition.seed);
    const times = Array.from({ length: 55 * 42 }, (_, i) => random(i));
    return p => {
      let path = "";
      for (let row = 0; row < 42; row++) {
        for (let column = 0; column < 55; column++) {
          const first = column;
          while (column < 55 && times[row * 55 + column] < p) {
            column++;
          }
          if (column > first) {
            path += "M" + (first * w / 55).toFixed(1) + " " + (row * h / 42).toFixed(1) + "H" + (column * w / 55).toFixed(1) + "V" + ((row + 1) * h / 42).toFixed(1) + "H" + (first * w / 55).toFixed(1) + "Z";
          }
        }
      }
      return { in: { clipPath: "path(\"" + (path || "M0 0") + "\")" }, out: {} };
    };
  }
};

// The color of a slide is a rectangle right in its picture; everything else is in groups.
const paperOf = slide => [...slide.box.querySelectorAll(".ps-visual>svg>rect")].slice(0, 1);

// Starts a transition and gets its animations, which end together.
const startTransition = (from, to) => {
  const transition = to.transition;
  const w = stage.clientWidth;
  const h = stage.clientHeight;
  const look = (kinds[transition.type] || kinds.fade)(transition, w, h);
  const count = transition.type === "dissolve" ? 32 : 4 * Math.min(30, Math.max(1, Math.ceil(transition.durationMs / 64)));
  const ins = [];
  const outs = [];
  for (let i = 0; i <= count; i++) {
    const frame = look(i / count);
    ins.push(frame.in);
    outs.push(frame.out);
  }
  const isOutOnTop = transition.type === "uncover" || (transition.type === "zoom" && transition.direction === "in");
  from.section.style.zIndex = isOutOnTop ? 1 : 0;
  to.section.style.zIndex = isOutOnTop ? 0 : 1;
  const timing = { duration: transition.durationMs, fill: "both" };
  const animations = [to.box.animate(ins, timing), from.box.animate(outs, timing)];
  if (transition.type === "reveal" && !transition.variant) {
    // Only what is on the slides fades; between them is one color that turns into the other.
    const papers = [...paperOf(from), ...paperOf(to)];
    const colors = papers.map(paper => ({ backgroundColor: getComputedStyle(paper).fill }));
    papers.forEach(paper => { paper.style.visibility = "hidden"; });
    if (colors.length > 0) {
      animations.push(stage.animate([colors[0], colors[colors.length - 1]], timing));
    }
  }
  return animations;
};
const endTransition = (from, to) => {
  for (const slide of [from, to]) {
    slide.section.style.zIndex = "";
    paperOf(slide).forEach(paper => { paper.style.visibility = ""; });
  }
};
