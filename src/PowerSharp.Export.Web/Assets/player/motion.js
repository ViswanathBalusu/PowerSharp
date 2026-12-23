// The data of the show, the elements of the page, and whether the viewer wants less motion (FR-WEB-174).
// All parts of the player share one scope. Nothing here makes markup from data: the parts only set text, attributes and styles.
const data = JSON.parse(document.getElementById("ps-timeline").textContent);
const options = data.player;
const root = document.documentElement;
const show = document.querySelector(".ps-show");
const stage = show.querySelector(".ps-stage");
const slides = data.slides.map(slide => {
  const section = document.getElementById("slide-" + slide.number);
  return { ...slide, section, box: section.querySelector(".ps-slide-box") };
});
const motion = matchMedia("(prefers-reduced-motion: reduce)");
const isReduced = () => options.reducedMotion && motion.matches;
