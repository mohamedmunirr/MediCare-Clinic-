/* Doctor dashboard behaviour (prototype #p-day): KPI count-up and the "Visits by day" bar fill.
   Progressive enhancement only: the server already renders the final numbers and bar heights,
   and nothing moves when the visitor prefers reduced motion (or requestAnimationFrame is missing). */
(function () {
  "use strict";

  var root = document.getElementById("p-day");
  if (!root) return;
  if (window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;
  if (typeof window.requestAnimationFrame !== "function") return;

  function qsa(selector) { return Array.prototype.slice.call(root.querySelectorAll(selector)); }

  /* ---- Bars grow from zero with a short stagger, like the prototype ---- */
  var bars = qsa(".vb i[data-h]");
  if (bars.length) {
    bars.forEach(function (bar) {
      bar.style.transition = "none";
      bar.style.height = "0%";
    });
    window.requestAnimationFrame(function () {
      window.requestAnimationFrame(function () {
        bars.forEach(function (bar, i) {
          bar.style.transition = "";
          window.setTimeout(function () {
            bar.style.height = bar.getAttribute("data-h") + "%";
          }, 120 + i * 60);
        });
      });
    });
  }

  /* ---- KPI values count up from zero; data-s is an optional suffix such as " min" ---- */
  qsa("[data-n]").forEach(function (el) {
    var target = Number(el.getAttribute("data-n"));
    if (!isFinite(target) || target <= 0) return;
    var suffix = el.getAttribute("data-s") || "";
    var duration = 700;
    var start = null;
    function frame(ts) {
      if (start === null) start = ts;
      var p = Math.min(1, (ts - start) / duration);
      var eased = 1 - Math.pow(1 - p, 3);
      el.textContent = Math.round(target * eased) + suffix;
      if (p < 1) window.requestAnimationFrame(frame);
      else el.textContent = target + suffix;
    }
    window.requestAnimationFrame(frame);
  });
})();
