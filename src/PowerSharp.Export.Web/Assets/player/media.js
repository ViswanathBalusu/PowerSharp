// Sounds and videos (FR-WEB-177). Nothing plays before the viewer did something; what a slide asked for until then waits.
let hasGesture = false;
let waiting = [];

const runMedia = (slide, effect) => {
  if (!hasGesture) {
    waiting.push([slide, effect]);
    return;
  }
  const shape = effect.target.split("-")[1];
  const media = slide.box.querySelector(".ps-player[data-ref=\"slide:" + slide.id + "/shape:" + shape + "\"]");
  if (!media) {
    return;
  }
  const command = effect.command === "toggle" ? (media.paused ? "resume" : "pause") : effect.command;
  if (command === "play") {
    media.currentTime = (effect.atMs || 0) / 1000;
  }
  if (command === "play" || command === "resume") {
    // A browser may still refuse; the viewer has the controls of the media.
    media.play().catch(() => {});
    return;
  }
  media.pause();
  if (command === "stop") {
    media.currentTime = 0;
  }
};

const stopMedia = slide => {
  waiting = [];
  for (const media of slide.section.querySelectorAll("video,audio")) {
    media.pause();
  }
};

const noteGesture = () => {
  if (!hasGesture) {
    hasGesture = true;
    const all = waiting;
    waiting = [];
    all.forEach(item => runMedia(...item));
  }
};
addEventListener("pointerdown", noteGesture, true);
addEventListener("keydown", noteGesture, true);
