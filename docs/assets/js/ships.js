// ByteNOVA shipyard manifest: filter, search, sort and a detail dialog. Data comes from assets/js/ships-data.js.
(function () {
  "use strict";
  var ships = window.BYTENOVA_SHIPS || [];
  var yards = window.BYTENOVA_YARDS || {};
  var grid = document.getElementById("shipGrid");
  var chipsBox = document.getElementById("yardChips");
  var search = document.getElementById("shipSearch");
  var sortSel = document.getElementById("shipSort");
  var countEl = document.getElementById("resultCount");
  var banner = document.getElementById("yardBanner");
  var empty = document.getElementById("emptyState");
  var dlg = document.getElementById("shipDialog");
  var dlgBody = document.getElementById("shipDialogBody");
  if (!grid) return;

  var state = { yard: "all", q: "", sort: "yard" };
  var nf = new Intl.NumberFormat("en-US");

  function esc(s) {
    return String(s == null ? "" : s).replace(/[&<>"']/g, function (c) {
      return ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c];
    });
  }
  function num(n, unit, digits) {
    if (n == null || isNaN(n)) return "—";
    var v = digits ? Number(n).toFixed(digits) : nf.format(Math.round(n));
    return v + (unit ? " " + unit : "");
  }
  function priceLabel(s) {
    if (s.price) return num(s.price) + " cr";
    return s.id === "kestrel_mk1" ? "Starter ship" : "Not sold";
  }
  function badgeClass(s) {
    if (s.yard === "redwake") return "badge pirate";
    if (s.yard === "thel") return "badge alien";
    return "badge";
  }

  // yard chips
  var order = Object.keys(yards);
  function makeChip(id, label) {
    var b = document.createElement("button");
    var count = id === "all" ? ships.length : ships.filter(function (s) { return s.yard === id; }).length;
    b.type = "button"; b.className = "chip";
    b.innerHTML = esc(label) + '<span class="chip-count">' + count + '</span>';
    b.setAttribute("aria-pressed", id === state.yard ? "true" : "false");
    b.dataset.yard = id;
    b.addEventListener("click", function () { state.yard = id; syncChips(); render(); });
    return b;
  }
  if (chipsBox) {
    chipsBox.appendChild(makeChip("all", "All yards"));
    order.forEach(function (id) { chipsBox.appendChild(makeChip(id, yards[id].short || yards[id].name)); });
  }
  function syncChips() {
    if (!chipsBox) return;
    var cs = chipsBox.querySelectorAll(".chip");
    for (var i = 0; i < cs.length; i++) cs[i].setAttribute("aria-pressed", cs[i].dataset.yard === state.yard ? "true" : "false");
  }

  function filtered() {
    var q = state.q.trim().toLowerCase();
    var out = ships.filter(function (s) {
      if (state.yard !== "all" && s.yard !== state.yard) return false;
      if (!q) return true;
      return (s.name + " " + s.yardName + " " + s.classLabel + " " + s.classification).toLowerCase().indexOf(q) >= 0;
    });
    out.sort(function (a, b) {
      switch (state.sort) {
        case "price-desc": return (b.price || 0) - (a.price || 0);
        case "length": return b.lengthM - a.lengthM;
        case "mass": return b.massKg - a.massKg;
        case "name": return a.name.localeCompare(b.name);
        default: return order.indexOf(a.yard) - order.indexOf(b.yard) || a.name.localeCompare(b.name);
      }
    });
    return out;
  }

  function card(s) {
    var y = yards[s.yard] || {};
    return '<button type="button" class="ship-card" data-ship="' + esc(s.id) + '" aria-label="Open specs for ' + esc(s.name) + '">' +
      '<span class="thumb"><img src="' + esc(s.image) + '" alt="' + esc(s.name) + ' ' + esc(s.classLabel.toLowerCase()) + ' by ' + esc(s.yardName) + '" loading="lazy" width="1024" height="576">' +
      '<span class="' + badgeClass(s) + '">' + esc(s.classLabel) + '</span></span>' +
      '<span class="body"><span class="yard"><img src="' + esc(y.logo) + '" alt="" width="20" height="20">' + esc(s.yardName) + '</span>' +
      '<h3>' + esc(s.name) + '</h3>' +
      '<span class="mini-stats">' +
      '<span>Hull<b>' + num(s.lengthM, "m", 1) + '</b></span>' +
      '<span>Mass<b>' + num(s.massKg / 1000, "t", 1) + '</b></span>' +
      '<span>Hull HP<b>' + num(s.integrity) + '</b></span>' +
      '</span>' +
      '<span class="foot"><span class="price">' + priceLabel(s) + '</span><span class="more">Specs +</span></span>' +
      '</span></button>';
  }

  function render() {
    var list = filtered();
    if (countEl) countEl.textContent = list.length + " of " + ships.length + " hulls" + (state.yard !== "all" ? " · " + (yards[state.yard] ? yards[state.yard].name : "") : "");
    grid.innerHTML = list.map(card).join("");
    if (empty) empty.hidden = list.length !== 0;
    grid.hidden = list.length === 0;
    if (banner) {
      if (state.yard === "all") { banner.classList.remove("show"); banner.innerHTML = ""; }
      else {
        var y = yards[state.yard];
        banner.innerHTML = '<img src="' + esc(y.logo) + '" alt="' + esc(y.name) + ' mark" width="76" height="76">' +
          '<div><h2>' + esc(y.name) + '</h2><div class="motto">' + esc(y.motto) + '</div><p>' + esc(y.blurb) + '</p></div>';
        banner.classList.add("show");
      }
    }
  }

  function armRows(s) {
    if (!s.weapons || !s.weapons.length) return '<div class="spec-row wide"><span class="k">Armament</span><span class="v">unarmed</span></div>';
    return s.weapons.map(function (w) {
      var bits = [];
      if (w.damage != null) bits.push("damage " + w.damage);
      if (w.fireIntervalS) bits.push((1 / w.fireIntervalS).toFixed(1) + " rounds/s");
      if (w.muzzleVelocityMps) bits.push(w.muzzleVelocityMps + " m/s");
      bits.push(w.ammoCapacity ? w.ammoCapacity + " rounds" : "capacitor fed");
      return '<div class="arm-row"><span class="nm">' + esc(w.name) + '</span><span class="qty">× ' + w.count + '</span><span class="st">' + esc(bits.join("  ·  ")) + '</span></div>';
    }).join("");
  }
  function rows(pairs) {
    return pairs.filter(function (p) { return p[1] != null && p[1] !== "" && p[1] !== "—"; }).map(function (p) {
      return '<div class="spec-row' + (p[2] ? " wide" : "") + '"><span class="k">' + esc(p[0]) + '</span><span class="v">' + esc(p[1]) + '</span></div>';
    }).join("");
  }

  function dialogHtml(s) {
    var y = yards[s.yard] || {};
    var gal = (s.gallery || []).map(function (g, i) {
      return '<button type="button" data-src="' + esc(g.src) + '" data-label="' + esc(g.label || s.name) + '" aria-pressed="' + (i === 0 ? "true" : "false") + '"><img src="' + esc(g.src) + '" alt="' + esc(g.label || s.name) + '" loading="lazy"></button>';
    }).join("");
    var hullRows = rows([
      ["Length", num(s.lengthM, "m", 1)],
      ["Beam", num(s.widthM, "m", 1)],
      ["Height", num(s.heightM, "m", 1)],
      ["Dry mass", num(s.massKg / 1000, "t", 1)],
      ["Hull integrity", num(s.integrity)],
      ["Propellant", num(s.propellantKg, "kg")],
      ["Cabin volume", num(s.cabinM3, "m³", 1)],
      ["Airlocks", s.airlocks != null ? String(s.airlocks) : null]
    ]);
    var sysRows = rows([
      ["Reactor", s.reactor ? s.reactor.name + " · " + (s.reactor.outputW / 1e6).toFixed(1) + " MW output" : null, true],
      ["Drive", s.drive ? s.drive.name + " · " + num(s.drive.thrustN / 1000, "kN") + " thrust · Isp " + num(s.drive.ispS, "s") : null, true],
      ["Shield", s.shield ? s.shield.name + " · " + num(s.shield.capacity) + " capacity · " + num(s.shield.regenPerSecond, "/s") : "no emitter", true],
      ["Cargo", num(s.cargoM3, "m³", 1)],
      ["Sensor", s.sensor ? s.sensor.name + " · " + num(s.sensor.rangeM / 1000, "km") + " range · lock " + num(s.sensor.lockTimeS, "s", 1) : null, true],
      ["Hardpoints", s.hardpoints ? String(s.hardpoints) + " fitted" : null],
      ["Missiles", s.missiles && s.missiles.length ? s.missiles.name + " · " + s.missiles.count + " × " + s.missiles.damage + " dmg · " + num(s.missiles.maxLaunchRangeM / 1000, "km", 1) : "none"],
      ["Decoys", s.decoys ? String(s.decoys) + " charges" : null]
    ]);
    var zoneRows = (s.zones || []).map(function (z) { return z.name + " · " + z.volumeM3 + " m³"; }).join("<br>");
    return '<div class="dlg-grid">' +
      '<div class="dlg-media"><img class="hero-img" id="dlgHero" src="' + esc(s.image) + '" alt="' + esc(s.name) + '"><div class="dlg-thumbs" id="dlgThumbs">' + gal + '</div><div class="media-cap" id="dlgCap">' + esc(s.name) + ' · exterior</div></div>' +
      '<div class="dlg-info">' +
      '<div class="dlg-yard"><img src="' + esc(y.logo) + '" alt="" width="26" height="26">' + esc(s.yardName) + '</div>' +
      '<h2>' + esc(s.name) + '</h2><div class="dlg-sub">' + esc(s.classLabel) + (y.motto ? " · " + esc(y.motto) : "") + '</div>' +
      '<div class="dlg-price"><span class="p">' + esc(priceLabel(s)) + '</span><span class="n">' + (s.price ? "at Veyra Highport shipyard" : (s.id === "kestrel_mk1" ? "the ship every pilot starts in" : "no shipyard price")) + '</span></div>' +
      '<div class="spec-block"><h3>Hull</h3><div class="spec-rows">' + hullRows + (zoneRows ? '<div class="spec-row wide"><span class="k">Walkable zones</span><span class="v">' + zoneRows + '</span></div>' : "") + '</div></div>' +
      '<div class="spec-block"><h3>Systems</h3><div class="spec-rows">' + sysRows + '</div></div>' +
      '<div class="spec-block"><h3>Armament</h3>' + armRows(s) + '</div>' +
      '</div></div>';
  }

  function openShip(id, push) {
    var s = ships.filter(function (x) { return x.id === id; })[0];
    if (!s || !dlg || !dlgBody) return;
    dlgBody.innerHTML = dialogHtml(s);
    var thumbs = dlgBody.querySelectorAll("#dlgThumbs button");
    for (var i = 0; i < thumbs.length; i++) {
      thumbs[i].addEventListener("click", function () {
        var src = this.getAttribute("data-src");
        var hero = document.getElementById("dlgHero");
        if (hero) hero.src = src;
        var cap = document.getElementById("dlgCap");
        if (cap) cap.textContent = this.getAttribute("data-label") || "";
        var all = dlgBody.querySelectorAll("#dlgThumbs button");
        for (var j = 0; j < all.length; j++) all[j].setAttribute("aria-pressed", all[j] === this ? "true" : "false");
      });
    }
    dlg.querySelector(".dlg-scroll").scrollTop = 0;
    if (typeof dlg.showModal === "function") dlg.showModal(); else dlg.setAttribute("open", "");
    document.documentElement.style.overflow = "hidden";
    if (push !== false && history.replaceState) history.replaceState(null, "", "#ship=" + encodeURIComponent(id));
  }
  function closeShip() {
    if (!dlg) return;
    if (typeof dlg.close === "function") dlg.close(); else dlg.removeAttribute("open");
    document.documentElement.style.overflow = "";
    if (history.replaceState) history.replaceState(null, "", location.pathname + location.search);
  }

  grid.addEventListener("click", function (e) {
    var b = e.target.closest ? e.target.closest("[data-ship]") : null;
    if (b) openShip(b.getAttribute("data-ship"));
  });
  if (search) search.addEventListener("input", function () { state.q = search.value; render(); });
  if (sortSel) sortSel.addEventListener("change", function () { state.sort = sortSel.value; render(); });
  if (dlg) {
    dlg.addEventListener("click", function (e) { if (e.target === dlg) closeShip(); });
    dlg.addEventListener("close", function () { document.documentElement.style.overflow = ""; if (history.replaceState) history.replaceState(null, "", location.pathname + location.search); });
    var x = dlg.querySelector(".dlg-close");
    if (x) x.addEventListener("click", closeShip);
  }
  window.addEventListener("hashchange", function () {
    var m = /^#ship=(.+)$/.exec(location.hash);
    if (m) openShip(decodeURIComponent(m[1]), false);
  });

  render();
  var m = /^#ship=(.+)$/.exec(location.hash);
  if (m) openShip(decodeURIComponent(m[1]), false);
})();
