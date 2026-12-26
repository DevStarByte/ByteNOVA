// ByteNOVA home page: hero slideshow and the trailer modal (YouTube embed or local preview video). No dependencies.
(function () {
  "use strict";
  var dlg = document.getElementById("trailerDialog");
  var vid = document.getElementById("trailerVideo");
  var frame = document.getElementById("trailerFrame");
  var openers = document.querySelectorAll("[data-open-trailer]");

  function openTrailer() {
    if (!dlg) return;
    if (typeof dlg.showModal === "function") dlg.showModal(); else dlg.setAttribute("open", "");
    if (frame) {
      frame.src = frame.getAttribute("data-src");
    } else if (vid) {
      vid.currentTime = 0;
      var p = vid.play();
      if (p && p.catch) p.catch(function () {});
    }
    document.documentElement.style.overflow = "hidden";
  }
  function stopMedia() {
    if (frame) frame.src = "";
    if (vid) vid.pause();
    document.documentElement.style.overflow = "";
  }
  for (var i = 0; i < openers.length; i++) openers[i].addEventListener("click", openTrailer);
  if (dlg) {
    dlg.addEventListener("close", stopMedia);
    dlg.addEventListener("click", function (e) { if (e.target === dlg) closeTrailer(); });
    var x = dlg.querySelector(".close-x");
    if (x) x.addEventListener("click", closeTrailer);
  }
  function closeTrailer() {
    if (!dlg) return;
    if (typeof dlg.close === "function") dlg.close(); else dlg.removeAttribute("open");
    stopMedia();
  }

  // Hero slideshow: clean frames from the trailer cross-fade behind the headline.
  var slides = document.querySelectorAll(".hero-slide");
  if (slides.length > 1) {
    var reduce = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (!reduce) {
      var idx = 0, timer = null;
      for (var j = 0; j < slides.length; j++) slides[j].classList.toggle("on", j === 0);
      var hero = document.getElementById("top");
      var advance = function () {
        slides[idx].classList.remove("on");
        // restart the slow zoom on the outgoing slide once it has faded out
        (function (old) { setTimeout(function () { if (!old.classList.contains("on")) old.style.transform = ""; }, 1900); })(slides[idx]);
        idx = (idx + 1) % slides.length;
        slides[idx].classList.add("on");
      };
      var start = function () { if (!timer) timer = setInterval(advance, 5600); };
      var stop = function () { clearInterval(timer); timer = null; };
      start();
      if (hero && "IntersectionObserver" in window) {
        new IntersectionObserver(function (en) { if (en[0].isIntersecting) start(); else stop(); }, { threshold: 0.05 }).observe(hero);
      }
      document.addEventListener("visibilitychange", function () { if (document.hidden) stop(); else start(); });
    }
  }
})();
