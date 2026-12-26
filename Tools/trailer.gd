extends SceneTree
# Renders the raw shots for the ByteNOVA trailer as PNG frames (scripts stripped, like Tools/preview.gd).
# Frames go to OUTDIR/shot_<name>_<index>.png; Tools/build_trailer.py then adds titles, sound and encodes the MP4.
#
# Run (needs a GPU display, e.g. DISPLAY=:0):
#   godot-mono --path . --disable-vsync --script Tools/trailer.gd -- OUTDIR [W H FPS]
#   godot-mono --path . --disable-vsync --script Tools/trailer.gd -- OUTDIR W H FPS stills [shot]
#   godot-mono --path . --disable-vsync --script Tools/trailer.gd -- OUTDIR W H FPS shot=<name>
#
# Shots: highport, ores, kessin, aurax, driftgate, kestrel, petrel, thel, hangar, space.

const SHOTS := [
	["highport", 7.0], ["highport2", 4.5], ["ores", 5.0], ["kessin", 5.0], ["aurax", 5.0],
	["kestrel", 2.4], ["petrel", 2.4], ["thel", 2.8], ["hangar", 6.0], ["space", 6.0],
]

var vp: SubViewport
var cam: Camera3D
var outdir := "/tmp/trailer_frames"
var W := 1920
var H := 1080
var FPS := 30
var stills := false
var only := ""

func _initialize() -> void:
	var a := OS.get_cmdline_user_args()
	if a.size() > 0: outdir = a[0]
	if a.size() > 1: W = int(a[1])
	if a.size() > 2: H = int(a[2])
	if a.size() > 3: FPS = int(a[3])
	if a.size() > 4:
		if a[4] == "stills": stills = true
		elif a[4].begins_with("shot="): only = a[4].substr(5)
	if a.size() > 5 and a[5].begins_with("shot="): only = a[5].substr(5)
	DirAccess.make_dir_recursive_absolute(outdir)
	_run()

func _strip(n: Node) -> void:
	n.set_script(null)
	for c in n.get_children(): _strip(c)

func _xform_aabb(box: AABB, t: Transform3D) -> AABB:
	var lo := Vector3(INF, INF, INF)
	var hi := Vector3(-INF, -INF, -INF)
	for i in 8:
		var p: Vector3 = box.position + Vector3(
			box.size.x if (i & 1) else 0.0,
			box.size.y if (i & 2) else 0.0,
			box.size.z if (i & 4) else 0.0)
		p = t * p
		lo = lo.min(p); hi = hi.max(p)
	return AABB(lo, hi - lo)

func scene_aabb(node: Node) -> AABB:
	# simple recursive gather over mesh nodes in node's own frame
	var out := AABB()
	var first := true
	var stack: Array = [[node, Transform3D.IDENTITY]]
	while stack.size() > 0:
		var item: Array = stack.pop_back()
		var n: Node = item[0]
		var xf: Transform3D = item[1]
		if n is Node3D and n != node:
			xf = xf * n.transform
		var box := AABB()
		var has := false
		if n is MeshInstance3D:
			box = _xform_aabb(n.get_aabb(), xf); has = true
		elif n is MultiMeshInstance3D:
			box = _xform_aabb(n.get_aabb(), xf); has = true
		if has:
			if first: out = box; first = false
			else: out = out.merge(box)
		if n != node:
			for c in n.get_children(): stack.append([c, xf])
	return out

func _ease(t: float) -> float:
	t = clampf(t, 0.0, 1.0)
	return t * t * (3.0 - 2.0 * t)

func _mix(a: Vector3, b: Vector3, t: float) -> Vector3:
	return a.lerp(b, t)

func _orbit(center: Vector3, radius: float, deg: float, elev: float, dist: float) -> Vector3:
	var ar := deg_to_rad(deg)
	var er := deg_to_rad(elev)
	return center + Vector3(cos(ar) * cos(er), sin(er), sin(ar) * cos(er)) * radius * dist

func _load_scene(path: String) -> Node3D:
	var n: Node3D = load(path).instantiate()
	_strip(n)
	return n

func _add_light(energy: float, color: Color, dir: Vector3) -> DirectionalLight3D:
	var l := DirectionalLight3D.new()
	l.light_energy = energy
	l.light_color = color
	l.shadow_enabled = false
	l.look_at_from_position(dir * 100.0, Vector3.ZERO, Vector3.UP)
	return l

# ---- shots: each returns {"root": Node3D, "dur": float, "frame": Callable(t01) -> [pos, look, fov]}
func _shot_station(path: String, cfg: Dictionary) -> Dictionary:
	var root := Node3D.new()
	var st := _load_scene(path)
	root.add_child(st)
	vp.add_child(root)
	var center: Vector3 = cfg.get("center", Vector3.ZERO)
	var radius: float = cfg.get("radius", 70.0)
	var look_off: Vector3 = cfg.get("look", Vector3(0, 0, 0))
	var a0: float = cfg.get("a0", 120.0)
	var a1: float = cfg.get("a1", 150.0)
	var e0: float = cfg.get("e0", 12.0)
	var e1: float = cfg.get("e1", 18.0)
	var d0: float = cfg.get("d0", 0.85)
	var d1: float = cfg.get("d1", 0.70)
	var fov: float = cfg.get("fov", 40.0)
	var frame := func(t: float) -> Array:
		var k := _ease(t)
		var pos := _orbit(center, radius, lerpf(a0, a1, k), lerpf(e0, e1, k), lerpf(d0, d1, k))
		return [pos, center + look_off, fov]
	return {"root": root, "dur": cfg.get("dur", 5.0), "frame": frame}

func _make_shot(name: String, dur: float) -> Dictionary:
	match name:
		"highport":
			return _shot_station("res://Scenes/Stations/Highport.tscn", {
				"dur": dur, "center": Vector3(-14, 5, -48), "radius": 78.0,
				"a0": 158.0, "a1": 122.0, "e0": 8.0, "e1": 17.0, "d0": 1.05, "d1": 0.88, "fov": 38.0,
				"look": Vector3(-4, -4, -12)})
		"highport2":
			return _shot_station("res://Scenes/Stations/Highport.tscn", {
				"dur": dur, "center": Vector3(-14, 5, -48), "radius": 78.0,
				"a0": 214.0, "a1": 182.0, "e0": 16.0, "e1": 10.0, "d0": 1.02, "d1": 0.9, "fov": 38.0,
				"look": Vector3(-4, 0, -8)})
		"ores":
			return _shot_station("res://Scenes/Stations/OresOutpost.tscn", {
				"dur": dur, "center": Vector3(-12, 5, -46), "radius": 100.0,
				"a0": 62.0, "a1": 36.0, "e0": 12.0, "e1": 18.0, "d0": 1.12, "d1": 0.96, "fov": 40.0,
				"look": Vector3(0, -2, -14)})
		"kessin":
			return _shot_station("res://Scenes/Stations/KessinClaim.tscn", {
				"dur": dur, "center": Vector3(0, 5, -45), "radius": 80.0,
				"a0": 196.0, "a1": 228.0, "e0": 14.0, "e1": 9.0, "d0": 1.02, "d1": 0.86, "fov": 40.0,
				"look": Vector3(-16, 0, 0)})
		"aurax":
			return _shot_station("res://Scenes/Stations/AuraxRefinery.tscn", {
				"dur": dur, "center": Vector3(-12, 5, -46), "radius": 100.0,
				"a0": 72.0, "a1": 42.0, "e0": 10.0, "e1": 18.0, "d0": 1.22, "d1": 1.02, "fov": 40.0,
				"look": Vector3(0, -2, -14)})
		"kestrel":
			return _shot_ship("res://Scenes/Ships/Kestrel.tscn", dur, {
				"center": Vector3(0, 1.2, 0), "radius": 9.0,
				"a0": 145.0, "a1": 95.0, "e0": 8.0, "e1": 20.0, "d0": 2.95, "d1": 2.4, "fov": 36.0})
		"petrel":
			return _shot_ship("res://Scenes/Ships/Petrel.tscn", dur, {
				"center": Vector3(0, 2.0, 0), "radius": 19.0,
				"a0": 25.0, "a1": 65.0, "e0": 12.0, "e1": 5.0, "d0": 1.9, "d1": 1.55, "fov": 36.0})
		"thel":
			return _shot_thel(dur)
		"hangar":
			return _shot_hangar(dur)
		"space":
			return _shot_space(dur)
	return {}

func _shot_ship(path: String, dur: float, cfg: Dictionary) -> Dictionary:
	var root := Node3D.new()
	var s := _load_scene(path)
	root.add_child(s)
	vp.add_child(root)
	var center: Vector3 = cfg.get("center", Vector3.ZERO)
	var radius: float = cfg.get("radius", 10.0)
	var a0: float = cfg.get("a0", 120.0)
	var a1: float = cfg.get("a1", 150.0)
	var e0: float = cfg.get("e0", 12.0)
	var e1: float = cfg.get("e1", 18.0)
	var d0: float = cfg.get("d0", 2.0)
	var d1: float = cfg.get("d1", 1.7)
	var fov: float = cfg.get("fov", 36.0)
	var fill := _add_light(cfg.get("fill", 0.95), Color(0.78, 0.86, 1.0), _orbit(Vector3.ZERO, 1.0, (a0 + a1) * 0.5, maxf(25.0, (e0 + e1) * 0.5 + 12.0), 1.0))
	root.add_child(fill)
	var frame := func(t: float) -> Array:
		var k := _ease(t)
		var pos := _orbit(center, radius, lerpf(a0, a1, k), lerpf(e0, e1, k), lerpf(d0, d1, k))
		return [pos, center, fov]
	return {"root": root, "dur": dur, "frame": frame}

func _shot_thel(dur: float) -> Dictionary:
	var root := Node3D.new()
	var a := _load_scene("res://Scenes/Ships/Orru.tscn")
	var b := _load_scene("res://Scenes/Ships/Vesh.tscn")
	var c := _load_scene("res://Scenes/Ships/Nym.tscn")
	root.add_child(a); root.add_child(b); root.add_child(c)
	# V-formation: the Orru leads, the Nym and Vesh flank it
	b.position = Vector3(-30, 4, 14); b.rotation = Vector3(0, deg_to_rad(14), 0)
	c.position = Vector3(26, -4, 8); c.rotation = Vector3(0, deg_to_rad(-12), 0)
	vp.add_child(root)
	var center := Vector3(0, 0.5, 6)
	var radius := 27.0
	var fill := _add_light(1.25, Color(0.78, 0.86, 1.0), _orbit(Vector3.ZERO, 1.0, 140.0, 28.0, 1.0))
	root.add_child(fill)
	var frame := func(t: float) -> Array:
		var k := _ease(t)
		var pos := _orbit(center, radius, lerpf(160.0, 120.0, k), lerpf(6.0, 14.0, k), lerpf(1.9, 1.55, k))
		return [pos, center, 34.0]
	return {"root": root, "dur": dur, "frame": frame}

func _shot_hangar(dur: float) -> Dictionary:
	var root := Node3D.new()
	var st := _load_scene("res://Scenes/Stations/Highport.tscn")
	root.add_child(st)
	var kestrel := _load_scene("res://Scenes/Ships/Kestrel.tscn")
	kestrel.position = Vector3(0, 1.66, -25); kestrel.rotation = Vector3(0, PI, 0)
	root.add_child(kestrel)
	var tinker := _load_scene("res://Scenes/Ships/Tinker.tscn")
	tinker.position = Vector3(17, 1.66, -15); tinker.rotation = Vector3(0, PI, 0)
	root.add_child(tinker)
	vp.add_child(root)
	var p0 := Vector3(8.0, 5.2, 3.5); var p1 := Vector3(-3.5, 3.4, -9.0)
	var l0 := Vector3(2, 4.0, -28); var l1 := Vector3(5, 4.5, -27)
	var frame := func(t: float) -> Array:
		var k := _ease(t)
		return [_mix(p0, p1, k), _mix(l0, l1, k), 52.0]
	return {"root": root, "dur": dur, "frame": frame}

func _shot_space(dur: float) -> Dictionary:
	# end card backdrop: slow drift through empty space with the sun low in frame (PIL adds title later)
	var root := Node3D.new()
	vp.add_child(root)
	var base := _orbit(Vector3(-10, 5, -48), 78.0, 148.0, 10.0, 1.35)
	var frame := func(t: float) -> Array:
		var k := _ease(t)
		var pos := base + Vector3(-3.0 * k, 0.8 * k, -4.0 * k)
		return [pos, Vector3(-22, 6, -60), 38.0]
	return {"root": root, "dur": dur, "frame": frame}

func _run() -> void:
	vp = SubViewport.new()
	vp.size = Vector2i(W, H)
	vp.msaa_3d = Viewport.MSAA_4X
	vp.own_world_3d = true
	vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	root.add_child(vp)
	var main: Node = load("res://Scenes/Main.tscn").instantiate()
	var we := WorldEnvironment.new()
	we.environment = main.get_node("WorldEnvironment").environment
	vp.add_child(we)
	var sun: DirectionalLight3D = main.get_node("Sun").duplicate()
	vp.add_child(sun)
	main.free()
	cam = Camera3D.new()
	cam.fov = 40.0
	cam.far = 8000.0
	vp.add_child(cam)
	cam.make_current()
	var total := 0
	for entry in SHOTS:
		var name: String = entry[0]
		var dur: float = entry[1]
		if only != "" and name != only: continue
		var shot := _make_shot(name, dur)
		if shot.is_empty(): continue
		var frame_fn: Callable = shot["frame"]
		var nframes := 1 if stills else int(round(dur * FPS))
		for f in nframes:
			var t := 0.5 if stills else (float(f) / maxf(1.0, float(nframes - 1)))
			var v: Array = frame_fn.call(t)
			cam.fov = v[2]
			cam.look_at_from_position(v[0], v[1], Vector3.UP)
			for w in (14 if stills else 2): await process_frame
			var img := vp.get_texture().get_image()
			var fname := "still_%s.png" % name if stills else "%s_%05d.png" % [name, f]
			img.save_png(outdir + "/" + fname)
			total += 1
		if stills: print("STILL ", name, " frames=", nframes)
		shot["root"].queue_free()
		for w in 3: await process_frame
	print("TRAILER_FRAMES ", total)
	quit()
