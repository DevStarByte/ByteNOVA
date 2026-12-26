extends SceneTree
# Look at a ship or station without playing: renders fixed views of one scene (scripts stripped) to PNG, in seconds.
# godot-mono --path . --disable-vsync --script Tools/preview.gd -- res://Scenes/Ships/Kestrel.tscn OUTDIR CAMS.json --no-discord
# CAMS.json: {"front": [[eye x, y, z], [look-at x, y, z]], ...} in the scene's own frame, metres.
func _initialize() -> void:
	_run()
func _strip(n: Node) -> void:
	n.set_script(null)
	for c in n.get_children(): _strip(c)
func _run() -> void:
	var a := OS.get_cmdline_user_args()
	var name: String = a[0].get_file().get_basename()
	var vp := SubViewport.new()
	vp.size = Vector2i(1600, 900)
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
	var s: Node = load(a[0]).instantiate()
	_strip(s)
	vp.add_child(s)
	var cam := Camera3D.new()
	cam.fov = 70
	cam.far = 5000
	vp.add_child(cam)
	cam.make_current()
	var cams: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(a[2]))
	for k in cams:
		var v: Array = cams[k]
		cam.look_at_from_position(Vector3(v[0][0], v[0][1], v[0][2]), Vector3(v[1][0], v[1][1], v[1][2]))
		for i in 25: await process_frame
		vp.get_texture().get_image().save_png("%s/%s_%s.png" % [a[1], name, k])
	print("%s draws=%d prims=%d" % [name, RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TOTAL_DRAW_CALLS_IN_FRAME), RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TOTAL_PRIMITIVES_IN_FRAME)])
	quit()
