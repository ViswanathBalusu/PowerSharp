// The slide is as large as the page allows, in its own proportions (FR-WEB-181).
const bar = show.querySelector(".ps-bar");
const panel = show.querySelector(".ps-panel");
const picture = slides[0].box.style.aspectRatio.split("/").map(Number);
const fit = () => {
  const height = show.clientHeight - (bar ? bar.offsetHeight : 0) - (panel ? panel.offsetHeight : 0);
  const width = Math.max(1, Math.min(show.clientWidth, height * picture[0] / picture[1]));
  stage.style.width = width + "px";
  stage.style.height = width * picture[1] / picture[0] + "px";
};
