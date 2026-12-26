extends SceneTree
# Checks the Tarnholt moving parts against real ship state: bin gauges, cutter jaws, crusher. About 15 s. Exit code 0 = pass.
# godot-mono --headless --path . --script Tools/tarnholt_check.gd -- --no-discord       (windowed, with an output folder first: also takes pictures)
var failures := 0
var vp: SubViewport
var cam: Camera3D
var out := ""
func _initialize() -> void: _run()
func _check(ok: bool, what: String) -> void:
	print("PASS  " if ok else "FAIL  ", what)
	if not ok: failures += 1
func _wait(s: float) -> void: await create_timer(s).timeout
func _look(name: String, eye: Vector3, at: Vector3) -> void:
	cam.look_at_from_position(eye, at)
	if out == "": return
	for i in 8: await process_frame
	vp.get_texture().get_image().save_png("%s/check_%s.png" % [out, name])
func _run() -> void:
	var a := OS.get_cmdline_user_args()
	if a.size() > 0 and not a[0].begins_with("--"): out = a[0]
	vp = SubViewport.new(); vp.size = Vector2i(1600, 900); vp.msaa_3d = Viewport.MSAA_4X; vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	var world := Node3D.new(); root.add_child(world); current_scene = world; world.add_child(vp)
	var main: Node = load("res://Scenes/Main.tscn").instantiate()
	var we := WorldEnvironment.new(); we.environment = main.get_node("WorldEnvironment").environment; vp.add_child(we)
	vp.add_child(main.get_node("Sun").duplicate()); main.free()
	cam = Camera3D.new(); cam.fov = 70; vp.add_child(cam); cam.make_current()
	var probe: Node = load("res://Gameplay/Ships/Brands/Tarnholt/TarnholtProbe.cs").new(); root.add_child(probe)
	for scene in ["Drover", "Auger"]:
		var s: Node3D = load("res://Scenes/Ships/%s.tscn" % scene).instantiate(); vp.add_child(s)
		var lamps: int = s.get_node("BinGauges").Level.size()
		cam.position = Vector3(8, 2, 3)
		await _wait(1.0)
		_check(probe.Lit(s) == 0, "%s: empty hold, no lamp lit" % scene)
		probe.Set(s, false, false, 0.7); await _wait(1.0)
		_check(absi(probe.Lit(s) - roundi(lamps * 0.7)) <= 4, "%s: hold 70 %% full, %d of %d lamps lit" % [scene, probe.Lit(s), lamps])
		await _look(scene + "_bins", Vector3(9, 2.6, 3.5), Vector3(3, 1.6, 3) if scene == "Auger" else Vector3(3, 0.8, 1))
		if scene == "Auger":
			await _look("closed", Vector3(2.6, 1.1, -14.6), Vector3(0, 0, -12.4))
			_check(probe.Jaw(s) > 0.3 and probe.Rolls(s) == 0.0, "Auger: Flight mode, jaws closed, crusher still")
			probe.Set(s, true, false, 0.7); await _wait(1.8)
			_check(probe.Jaw(s) < 0.01 and probe.Rolls(s) == 0.0, "Auger: Mining mode, jaws open, crusher still")
			await _look("open", Vector3(2.6, 1.1, -14.6), Vector3(0, 0, -12.4))
			probe.Set(s, true, true, 1.0)
			var most := 0.0
			for i in 30: await _wait(0.1); most = maxf(most, probe.Jaw(s))
			_check(most > 0.1 and probe.Rolls(s) > 1.5, "Auger: cutting, jaws bite (%.2f rad) and the crusher turns (%.1f rad/s)" % [most, probe.Rolls(s)])
			await _look("crusher", Vector3(0, 2.45, 0.55), Vector3(0, 0.5, 2.9))
			probe.Set(s, false, false, 0.0); await _wait(3.0)
			_check(probe.Jaw(s) > 0.3 and probe.Rolls(s) == 0.0 and probe.Lit(s) == 0, "Auger: back to Flight, jaws closed, crusher stopped, gauges dark")
			await _look("Auger_dash", Vector3(-0.72, 2.35, -6.15), Vector3(-0.5, 1.75, -9))
		s.free()
	quit(1 if failures else 0)
