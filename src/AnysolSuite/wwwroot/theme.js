// Applies the saved (or the system's) colour theme before the page paints, so there is no flash.
(function () {
  var d = document.documentElement, t = null;
  try { t = localStorage.getItem("theme"); } catch (e) { /* storage blocked */ }
  var mq = window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)");
  d.dataset.theme = t === "dark" || t === "light" ? t : (mq && mq.matches ? "dark" : "light");
  if (mq && mq.addEventListener) mq.addEventListener("change", function (e) {
    var saved = null;
    try { saved = localStorage.getItem("theme"); } catch (err) { /* ignore */ }
    if (!saved) d.dataset.theme = e.matches ? "dark" : "light";
  });
})();
