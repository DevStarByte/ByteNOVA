// ByteNOVA shared behaviour: header state, mobile navigation, hero slideshow and the trailer modal. No dependencies.
(function () {
  "use strict";

  // Header: solid background after scrolling, and an accessible mobile menu.
  var head = document.querySelector("[data-header]");
  var navToggle = document.querySelector("[data-nav-toggle]");
  if (head) {
    var onScroll = function () { head.classList.toggle("scrolled", window.scrollY > 24); };
    onScroll();
    window.addEventListener("scroll", onScroll, { passive: true });
  }
  function setNav(open) {
    if (!head || !navToggle) return;
    head.classList.toggle("nav-open", open);
    navToggle.setAttribute("aria-expanded", open ? "true" : "false");
    navToggle.setAttribute("aria-label", open ? "Close menu" : "Open menu");
    var label = navToggle.querySelector(".nav-toggle-label");
    if (label) label.textContent = open ? "Close" : "Menu";
  }
  if (head && navToggle) {
    navToggle.addEventListener("click", function () { setNav(!head.classList.contains("nav-open")); });
    var nav = document.getElementById("siteNav");
    if (nav) nav.addEventListener("click", function (e) { if (e.target.closest && e.target.closest("a")) setNav(false); });
    document.addEventListener("click", function (e) { if (head.classList.contains("nav-open") && !head.contains(e.target)) setNav(false); });
    document.addEventListener("keydown", function (e) { if (e.key === "Escape" && head.classList.contains("nav-open")) { setNav(false); navToggle.focus(); } });
    window.addEventListener("resize", function () { if (window.innerWidth > 860) setNav(false); });
  }

  // Trailer modal: YouTube embed when online, or a local preview video.
  var dlg = document.getElementById("trailerDialog");
  var vid = document.getElementById("trailerVideo");
  var frame = document.getElementById("trailerFrame");
  var openers = document.querySelectorAll("[data-open-trailer]");

  function openTrailer() {
    if (!dlg) return;
    setNav(false);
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
  function closeTrailer() {
    if (!dlg) return;
    if (typeof dlg.close === "function") dlg.close(); else dlg.removeAttribute("open");
    stopMedia();
  }
  for (var i = 0; i < openers.length; i++) openers[i].addEventListener("click", openTrailer);
  if (dlg) {
    dlg.addEventListener("close", stopMedia);
    dlg.addEventListener("click", function (e) { if (e.target === dlg) closeTrailer(); });
    var x = dlg.querySelector(".close-x");
    if (x) x.addEventListener("click", closeTrailer);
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
        (function (old) { setTimeout(function () { if (!old.classList.contains("on")) old.style.transform = ""; }, 1900); })(slides[idx]);
        idx = (idx + 1) % slides.length;
        slides[idx].classList.add("on");
      };
      var start = function () { if (!timer && !document.hidden) timer = setInterval(advance, 5600); };
      var stop = function () { clearInterval(timer); timer = null; };
      start();
      if (hero && "IntersectionObserver" in window) {
        new IntersectionObserver(function (en) { if (en[0].isIntersecting) start(); else stop(); }, { threshold: 0.05 }).observe(hero);
      }
      document.addEventListener("visibilitychange", function () { if (document.hidden) stop(); else start(); });
    }
  }
})();
