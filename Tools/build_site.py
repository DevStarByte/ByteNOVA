#!/usr/bin/env python3
"""Build the ByteNOVA website (GitHub Pages, output in docs/).

Reads the real game data so the site stays true to the project:
- Data/Ships/*.json            hull, cabin, components of every ship
- Data/Components/*.json       systems and weapons on each ship
- Data/Economy/halden_economy.json  shipyard prices at Veyra Highport
- Assets/Branding/...          ship and interior renders, logos, icons
- Trailer/ByteNOVA_trailer.mp4 trailer (poster and, if present, a local preview; the MP4 itself is not copied:
                                the site embeds the YouTube upload)
- Trailer/ByteNOVA_trailer_poster.jpg poster
- /tmp/trailer_frames          raw trailer frames for the screen gallery (optional, ffmpeg fallback)

The trailer video is embedded from YouTube (default video id in DEFAULT_YT_ID below; override it with the
TRAILER_YT_ID environment variable or a local Trailer/youtube.txt holding the id or a full link).

Usage: python3 Tools/build_site.py [--stills-only] [--no-images]
Sources: Tools/site/style.css, app.js, ships.js (copied to docs/assets/).
"""
import html
import json
import os
import re
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DOCS = os.path.join(ROOT, "docs")
SITE_SRC = os.path.join(ROOT, "Tools", "site")
FRAMES = os.environ.get("FRAMES_DIR", "/tmp/trailer_frames")
GITHUB = "https://github.com/DevStarByte/ByteNOVA"
DEFAULT_YT_ID = "C-FHPcR_mXs"   # ByteNOVA trailer on YouTube: https://youtu.be/C-FHPcR_mXs


def _youtube_id():
    """Trailer video id. Order: TRAILER_YT_ID env, local Trailer/youtube.txt (id or any YouTube link), then the default."""
    raw = os.environ.get("TRAILER_YT_ID", "").strip()
    path = os.path.join(ROOT, "Trailer", "youtube.txt")
    if not raw and os.path.exists(path):
        with open(path, encoding="utf-8") as f:
            raw = f.read().strip()
    m = re.search(r"(?:v=|youtu\.be/|shorts/|embed/)([A-Za-z0-9_-]{11})", raw)
    if m:
        return m.group(1)
    if re.fullmatch(r"[A-Za-z0-9_-]{11}", raw):
        return raw
    return DEFAULT_YT_ID


YT_ID = _youtube_id()

# ---------------------------------------------------------------- yards
# Order follows Documentation/SHIP_MANUFACTURERS.md. Mottos and blurbs come from each yard's README.
YARDS = {
    "halden": dict(
        name="Halden Orbital Works", short="Halden", niche="General-purpose working ships",
        motto="Built to be worked.",
        blurb="Halden Orbital Works started as the repair dock for the crews who bolted Highport together. "
              "When the station was done the crews still needed ships, so the dock began to build them with the same "
              "frames, plates and people. Boxy pressure hulls, wrap-on armour, exposed engine drums."),
    "tarnholt": dict(
        name="Tarnholt Heavy Works", short="Tarnholt", niche="Heavy haulage and mining",
        motto="We build the frame first. Then we hang a ship in it.",
        blurb="Tarnholt began as the repair gang of a Kessin belt ore dock, welding other yards' haulers back together "
              "after one overload too many. Then the gang stopped patching and built its own: a bare load frame with a "
              "cab at one end and drives at the other."),
    "averline": dict(
        name="Averline Coachworks", short="Averline", niche="Elegant touring and exploration",
        motto="We build the way there.",
        blurb="Averline began on Veyra Highport as a two-bay trim shop, refitting working hulls for owners who had come "
              "to live aboard them. It still draws the cabin first, then the lightest shell that will hold it."),
    "isenmark": dict(
        name="Isenmark Arsenal", short="Isenmark", niche="Military fighters and patrol craft",
        motto="Built to be shot at.",
        blurb="Isenmark began as the proof house of the Halden system, where other people's armour was taken to be "
              "fired at. After forty years of writing down how hulls fail, it started building ones that fail later."),
    "ruddock": dict(
        name="Ruddock Yard", short="Ruddock", niche="Cheap, rugged frontier craft",
        motto="It flies. It'll fly tomorrow. If it doesn't, here's the spanner.",
        blurb="Ruddock Yard began as a breaker's slip on the edge of the system, cutting up haulers whose owners had "
              "stopped paying berth fees. The parts outlived the ships, so old Ruddock bolted the good ones back "
              "together for miners and homesteaders no showroom would lend to."),
    "celandine": dict(
        name="Celandine Institute", short="Celandine", niche="Science and medical",
        motto="We come out when others are told to stay in.",
        blurb="The Celandine Institute began as the infirmary of a survey camp on the edge of the Halden system. When "
              "a relief flight took nineteen hours to reach them, the camp doctor and rigger drew a better ship, and "
              "every hull since is signed off by someone who has to work in it."),
    "skerrow": dict(
        name="Skerrow Speedworks", short="Skerrow", niche="Racing and fast couriers",
        motto="Slip through.",
        blurb="Skerrow Speedworks began as three mechanics on a ring-ice tug, betting their wages on who could thread "
              "the Skerrow gap fastest. They hung the tug's engines on wishbones either side of the thinnest pressure "
              "hull they could seal and have not been beaten through the gap since."),
    "redwake": dict(
        name="Redwake Breakers", short="Redwake", niche="Pirate raiders and rebuilt prize hulls",
        motto="Take what floats.",
        blurb="Redwake Breakers is a co-operative of shipwrights, salvagers and thieves working from a hidden slip on "
              "the rim of the Kessin belt. They take prizes, cut them down, straighten the keel and bolt teeth back on: "
              "no hull leaves with papers, none leaves without teeth."),
    "thel": dict(
        name="Thel Hivewrights", short="Thel", niche="Living bio-ships: scouts, haulers, pilgrims",
        motto="The hull is not built. It is taught to grow.",
        blurb="Thel Hivewrights are a guild of bio-growers on a warm reef that drifts through the outer belt. A Thel "
              "hull starts as a chitin seed around a pilot's pod and is fed, trimmed and sung to until it carries a "
              "crew, a reactor and a cargo cradle through vacuum."),
}

# ship id -> (yard, image stem). Hero image is <stem>.jpg (or <stem>_hero.jpg for Skerrow).
HEROES = {
    "kestrel_mk1": ("halden", "kestrel"), "petrel_gs1": ("halden", "petrel"),
    "tarnholt_drover": ("tarnholt", "drover"), "tarnholt_auger": ("tarnholt", "auger"),
    "averline_solenne": ("averline", "solenne"), "averline_longmere": ("averline", "longmere"),
    "im7_ravelin": ("isenmark", "ravelin"), "im21_barbican": ("isenmark", "barbican"),
    "ruddock_tinker": ("ruddock", "tinker"), "ruddock_dray": ("ruddock", "dray"), "ruddock_bollard": ("ruddock", "bollard"),
    "comfrey_ra2": ("celandine", "comfrey"), "eyebright_sv4": ("celandine", "eyebright"),
    "squall_sr1": ("skerrow", "squall"), "courant_sc2": ("skerrow", "courant"),
    "redwake_mako": ("redwake", "mako"), "redwake_lamprey": ("redwake", "lamprey"), "redwake_barracuda": ("redwake", "barracuda"),
    "thel_nym": ("thel", "nym"), "thel_vesh": ("thel", "vesh"), "thel_orru": ("thel", "orru"),
}

CLASS_LABELS = {
    "LightFighter": "Light fighter", "PatrolGunboat": "Patrol gunboat", "ScienceVessel": "Science vessel",
    "Salvage tug": "Salvage tug", "Runabout": "Runabout", "Explorer": "Explorer", "Tourer": "Tourer",
    "Ambulance": "Ambulance", "Courier": "Courier", "Interceptor": "Interceptor", "Corvette": "Corvette",
    "Gunboat": "Gunboat", "Raider": "Raider", "Cutter": "Cutter", "Mining": "Mining ship", "Hauler": "Hauler",
    "Scout": "Scout", "Pilgrim": "Pilgrim", "Racer": "Racer",
}

# Trailer stills: (key, shot frame in /tmp/trailer_frames, fallback time in the MP4 in seconds, caption, wide)
STILLS = [
    ("highport", ("highport", 60), 6.5, "Veyra Highport, Halden system", False),
    ("highport2", ("highport2", 70), None, "Veyra Highport, west wing and bay 01", False),
    ("ores", ("ores", 75), 16.4, "Ores Mining Outpost, ore silos and smelter", False),
    ("kessin", ("kessin", 75), 21.4, "Kessin Claim, asteroid mining", False),
    ("aurax", ("aurax", 75), 26.4, "Aurax Refinery, tank farm and flare stack", False),
    ("kestrel", ("kestrel", 40), None, "Kestrel Mk I, Halden Orbital Works", False),
    ("petrel", ("petrel", 40), None, "Petrel GS-1, Halden Orbital Works", False),
    ("thel", ("thel", 45), None, "Thel Hive-fleet: Nym, Vesh and Orru", False),
    ("battle", ("battle", 90), 34.4, "Raiders in the belt, live AI gunfight", False),
    ("concourse", ("concourse", 65), 45.3, "Veyra Highport concourse, operations board", False),
    ("cantina", ("cantina", 60), 49.8, "The Long Haul cantina", False),
    ("hangar", ("hangar", 70), 53.3, "Highport hangar, land, step out, walk", False),
]

FEATURES = [
    ("averline/longmere_saloon", "tile-wide", "Longmere saloon, Averline Coachworks"),
    ("celandine/comfrey_treatment_bay", "tile-narrow", "Comfrey RA-2 treatment bay, Celandine Institute"),
    ("halden/petrel_cargo", "tile-quad", "Petrel GS-1 cargo hold"),
    ("thel/nym_cockpit", "tile-quad", "Thel Nym cockpit"),
    ("skerrow/squall_cabin", "tile-quad", "Squall SR-1 cabin"),
    ("redwake/mako_cabin", "tile-quad", "Redwake Mako cabin"),
]


# ---------------------------------------------------------------- helpers
def e(s):
    return html.escape(str(s), quote=True)


def n(v, d=0):
    if v is None:
        return "—"
    return f"{v:,.{d}f}"


def load_json(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def build_data():
    """Read ship + component + economy data and return (ships, comps)."""
    comps = {}
    for fn in sorted(os.listdir(os.path.join(ROOT, "Data", "Components"))):
        if fn.endswith(".json"):
            for c in load_json(os.path.join(ROOT, "Data", "Components", fn)):
                comps[c["id"]] = c
    eco = load_json(os.path.join(ROOT, "Data", "Economy", "halden_economy.json"))
    prices = {o["ship"]: o["price"] for o in eco.get("shipyard", [])}
    ships = []
    for fn in sorted(os.listdir(os.path.join(ROOT, "Data", "Ships"))):
        if not fn.endswith(".json"):
            continue
        d = load_json(os.path.join(ROOT, "Data", "Ships", fn))
        sid = d["id"]
        yard, stem = HEROES[sid]
        hull = d["hull"]
        parts = [comps.get(c["component"], {}) for c in d.get("components", [])]
        by_type = {}
        for c in parts:
            by_type.setdefault(c.get("type", "?"), []).append(c)

        def first(t):
            lst = by_type.get(t) or []
            return lst[0] if lst else None

        weapons = []
        for w in by_type.get("weapon", []):
            hit = next((x for x in weapons if x["name"] == w["name"]), None)
            info = dict(name=w["name"], count=1, damage=w.get("damage"), fireIntervalS=w.get("fireIntervalS"),
                        muzzleVelocityMps=w.get("muzzleVelocityMps"), ammoCapacity=w.get("ammoCapacity", 0))
            if hit:
                hit["count"] += 1
            else:
                weapons.append(info)
        reactor = first("reactor")
        drive = first("engine")
        shield = first("shield")
        sensor = first("sensor")
        rack = first("missile_rack")
        cargo = sum(c.get("capacityM3", 0) for c in by_type.get("cargo", []))
        hardpoints = sum(1 for c in by_type.get("hardpoint", []))
        decoys = sum(int(c.get("charges", c.get("count", c.get("decoys", 0)) or 0)) for c in by_type.get("decoy_dispenser", []))
        cabin = d.get("cabin", {})
        zones = [dict(name=z.get("name", z.get("id")), volumeM3=z.get("volumeM3")) for z in cabin.get("zones", [])]
        ships.append(dict(
            id=sid, name=d["model"], yard=yard, yardName=d["manufacturer"], classification=d["classification"],
            classLabel=CLASS_LABELS.get(d["classification"], d["classification"]),
            price=prices.get(sid),
            lengthM=hull["length"], widthM=hull["width"], heightM=hull["height"],
            massKg=hull["structureMassKg"], integrity=hull["integrity"],
            propellantKg=d.get("propellantCapacityKg"), cabinM3=cabin.get("volumeM3"),
            airlocks=len(cabin.get("airlocks", [])), zones=zones,
            reactor=dict(name=reactor["name"], outputW=reactor.get("outputW")) if reactor else None,
            drive=dict(name=drive["name"], thrustN=drive.get("thrustN"), ispS=drive.get("ispS")) if drive else None,
            shield=dict(name=shield["name"], capacity=shield.get("capacity"), regenPerSecond=shield.get("regenPerSecond")) if shield else None,
            sensor=dict(name=sensor["name"], rangeM=sensor.get("rangeM"), lockTimeS=sensor.get("lockTimeS")) if sensor else None,
            missiles=dict(name=rack["name"], count=rack.get("missiles"), damage=rack.get("damage"),
                          maxLaunchRangeM=rack.get("maxLaunchRangeM")) if rack else None,
            cargoM3=cargo, hardpoints=hardpoints, decoys=decoys or None,
            weapons=weapons,
            gallery=[],  # filled by prepare_images
        ))
    return ships, comps


# ---------------------------------------------------------------- images
def save_jpg_cover(img, path, width, quality=82):
    from PIL import Image
    if img.mode not in ("RGB", "L"):
        img = img.convert("RGB")
    if img.width > width:
        img = img.resize((width, round(img.height * width / img.width)), Image.LANCZOS)
    img.save(path, "JPEG", quality=quality, optimize=True, progressive=True)


def copy_logo(src, dst, size=256):
    from PIL import Image
    im = Image.open(src).convert("RGBA")
    im.thumbnail((size, size), Image.LANCZOS)
    if im.size != (size, size):
        canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        canvas.paste(im, ((size - im.width) // 2, (size - im.height) // 2), im)
        im = canvas
    im.save(dst, "PNG", optimize=True)


def ffmpeg_still(video, t, dst, width=1280):
    cmd = ["ffmpeg", "-y", "-loglevel", "error", "-ss", f"{t:.2f}", "-i", video, "-frames:v", "1",
           "-vf", f"scale={width}:-2", "-q:v", "3", dst]
    subprocess.run(cmd, check=True)


def prepare_images(ships):
    from PIL import Image
    img_dir = os.path.join(DOCS, "assets", "img")
    for sub in ("ships", "logos", "stills", "site", "video"):
        os.makedirs(os.path.join(img_dir, sub), exist_ok=True)

    # yard logos
    for slug in YARDS:
        src = os.path.join(ROOT, "Assets", "Branding", "Manufacturers", slug, "logo.png")
        if os.path.exists(src):
            copy_logo(src, os.path.join(img_dir, "logos", slug + ".png"), 256)
        YARDS[slug]["logo"] = f"assets/img/logos/{slug}.png"

    # site icon
    icon = os.path.join(ROOT, "Assets", "Branding", "icon_512.png")
    if os.path.exists(icon):
        copy_logo(icon, os.path.join(img_dir, "icon.png"), 256)
        copy_logo(icon, os.path.join(img_dir, "favicon.png"), 64)

    # ship heroes, galleries
    for s in ships:
        yard, stem = HEROES[s["id"]]
        folder = os.path.join(ROOT, "Assets", "Branding", "Manufacturers", yard)
        hero = None
        for cand in (stem + "_hero.jpg", stem + ".jpg"):
            p = os.path.join(folder, cand)
            if os.path.exists(p):
                hero = p
                break
        if not hero:
            print("WARN no hero image for", s["id"])
            continue
        hero_name = s["id"] + ".jpg"
        save_jpg_cover(Image.open(hero), os.path.join(img_dir, "ships", hero_name), 1024)
        s["image"] = "assets/img/ships/" + hero_name
        gallery = [dict(src=s["image"], label=s["name"] + " · exterior")]
        extras = []
        for fn in sorted(os.listdir(folder)):
            if fn == os.path.basename(hero) or not fn.endswith(".jpg"):
                continue
            if fn.startswith(stem + "_"):
                extras.append(fn)
        suffix_order = {"rear": 1, "side": 1, "stern": 2, "spine": 2, "engineering": 3, "bridge": 4, "cockpit": 5,
                        "saloon": 6, "cabin": 7, "hold": 8, "cargo": 8, "laboratory": 9, "treatment_bay": 9, "bay": 9, "crew": 9}
        extras.sort(key=lambda f: (suffix_order.get(f[len(stem) + 1:-4], 20), f))

        def lbl(fn):
            return fn[len(stem) + 1:-4].replace("_", " ").capitalize()
        for fn in extras:
            out = f"{s['id']}__{fn[len(stem) + 1:-4]}.jpg"
            save_jpg_cover(Image.open(os.path.join(folder, fn)), os.path.join(img_dir, "ships", out), 1024)
            gallery.append(dict(src="assets/img/ships/" + out, label=s["name"] + " · " + lbl(fn)))
        s["gallery"] = gallery

    # feature tiles (interiors)
    feature_out = []
    for rel, css, cap in FEATURES:
        yard, name = rel.split("/")
        src = os.path.join(ROOT, "Assets", "Branding", "Manufacturers", yard, name + ".jpg")
        if not os.path.exists(src):
            print("WARN missing feature image", src)
            continue
        out = f"assets/img/stills/feat_{yard}_{name}.jpg"
        save_jpg_cover(Image.open(src), os.path.join(DOCS, out.replace("/", os.sep)), 1280, 84)
        feature_out.append(dict(src=out, css=css, caption=cap))

    # trailer stills for the screen gallery
    still_out = []
    video = os.path.join(ROOT, "Trailer", "ByteNOVA_trailer.mp4")
    for key, (shot, idx), vt, cap, wide in STILLS:
        dst = os.path.join(img_dir, "stills", key + ".jpg")
        raw = os.path.join(FRAMES, f"{shot}_{idx:05d}.png")
        made = False
        if os.path.exists(raw):
            save_jpg_cover(Image.open(raw), dst, 1280, 84)
            made = True
        elif vt is not None and os.path.exists(video):
            try:
                ffmpeg_still(video, vt, dst, 1280)
                made = True
            except Exception as ex:  # noqa: BLE001
                print("WARN could not make still", key, ex)
        if made:
            still_out.append(dict(src=f"assets/img/stills/{key}.jpg", caption=cap, wide=wide, key=key))
        else:
            print("WARN still skipped (no raw frame and no fallback):", key)

    # poster only: the MP4 is uploaded to YouTube and never copied into docs/ (keep the play button poster light)
    vid_dir = os.path.join(DOCS, "assets", "video")
    os.makedirs(vid_dir, exist_ok=True)
    stale = os.path.join(vid_dir, "trailer.mp4")
    if os.path.exists(stale):
        os.remove(stale)
    src_poster = os.path.join(ROOT, "Trailer", "ByteNOVA_trailer_poster.jpg")
    dst_poster = os.path.join(vid_dir, "poster.jpg")
    if os.path.exists(src_poster) and (not os.path.exists(dst_poster) or os.path.getmtime(src_poster) > os.path.getmtime(dst_poster) + 1):
        save_jpg_cover(Image.open(src_poster), dst_poster, 1600, 88)
    return feature_out, still_out


def write_data_js(ships):
    os.makedirs(os.path.join(DOCS, "assets", "js"), exist_ok=True)
    yards = {}
    for slug, y in YARDS.items():
        yards[slug] = dict(name=y["name"], short=y["short"], niche=y["niche"], motto=y["motto"], blurb=y["blurb"],
                           logo=y.get("logo", f"assets/img/logos/{slug}.png"))
    with open(os.path.join(DOCS, "assets", "js", "ships-data.js"), "w", encoding="utf-8") as f:
        f.write("// Generated by Tools/build_site.py from Data/Ships and Data/Components. Do not edit by hand.\n")
        f.write("window.BYTENOVA_YARDS = " + json.dumps(yards, ensure_ascii=False) + ";\n")
        f.write("window.BYTENOVA_SHIPS = " + json.dumps(ships, ensure_ascii=False) + ";\n")


def copy_assets():
    os.makedirs(os.path.join(DOCS, "assets", "js"), exist_ok=True)
    shutil.copy2(os.path.join(SITE_SRC, "style.css"), os.path.join(DOCS, "assets", "site.css"))
    shutil.copy2(os.path.join(SITE_SRC, "app.js"), os.path.join(DOCS, "assets", "js", "app.js"))
    shutil.copy2(os.path.join(SITE_SRC, "ships.js"), os.path.join(DOCS, "assets", "js", "ships.js"))
    open(os.path.join(DOCS, ".nojekyll"), "w").close()


# ---------------------------------------------------------------- project docs
def read_doc(name):
    with open(os.path.join(ROOT, "Documentation", name), encoding="utf-8") as f:
        return f.read()


def md_inline(s):
    """Small inline Markdown renderer: `code`, **bold**, ~~strike~~ and http links. Everything else is escaped."""
    s = str(s).replace("✅", "✓").replace("🟡", "~").replace("⬜", "·")
    stash = []

    def keep(fragment):
        stash.append(fragment)
        return "\x00%d\x00" % (len(stash) - 1)

    s = re.sub(r"`([^`]+)`", lambda m: keep("<code>" + html.escape(m.group(1)) + "</code>"), s)
    s = html.escape(s, quote=True)
    s = re.sub(r"\*\*(.+?)\*\*", r"<strong>\1</strong>", s)
    s = re.sub(r"~~(.+?)~~", r"<s>\1</s>", s)

    def link(m):
        label, url = m.group(1), m.group(2).replace("&amp;", "&")
        if url.startswith(("http://", "https://")):
            return '<a href="%s" target="_blank" rel="noopener">%s</a>' % (html.escape(url, quote=True), label)
        return label

    s = re.sub(r"\[([^\]]+)\]\(([^)]+)\)", link, s)
    return re.sub(r"\x00(\d+)\x00", lambda m: stash[int(m.group(1))], s)


MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"]


def pretty_date(s):
    return re.sub(r"(\d{4})-(\d{2})-(\d{2})",
                  lambda m: f"{int(m.group(3))} {MONTHS[int(m.group(2)) - 1]} {m.group(1)}", str(s))


STATUS_LABEL = {"done": "Complete", "active": "In progress", "next": "Not started", "ongoing": "Ongoing"}


def parse_roadmap():
    """Parse Documentation/DEVELOPMENT_ROADMAP.md into phases, milestones and deliverables."""
    phases, cross = [], None
    current = None
    for raw in read_doc("DEVELOPMENT_ROADMAP.md").splitlines():
        if not raw.strip() or raw.startswith("# "):
            continue
        if raw.startswith("## "):
            heading = raw[3:].strip()
            status = "done" if "✅" in heading else "active" if "🟡" in heading else "next" if "⬜" in heading else "ongoing"
            clean = re.sub(r"^[^A-Za-z0-9]+", "", heading).strip()
            m = re.match(r"Phase\s+(\d+):\s*(.+)$", clean)
            if m:
                current = dict(num=int(m.group(1)), title=m.group(2).strip(), status=status, intro="",
                               items=[], deliverable="", mode="intro")
                phases.append(current)
                cross = None
            else:
                cross = dict(title=clean, status="ongoing", notes=[])
                current = None
            continue
        line = raw.strip()
        if cross is not None:
            if line.startswith("- "):
                cross["notes"].append(md_inline(line[2:].strip()))
            elif cross["notes"]:
                cross["notes"][-1] += " " + md_inline(line)
            continue
        if current is None:
            continue
        if line.startswith("**Deliverable:**"):
            current["deliverable"] = md_inline(line[len("**Deliverable:**"):].strip())
            current["mode"] = "deliverable"
            continue
        m = re.match(r"(Done|Started)\s*\(([^)]+)\)(?:\s*,\s*([^:]+))?:\s*(.*)", line)
        if m:
            note = (m.group(3) or "").strip()
            current["items"].append(dict(label=m.group(1), note=note, date=pretty_date(m.group(2)),
                                         text=md_inline(m.group(4).strip())))
            current["mode"] = "items"
            continue
        if current["mode"] == "items" and current["items"]:
            current["items"][-1]["text"] += " " + md_inline(line)
        elif current["mode"] == "deliverable":
            current["deliverable"] += " " + md_inline(line)
        else:
            current["intro"] = (current["intro"] + " " + md_inline(line)).strip()
    counts = {key: sum(1 for p in phases if p["status"] == key) for key in ("done", "active", "next")}
    return dict(phases=phases, cross=cross, milestones=sum(len(p["items"]) for p in phases), counts=counts)


def _doc_section(text, name):
    m = re.search(r"^## " + re.escape(name) + r"[^\n]*\n(.*?)(?=^## |\Z)", text, flags=re.M | re.S)
    return m.group(1) if m else ""


def _md_list(section):
    items, current = [], None
    for raw in section.splitlines():
        line = raw.strip()
        if not line:
            continue
        m = re.match(r"^(?:[-*]|\d+\.)\s+(.*)$", line)
        if m:
            if current is not None:
                items.append(current)
            current = m.group(1)
        elif current is not None:
            current += " " + line
    if current is not None:
        items.append(current)
    return [md_inline(x) for x in items]


def parse_status():
    """Parse Documentation/SYSTEM_STATUS.md: totals, verified systems, open checks and limits."""
    text = read_doc("SYSTEM_STATUS.md")
    totals = dict(unit=0, sections=0, smoke=0, multicrew=0, briefing=0, date="")
    m = re.search(r"Totals:\s*(\d+)\s+unit checks across\s+(\d+)\s+sections,\s*(\d+)\s+smoke checks,\s*(\d+)\s+multi-crew checks,\s*(\d+)\s+briefing checks(?:\s*\(([^)]+)\))?", text)
    if m:
        totals.update(unit=int(m.group(1)), sections=int(m.group(2)), smoke=int(m.group(3)),
                      multicrew=int(m.group(4)), briefing=int(m.group(5)), date=pretty_date(m.group(6) or ""))
    works = []
    for raw in _doc_section(text, "Works (verified)").splitlines():
        line = raw.strip()
        if not line.startswith("|"):
            continue
        cells = [c.strip() for c in line.strip("|").split("|")]
        if len(cells) < 2 or not cells[0] or set(cells[0]) <= set("-: ") or cells[0].lower() == "system":
            continue
        works.append((md_inline(cells[0]), md_inline(" | ".join(cells[1:]))))
    return dict(totals=totals, works=works,
                not_verified=_md_list(_doc_section(text, "Not verified")),
                limitations=_md_list(_doc_section(text, "Known limitations")),
                next_steps=_md_list(_doc_section(text, "Next (after review)")))


def readme_features():
    """The 'What you can do today' table from README.md: [(label, description HTML), ...]."""
    with open(os.path.join(ROOT, "README.md"), encoding="utf-8") as f:
        readme = f.read()
    m = re.search(r"^## What you can do today\s*$(.*?)(?=^## )", readme, flags=re.M | re.S)
    out = []
    for line in (m.group(1) if m else "").splitlines():
        if not line.startswith("| **"):
            continue
        cells = [c.strip() for c in line.strip().strip("|").split("|")]
        if len(cells) >= 2:
            out.append((cells[0].strip("* ").strip(), md_inline(cells[1])))
    return out


DOC_CARDS = [
    ("Game design", "GAME_DESIGN_DOCUMENT.md", "Vision, design pillars, walkable ships, combat and the living universe.", "github"),
    ("Architecture", "PROJECT_ARCHITECTURE.md", "Engine-free simulation, gameplay layers, folders, scene flow and networking.", "github"),
    ("System status", "SYSTEM_STATUS.md", "What is verified today, what is not verified yet, and the known limits.", "project.html#status"),
    ("Technical decisions", "TECHNICAL_DECISIONS.md", "The decision log with trade-offs, from the flight model to the trailer pipeline.", "github"),
    ("Roadmap", "DEVELOPMENT_ROADMAP.md", "Phases 1 to 11, logged milestones and the deliverable of each phase.", "roadmap.html"),
    ("Ship manufacturers", "SHIP_MANUFACTURERS.md", "The nine yards and the rules for adding a new brand and its ships.", "github"),
]


FEATURE_ICONS = {
    "Fly": '<path d="M21 3 3 10.5l7 2.5 2.5 7L21 3Z"/><path d="M10 13 21 3"/>',
    "Fight": '<circle cx="12" cy="12" r="7"/><path d="M12 2v5M12 17v5M2 12h5M17 12h5"/>',
    "Live aboard": '<path d="M3 11 12 4l9 7"/><path d="M5 10v9h14v-9"/><path d="M10 19v-5h4v5"/>',
    "Survive a hit": '<path d="M12 3 4.5 6v5.5c0 4.4 3.1 7.8 7.5 9.5 4.4-1.7 7.5-5.1 7.5-9.5V6L12 3Z"/><path d="M12 8v8M8 12h8"/>',
    "Board and salvage": '<path d="M4 7.5 12 3l8 4.5v9L12 21l-8-4.5v-9Z"/><path d="M4 7.5 12 12l8-4.5M12 12v9"/>',
    "Trade and mine": '<path d="M12 3 6 9l6 12 6-12-6-6Z"/><path d="M6 9h12M12 3v18"/>',
    "Build": '<rect x="3" y="3" width="8" height="8"/><rect x="13" y="3" width="8" height="8"/><rect x="3" y="13" width="8" height="8"/><path d="M13 17h8M17 13v8"/>',
    "Walk the stations": '<circle cx="12" cy="12" r="3"/><ellipse cx="12" cy="12" rx="9" ry="4.5"/><path d="M12 3v3M12 18v3"/>',
    "Bring crew": '<circle cx="9" cy="8" r="3"/><path d="M3 20c0-3.3 2.7-6 6-6s6 2.7 6 6"/><path d="M16 5.5a3 3 0 0 1 0 5.8M17 14c2.3.8 4 2.9 4 6"/>',
    "Command": '<circle cx="12" cy="12" r="2"/><path d="M7.8 7.8a6 6 0 0 0 0 8.4M16.2 7.8a6 6 0 0 1 0 8.4M4.9 4.9a10 10 0 0 0 0 14.2M19.1 4.9a10 10 0 0 1 0 14.2"/>',
}


# ---------------------------------------------------------------- page shell
FONTS = ('<link rel="preconnect" href="https://fonts.googleapis.com">\n'
         '<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>\n'
         '<link href="https://fonts.googleapis.com/css2?family=Chakra+Petch:wght@500;600;700&family=Barlow:wght@400;500;600&family=IBM+Plex+Mono:wght@400;500&display=swap" rel="stylesheet">')

BRAND_MARK = ('<svg class="brand-mark" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="10.5" fill="none" stroke="#ff6a2b" stroke-width="1.8"/>'
              '<path d="M12 4.5 13.7 10.3 19.5 12 13.7 13.7 12 19.5 10.3 13.7 4.5 12 10.3 10.3Z" fill="#f6f1e7"/></svg>')


def header(active):
    def item(href, label, key, ext=False):
        cur = ' aria-current="page"' if key == active else ""
        cls = ' class="ext"' if ext else ""
        tgt = ' target="_blank" rel="noopener"' if ext else ""
        return f'<li><a href="{href}"{cls}{cur}{tgt}>{label}</a></li>'
    return f'''<header class="site-head" data-header>
  <div class="wrap">
    <a class="brand" href="index.html" aria-label="ByteNOVA home">{BRAND_MARK}<span>ByteNOVA</span></a>
    <button type="button" class="nav-toggle" aria-expanded="false" aria-controls="siteNav" aria-label="Open menu" data-nav-toggle>
      <span class="nav-toggle-label">Menu</span>
      <span class="nav-toggle-bars" aria-hidden="true"><i></i><i></i></span>
    </button>
    <nav id="siteNav" aria-label="Main">
      <ul class="nav-links">
        {item("index.html#trailer", "Trailer", "trailer")}
        {item("index.html#cockpit", "Inside", "cockpit")}
        {item("index.html#screens", "Screens", "screens")}
        {item("ships.html", "Ships", "ships")}
        {item("roadmap.html", "Roadmap", "roadmap")}
        {item("project.html", "Project", "project")}
        {item("index.html#build", "Build", "build")}
        {item(GITHUB, "GitHub", "github", ext=True)}
      </ul>
    </nav>
  </div>
</header>'''


FOOTER = f'''<footer class="site-foot">
  <div class="wrap">
    <div class="foot-top">
      <div class="foot-brand">
        <a class="brand" href="index.html" aria-label="ByteNOVA home">{BRAND_MARK}<span>ByteNOVA</span></a>
        <p>A hard sci-fi space simulation by DevStarByte. Built in the open with Godot 4.8 and .NET 10 for Linux and Windows.</p>
      </div>
      <nav class="foot-links" aria-label="Footer">
        <a href="ships.html">Shipyard list</a>
        <a href="roadmap.html">Roadmap</a>
        <a href="project.html">Project</a>
        <a href="index.html#trailer">Trailer</a>
        <a href="index.html#build">Build</a>
        <a href="{GITHUB}" target="_blank" rel="noopener">GitHub</a>
      </nav>
    </div>
    <div class="foot-meta">
      <span>ByteNOVA at Veyra Highport, Halden system</span>
      <span>In development for Linux and Windows</span>
    </div>
  </div>
  <div class="foot-word" aria-hidden="true">ByteNOVA</div>
</footer>'''


def page(title, desc, body, active, scripts=""):
    return f'''<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{e(title)}</title>
<meta name="description" content="{e(desc)}">
<meta name="theme-color" content="#03070f">
<meta property="og:title" content="{e(title)}">
<meta property="og:description" content="{e(desc)}">
<meta property="og:image" content="assets/video/poster.jpg">
<link rel="icon" href="assets/img/favicon.png" type="image/png">
<link rel="apple-touch-icon" href="assets/img/icon.png">
{FONTS}
<link rel="stylesheet" href="assets/site.css">
</head>
<body class="page-{active}">
{header(active)}
{body}
{FOOTER}
{scripts}
</body>
</html>
'''


# ---------------------------------------------------------------- home page
def build_index(ships, features, stills, roadmap, today, status, stats):
    featured = ["kestrel_mk1", "petrel_gs1", "averline_solenne", "thel_orru"]
    by_id = {s["id"]: s for s in ships}
    yard_logos = "".join(
        f'<img src="assets/img/logos/{slug}.png" alt="{e(y["name"])}" title="{e(y["name"])}" loading="lazy">'
        for slug, y in YARDS.items())
    tiles = "\n".join(
        f'<figure class="tile {f["css"]}"><img src="{e(f["src"])}" alt="{e(f["caption"])}" loading="lazy" width="1280" height="720"><figcaption>{e(f["caption"])}</figcaption></figure>'
        for f in features)
    shots = "\n".join(
        f'<figure class="shot{" wide" if s["wide"] else ""}"><img src="{e(s["src"])}" alt="{e(s["caption"])}" loading="lazy" width="1280" height="720"><figcaption>{e(s["caption"])}</figcaption></figure>'
        for s in stills)
    by_key = {s.get("key"): s for s in stills}
    hero_order = ["kestrel", "highport", "petrel", "hangar", "concourse"]
    hero_pick = [by_key[k] for k in hero_order if k in by_key] or stills
    hero_slides = "\n".join(
        f'      <img class="hero-slide{" on" if i == 0 else ""}" src="{e(s["src"])}" alt="" width="1280" height="720" decoding="async"'
        + (' fetchpriority="high"' if i == 0 else ' loading="lazy"') + '>'
        for i, s in enumerate(hero_pick))
    feat_cards = []
    for sid in featured:
        s = by_id.get(sid)
        if not s:
            continue
        y = YARDS[s["yard"]]
        third = f'Price<b>{n(s["price"])} cr</b>' if s.get("price") else f'Integrity<b>{n(s["integrity"])}</b>'
        badge_cls = "badge pirate" if s["yard"] == "redwake" else ("badge alien" if s["yard"] == "thel" else "badge")
        feat_cards.append(
            f'<a class="ship-card" href="ships.html#ship={e(s["id"])}">'
            f'<span class="thumb"><img src="{e(s["image"])}" alt="{e(s["name"])}" loading="lazy" width="1024" height="576"><span class="{badge_cls}">{e(s["classLabel"])}</span></span>'
            f'<span class="body"><span class="yard"><img src="{e(y["logo"])}" alt="" width="20" height="20">{e(s["yardName"])}</span>'
            f'<h3>{e(s["name"])}</h3>'
            f'<span class="mini-stats"><span>Length<b>{n(s["lengthM"], 1)} m</b></span><span>Mass<b>{n(s["massKg"] / 1000, 1)} t</b></span><span>{third}</span></span>'
            f'<span class="foot"><span class="more">Specs +</span></span>'
            f'</span></a>')

    # trailer player: YouTube embed when the id is known, else a local preview file (dev only), else a quiet note
    yt = YT_ID
    local_mp4 = os.path.exists(os.path.join(DOCS, "assets", "video", "trailer.mp4"))
    if yt or local_mp4:
        play_btn = ('<button type="button" class="btn btn-solid" data-open-trailer><svg class="ico" viewBox="0 0 12 12" aria-hidden="true">'
                    '<path d="M2 1.2v9.6L11 6z" fill="currentColor"/></svg>Play the trailer</button>')
        hero_note = "84 seconds, full HD (1920 × 1080), cut from real in-game footage"
        if yt:
            modal = f'''<dialog class="video-dialog" id="trailerDialog" aria-label="ByteNOVA trailer on YouTube">
  <div class="vd-frame"><iframe id="trailerFrame" data-src="https://www.youtube-nocookie.com/embed/{e(yt)}?autoplay=1&amp;rel=0&amp;modestbranding=1" title="ByteNOVA trailer" allow="accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share" allowfullscreen></iframe></div>
  <div class="vd-bar">
    <span>ByteNOVA trailer, 84 seconds, full HD on YouTube with sound</span>
    <span class="vd-actions"><a class="yt-link" href="https://youtu.be/{e(yt)}" target="_blank" rel="noopener">Open on YouTube</a><button type="button" class="close-x">Close</button></span>
  </div>
</dialog>'''
            reel = '''<button type="button" class="hero-reel" data-open-trailer aria-label="Play the ByteNOVA trailer">
    <img src="assets/video/poster.jpg" alt="" width="1600" height="900" loading="eager">
    <span class="reel-tag" aria-hidden="true"><i></i>Trailer feed</span>
    <span class="reel-play" aria-hidden="true"><svg viewBox="0 0 12 12"><path d="M2.2 1.2v9.6L11 6z" fill="currentColor"/></svg></span>
    <span class="reel-meta"><span class="reel-title">Watch the trailer</span><span class="reel-sub">1:24, Full HD, sound on</span></span>
  </button>'''
            yt_link = f'<a href="https://youtu.be/{e(yt)}" target="_blank" rel="noopener">Trailer on YouTube</a>'
        else:
            modal = '''<dialog class="video-dialog" id="trailerDialog" aria-label="ByteNOVA trailer">
  <video id="trailerVideo" controls playsinline preload="metadata" poster="assets/video/poster.jpg">
    <source src="assets/video/trailer.mp4" type="video/mp4">
  </video>
  <div class="vd-bar">
    <span>ByteNOVA trailer, 84 seconds, full HD with sound</span>
    <button type="button" class="close-x">Close</button>
  </div>
</dialog>'''
            reel = '''<button type="button" class="hero-reel" data-open-trailer aria-label="Play the ByteNOVA trailer">
    <img src="assets/video/poster.jpg" alt="" width="1600" height="900" loading="eager">
    <span class="reel-tag" aria-hidden="true"><i></i>Trailer feed</span>
    <span class="reel-play" aria-hidden="true"><svg viewBox="0 0 12 12"><path d="M2.2 1.2v9.6L11 6z" fill="currentColor"/></svg></span>
    <span class="reel-meta"><span class="reel-title">Watch the trailer</span><span class="reel-sub">1:24, Full HD, sound on</span></span>
  </button>'''
            yt_link = ""
    else:
        play_btn = '<span class="btn btn-solid btn-soon" aria-disabled="true">Trailer on YouTube soon</span>'
        hero_note = "84 seconds, full HD (1920 × 1080), cut from real in-game footage"
        modal = ""
        reel = ""
        yt_link = ""

    cap_cards = "\n".join(
        f'<article class="cap-card"><span class="cap-icon" aria-hidden="true"><svg viewBox="0 0 24 24">{FEATURE_ICONS.get(label, FEATURE_ICONS["Fly"])}</svg></span>'
        f'<h3>{e(label)}</h3><p>{desc}</p></article>'
        for label, desc in today)
    rc = roadmap["counts"]
    phases_total = len(roadmap["phases"])
    phase_rows = "\n".join(
        f'<li class="phase-row {p["status"]}"><span class="phase-row-num">{p["num"]:02d}</span>'
        f'<span class="phase-row-title">{e(p["title"])}</span><span class="phase-row-status">{STATUS_LABEL[p["status"]]}</span></li>'
        for p in roadmap["phases"])
    phase_segments = "".join(
        f'<i class="{p["status"]}" title="Phase {p["num"]}: {e(p["title"])} ({STATUS_LABEL[p["status"]]})"></i>'
        for p in roadmap["phases"])

    body = f'''
<span class="trailer-anchor" id="trailer" aria-hidden="true"></span>
<section class="hero" id="top">
  <div class="hero-media" aria-hidden="true">
{hero_slides}
  </div>
  <div class="wrap hero-inner">
    <div class="hero-copy">
      <p class="hero-status"><span class="signal-dot" aria-hidden="true"></span><span>In development</span><span class="sep">/</span><span>Godot 4.8 + .NET 10</span><span class="sep">/</span><span>Linux + Windows</span></p>
      <h1>You live<br>in your ship.</h1>
      <p class="hero-lede">A first-person hard sci-fi simulation: real cockpits you can walk, ships that heat up and run dry, and a living Halden system of stations, traders and pirates underneath.</p>
      <div class="hero-actions">
        {play_btn}
        <a class="btn btn-ghost" href="ships.html">Browse the {len(ships)} ships</a>
      </div>
      <p class="hero-note">{hero_note}</p>
    </div>
    {reel}
  </div>
  <div class="hero-rail" aria-label="ByteNOVA at a glance">
    <div class="wrap"><ul>
      <li><div class="val">{len(ships)} hulls</div><div class="lbl">From nine yards, all walkable</div></li>
      <li><div class="val">5 pads</div><div class="lbl">In every station hangar</div></li>
      <li><div class="val">4 crew</div><div class="lbl">Drop-in co-op over Steam</div></li>
      <li><div class="val">Newtonian</div><div class="lbl">Thrusters, gravity, heat, power</div></li>
    </ul></div>
  </div>
</section>

<section class="section manual" id="about">
  <div class="wrap manual-grid">
    <div class="manual-copy">
      <h2>No HUD. No shortcuts. What you see is what the ship knows.</h2>
      <div class="manual-text">
        <p>Every ByteNOVA ship is a real interior: a cockpit with live displays on the glass, a cabin you can walk through with 1.9 metres of headroom, an engineering bay, an airlock that actually cycles. Weight, thrust, heat and propellant all act on you, and the instruments that tell you about them sit in the world, not in a corner overlay.</p>
        <p>Around you the Halden system keeps running: Veyra Highport, the Ores mining outpost, the Kessin claim, Aurax refinery, markets and shipyards. Miners work the belt, traders run freight, pirates pick off the slow ones, and you can join any side of it.</p>
      </div>
      <div class="link-row"><a href="{GITHUB}/blob/master/README.md" target="_blank" rel="noopener">Read the README</a><a href="{GITHUB}/tree/master/Documentation" target="_blank" rel="noopener">Design documents</a></div>
    </div>
    <ul class="fact-list">
      <li><span class="k">Universe</span><span class="v">Halden system: stations with hangars, markets, traders and AI traffic. Prices move; miners, traders and pirates act on their own.</span></li>
      <li><span class="k">Ships</span><span class="v">21 hulls from nine yards, each with a generator-built scene, interior zones, airlocks and components you can physically repair.</span></li>
      <li><span class="k">Flight</span><span class="v">Attitude and translation thrusters, assist limits, heat and power budgets, shields, plasma and ballistic guns.</span></li>
      <li><span class="k">Work</span><span class="v">Mine asteroids, run cargo between ports, take freight contracts, fight raiders, salvage wrecks, claim bounties.</span></li>
      <li><span class="k">Crew</span><span class="v">Steam co-op for up to four: fly together in one system, share a hull, dock and walk the same station.</span></li>
      <li><span class="k">Bodies</span><span class="v">Gravity fields, planetary surfaces built from real terrain, EVA in vacuum, cabling fires and hull breaches to put out.</span></li>
    </ul>
  </div>
</section>

<section class="section capabilities" id="today">
  <div class="wrap">
    <div class="section-head">
      <h2>What you can do today.</h2>
      <p class="lead">The game is in development, but much of it already flies, walks and trades. These systems work in the current build, from Newtonian flight to building your own station.</p>
    </div>
    <div class="cap-grid">
{cap_cards}
    </div>
  </div>
</section>

<section class="section interior" id="cockpit">
  <div class="wrap">
    <div class="section-head">
      <h2>Walk inside any ship.</h2>
      <p class="lead">Cabins, cockpits, holds and treatment bays are built by each yard in its own style. The Longmere is a saloon with a view. The Nym is grown, not welded. The Comfrey was drawn around its treatment bay.</p>
    </div>
    <div class="cockpit-grid">
{tiles}
    </div>
  </div>
</section>

<section class="section screens-section" id="screens">
  <div class="wrap">
    <div class="section-head">
      <h2>Stations, the belt and the people in it.</h2>
      <p class="lead">Every frame below is a real game frame, captured for the trailer. Stations are assembled from hangars, concourses and cantinas, and each one sits in the belt where its ore or its trade is.</p>
    </div>
    <div class="screens">
{shots}
    </div>
  </div>
</section>

<section class="section catalogue" id="ships">
  <div class="wrap">
    <div class="section-head">
      <h2>Nine yards, {len(ships)} hulls.</h2>
      <p class="lead">Working ships from Halden, heavy frames from Tarnholt, tourers from Averline, guns from Isenmark, bargains from Ruddock, hospital and lab craft from Celandine, speed from Skerrow, prize hulls from Redwake and living ships from Thel. Open any card for the full specification.</p>
    </div>
    <div class="yard-strip"><span class="count">{len(ships)} hulls from 9 yards</span><div class="yard-logos">{yard_logos}</div></div>
    <div class="card-grid">
{chr(10).join(feat_cards)}
    </div>
    <div class="link-row"><a href="ships.html">Open the full shipyard list</a></div>
  </div>
</section>

<section class="section progress" id="progress">
  <div class="wrap">
    <div class="section-head">
      <h2>Where the build stands.</h2>
      <p class="lead">ByteNOVA is built in phases, and each phase ends with a working, launchable game. {rc["done"]} of {phases_total} phases are complete, {rc["active"]} are in progress and {rc["next"]} are still ahead. {roadmap["milestones"]} milestones are logged so far.</p>
    </div>
    <div class="progress-grid">
      <ol class="phase-list">
{phase_rows}
      </ol>
      <aside class="progress-board">
        <div class="progress-figure"><span class="big">{rc["done"]}<small>/{phases_total}</small></span><span class="cap">phases complete</span></div>
        <div class="progress-track" role="img" aria-label="{rc["done"]} of {phases_total} phases complete, {rc["active"]} in progress, {rc["next"]} not started">{phase_segments}</div>
        <ul class="progress-legend">
          <li class="done"><i></i>Complete <b>{rc["done"]}</b></li>
          <li class="active"><i></i>In progress <b>{rc["active"]}</b></li>
          <li class="next"><i></i>Not started <b>{rc["next"]}</b></li>
        </ul>
        <p class="progress-note">Every phase is defined in the public roadmap, with its deliverable and completed work. The project page shows what is verified today and where to find every design document.</p>
        <div class="progress-actions"><a class="btn btn-solid" href="roadmap.html">Open the roadmap</a><a class="link-plain" href="project.html">Project status and docs</a></div>
      </aside>
    </div>
  </div>
</section>

<section class="section build" id="build">
  <div class="wrap build-grid">
    <div class="build-copy">
      <h2>Built in the open, rebuilt in public.</h2>
      <p>ByteNOVA lives on GitHub: the game, the ship data, the trailer pipeline and this website. These pages are generated from the same JSON files the game loads, so a new ship appears here as soon as it is added to the yard.</p>
      <div class="link-row">
        {yt_link}
        <a href="{GITHUB}" target="_blank" rel="noopener">Source on GitHub</a>
        <a href="{GITHUB}/tree/master/Documentation" target="_blank" rel="noopener">Technical decisions</a>
        <a href="roadmap.html">Roadmap</a>
        <a href="project.html">Project status</a>
      </div>
    </div>
    <div class="terminal">
      <div class="terminal-bar"><span class="term-dots" aria-hidden="true"><i></i><i></i><i></i></span><span class="term-title">~/ByteNOVA</span><span class="term-tag">bash</span></div>
      <pre class="codeblock"><span class="c"># get the project</span>
<span class="p">$</span> git clone {GITHUB}.git
<span class="p">$</span> cd ByteNOVA

<span class="c"># run the game</span>
<span class="p">$</span> godot-mono --path .

<span class="c"># rebuild the trailer and this site</span>
<span class="p">$</span> Tools/make_trailer.sh
<span class="p">$</span> python3 Tools/build_site.py</pre>
    </div>
  </div>
</section>

{modal}
'''
    return page(
        "ByteNOVA — hard sci-fi space simulation",
        "Live in your ship. A first-person hard sci-fi space simulation with 21 walkable ships, stations, mining, trade, piracy and Steam co-op. Watch the trailer.",
        body, "trailer", '<script src="assets/js/app.js" defer></script>')


# ---------------------------------------------------------------- ships page
def build_ships(ships):
    body = f'''
<section class="page-head">
  <div class="wrap">
    <nav class="crumbs" aria-label="Breadcrumb"><a href="index.html">ByteNOVA</a><span aria-hidden="true">/</span><span>Shipyard list</span></nav>
    <div class="page-head-grid">
      <h1>{len(ships)} hulls.<br>Nine yards.</h1>
      <div class="page-head-side">
        <p class="lede">Every ship in the game, with the figures the game itself uses: hull size, dry mass, integrity, reactor, drive, shield, weapons, cargo and shipyard price at Veyra Highport. Pick a yard to read how it builds, or open any hull for the full file and more views.</p>
      </div>
    </div>
  </div>
</section>

<section class="catalogue-page" aria-label="Shipyard list">
  <div class="manifest-shell">
    <div class="wrap">
      <div class="manifest-bar">
        <div class="chips" id="yardChips" role="group" aria-label="Filter by shipyard"></div>
        <div class="manifest-tools">
          <div class="field"><label for="shipSearch">Search</label><input id="shipSearch" type="search" placeholder="Name, yard or class" autocomplete="off"></div>
          <div class="field"><label for="shipSort">Sort</label>
            <select id="shipSort">
              <option value="yard">Yard</option>
              <option value="price-desc">Price, high first</option>
              <option value="length">Length, longest first</option>
              <option value="mass">Mass, heaviest first</option>
              <option value="name">Name</option>
            </select>
          </div>
        </div>
      </div>
    </div>
  </div>
  <div class="wrap">
    <div class="yard-banner" id="yardBanner" aria-live="polite"></div>
    <div class="result-count" id="resultCount" aria-live="polite"></div>
    <div class="card-grid" id="shipGrid"></div>
    <div class="empty-state" id="emptyState" hidden><strong>No hull matches that.</strong>Try another yard or clear the search.</div>
  </div>
</section>

<dialog class="ship-dialog" id="shipDialog" aria-label="Ship specification">
  <button type="button" class="dlg-close" aria-label="Close specification">×</button>
  <div class="dlg-scroll"><div id="shipDialogBody"></div></div>
</dialog>
'''
    return page(
        "Ships — ByteNOVA shipyard list",
        "All 21 ByteNOVA ships from nine yards: Kestrel, Petrel, Longmere, Solenne, Barbican, Ravelin, Tinker, Dray, Bollard, Comfrey, Eyebright, Squall, Courant, Mako, Lamprey, Barracuda, Nym, Vesh, Orru, Drover and Auger, with full specs.",
        body, "ships", '<script src="assets/js/ships-data.js"></script>\n<script src="assets/js/ships.js"></script>\n<script src="assets/js/app.js" defer></script>')


def stat_strip(items, cols=None):
    cells = "".join(
        f'<div{" class=" + chr(34) + cls + chr(34) if cls else ""}><b>{e(value)}</b><span>{e(label)}</span></div>'
        for value, label, cls in items)
    return f'<div class="stat-strip{" cols-" + str(cols) if cols else ""}">{cells}</div>'


# ---------------------------------------------------------------- roadmap page
def build_roadmap(roadmap, stats):
    rc = roadmap["counts"]
    cards = []
    for p in roadmap["phases"]:
        label = STATUS_LABEL[p["status"]]
        intro = f'<p class="phase-intro">{p["intro"]}</p>' if p["intro"] else ""
        deliverable = (f'<p class="deliverable"><span class="deliverable-label">Deliverable</span>{p["deliverable"]}</p>'
                       if p["deliverable"] else "")
        details = ""
        if p["items"]:
            rows = []
            for it in p["items"]:
                tag = it["label"] + ((" / " + e(it["note"])) if it["note"] else "")
                rows.append(f'<li class="{it["label"].lower()}"><span class="milestone-tag">{e(tag)}<em>{e(it["date"])}</em></span>'
                            f'<p>{it["text"]}</p></li>')
            details = ('<details class="phase-done"><summary><span>Milestones logged</span>'
                       f'<span class="phase-done-count">{len(p["items"])}</span></summary>'
                       f'<ol class="milestones">{"".join(rows)}</ol></details>')
        cards.append(f'''<article class="phase-card is-{p["status"]}" id="phase-{p["num"]:02d}">
  <div class="phase-rail">
    <span class="phase-num">{p["num"]:02d}</span>
    <span class="phase-state"><i></i>{label}</span>
  </div>
  <div class="phase-main">
    <h2><span class="phase-kicker">Phase {p["num"]}</span>{e(p["title"])}</h2>
    {intro}
    {deliverable}
    {details}
  </div>
</article>''')
    cross_html = ""
    cross = roadmap.get("cross")
    if cross:
        notes = "".join(f"<li>{n}</li>" for n in cross["notes"])
        cross_html = f'''<article class="phase-card is-ongoing cross-card" id="cross-cutting">
  <div class="phase-rail">
    <span class="phase-num">++</span>
    <span class="phase-state"><i></i>Ongoing</span>
  </div>
  <div class="phase-main">
    <h2><span class="phase-kicker">Across every phase</span>{e(cross["title"])}</h2>
    <ul class="cross-list">{notes}</ul>
  </div>
</article>'''
    strip = stat_strip([
        (len(roadmap["phases"]), "phases", ""),
        (rc["done"], "complete", "is-done"),
        (rc["active"], "in progress", "is-active"),
        (rc["next"], "not started", ""),
        (roadmap["milestones"], "milestones logged", ""),
    ])
    body = f'''
<section class="page-head page-head-roadmap">
  <div class="wrap">
    <nav class="crumbs" aria-label="Breadcrumb"><a href="index.html">ByteNOVA</a><span aria-hidden="true">/</span><span>Roadmap</span></nav>
    <div class="page-head-grid">
      <h1>From cockpit<br>to empire.</h1>
      <div class="page-head-side">
        <p class="lede">ByteNOVA is built in phases. Each phase ends with a working, launchable game. This page is generated from the public roadmap in the repository, so it shows exactly what is complete, what is in progress and what comes next.</p>
      </div>
    </div>
  </div>
</section>

<section class="roadmap-page">
  <div class="wrap">
    {strip}
    <div class="roadmap-list">
{chr(10).join(cards)}
{cross_html}
    </div>
    <p class="roadmap-foot">Each milestone points to a technical decision in <a href="{GITHUB}/tree/master/Documentation" target="_blank" rel="noopener">Documentation</a>. This page is rebuilt with the site from <code>Documentation/DEVELOPMENT_ROADMAP.md</code>.</p>
  </div>
</section>
'''
    return page(
        "Roadmap — ByteNOVA",
        "The ByteNOVA development roadmap: phases 1 to 11, completed milestones, deliverables and what comes next.",
        body, "roadmap", '<script src="assets/js/app.js" defer></script>')


# ---------------------------------------------------------------- project page
def build_project(ships, roadmap, status, stats, today):
    doc_cards = []
    for i, (kind, filename, desc, link) in enumerate(DOC_CARDS, 1):
        if link == "github":
            href = f"{GITHUB}/blob/master/Documentation/{filename}"
            attrs = ' target="_blank" rel="noopener"'
            action = "Open on GitHub"
        else:
            href, attrs = link, ""
            action = "Open roadmap" if "roadmap" in link else "Read the status"
        doc_cards.append(
            f'<a class="doc-card" href="{href}"{attrs}><span class="doc-num">Document {i:02d}</span>'
            f'<h3>{e(kind)}</h3><p>{e(desc)}</p><span class="doc-open">{action}</span></a>')
    works_html = "".join(f'<li><strong>{a}</strong><span>{b}</span></li>' for a, b in status["works"])
    next_html = "".join(f"<li>{x}</li>" for x in status["next_steps"])
    nv_html = "".join(f"<li>{x}</li>" for x in status["not_verified"])
    lim_html = "".join(f"<li>{x}</li>" for x in status["limitations"])
    t = status["totals"]
    strip = stat_strip([
        (stats["unit"], "unit checks", "is-done"),
        (stats["smoke"], "smoke checks", "is-done"),
        (stats["tds"], "technical decisions", ""),
        (stats["phases"], "roadmap phases", "is-active"),
        (len(ships), "ships", ""),
        (stats["docs"], "core documents", ""),
    ], cols=6)
    body = f'''
<section class="page-head page-head-project">
  <div class="wrap">
    <nav class="crumbs" aria-label="Breadcrumb"><a href="index.html">ByteNOVA</a><span aria-hidden="true">/</span><span>Project</span></nav>
    <div class="page-head-grid">
      <h1>Built in<br>the open.</h1>
      <div class="page-head-side">
        <p class="lede">ByteNOVA is a public project: the game, the simulation tests, the ship data, the trailer pipeline and this website all live in one repository. This page gathers the documents, the verified systems and the commands you need to run it.</p>
      </div>
    </div>
  </div>
</section>

<section class="project-page">
  <div class="wrap">
    {strip}

    <section class="project-section" id="docs">
      <div class="section-head">
        <h2>Read the documents.</h2>
        <p class="lead">Six living documents describe the game, the code, the decisions and the plan. Each one is kept next to the source it describes.</p>
      </div>
      <div class="doc-grid">
{chr(10).join(doc_cards)}
      </div>
    </section>

    <section class="project-section" id="status">
      <div class="section-head">
        <h2>What is verified today.</h2>
        <p class="lead">Status snapshot from {e(t["date"])}. The current suite reports {t["unit"]} unit checks across {t["sections"]} sections, {t["smoke"]} smoke checks, {t["multicrew"]} multi-crew checks and {t["briefing"]} briefing checks. The notes below list what is still open.</p>
      </div>
      <div class="status-grid">
        <article class="status-card works-card">
          <h3>Verified systems <span class="count">{len(status["works"])}</span></h3>
          <ul class="works-list">{works_html}</ul>
          <p class="works-hint">Scroll inside the list to see all {len(status["works"])} entries.</p>
        </article>
        <div class="status-side">
          <article class="status-card"><h3>Next after review</h3><ol>{next_html}</ol></article>
          <article class="status-card"><h3>Not verified yet</h3><ul>{nv_html}</ul></article>
          <article class="status-card"><h3>Known limitations</h3><ul>{lim_html}</ul></article>
        </div>
      </div>
    </section>

    <section class="project-section" id="run">
      <div class="build-grid">
        <div class="build-copy">
          <h2>Run it and test it.</h2>
          <p>ByteNOVA runs on Godot 4.8 Mono and .NET 10 for Linux and Windows. The simulation layer builds without the engine, so most of the game can be tested headlessly. Release scripts export both desktop builds into <code>build/</code>.</p>
          <div class="link-row">
            <a href="roadmap.html">Roadmap</a>
            <a href="{GITHUB}/blob/master/README.md" target="_blank" rel="noopener">README</a>
            <a href="{GITHUB}" target="_blank" rel="noopener">Source on GitHub</a>
          </div>
        </div>
        <div class="terminal">
          <div class="terminal-bar"><span class="term-dots" aria-hidden="true"><i></i><i></i><i></i></span><span class="term-title">~/ByteNOVA</span><span class="term-tag">bash</span></div>
          <pre class="codeblock"><span class="c"># get the project</span>
<span class="p">$</span> git clone {GITHUB}.git
<span class="p">$</span> cd ByteNOVA

<span class="c"># import once and build the assembly</span>
<span class="p">$</span> godot-mono --path . --import
<span class="p">$</span> dotnet build ByteNOVA.csproj

<span class="c"># play</span>
<span class="p">$</span> godot-mono --path .

<span class="c"># run the simulation tests and the in-engine smoke test</span>
<span class="p">$</span> dotnet run --project Tests/ByteNOVA.Tests
<span class="p">$</span> godot-mono --headless --path . -- --smoke-test

<span class="c"># export Linux and Windows release builds</span>
<span class="p">$</span> ./Tools/build_release.sh</pre>
        </div>
      </div>
    </section>
  </div>
</section>
'''
    return page(
        "Project — ByteNOVA status and documents",
        "ByteNOVA project page: design documents, architecture, verified systems, known limits, roadmap and build commands.",
        body, "project", '<script src="assets/js/app.js" defer></script>')


def main():
    os.makedirs(DOCS, exist_ok=True)
    ships, _comps = build_data()
    save_images = "--no-images" not in sys.argv
    if save_images:
        features, stills = prepare_images(ships)
    else:
        features, stills = [], []
    if "--stills-only" in sys.argv:
        print("stills and images rebuilt")
        return
    copy_assets()
    write_data_js(ships)
    roadmap = parse_roadmap()
    status = parse_status()
    today = readme_features()
    stats = dict(phases=len(roadmap["phases"]), unit=status["totals"]["unit"], smoke=status["totals"]["smoke"],
                 tds=len(re.findall(r"^### TD-", read_doc("TECHNICAL_DECISIONS.md"), flags=re.M)), docs=len(DOC_CARDS))
    pages = {
        "index.html": build_index(ships, features, stills, roadmap, today, status, stats),
        "ships.html": build_ships(ships),
        "roadmap.html": build_roadmap(roadmap, stats),
        "project.html": build_project(ships, roadmap, status, stats, today),
    }
    for filename, content in pages.items():
        with open(os.path.join(DOCS, filename), "w", encoding="utf-8") as f:
            f.write(content)
    total = sum(os.path.getsize(os.path.join(dp, fn)) for dp, _, fns in os.walk(DOCS) for fn in fns)
    print(f"site built: {len(pages)} pages, {len(ships)} ships, {len(features)} feature tiles, {len(stills)} stills, "
          f"{roadmap['milestones']} roadmap milestones, docs/ {total / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
