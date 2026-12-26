extends SceneTree
# Checks Skerrow's split board on a live ship: a steady 40 m/s² start must give each mark's time; a jump must void the run.
# godot-mono --headless --path . --script Tools/skerrow_board_check.gd -- res://Scenes/Ships/Squall.tscn --no-discord
# With a window and a PNG path as second argument it also photographs the live cockpit.
var ok := true
func _check(good: bool, what: String) -> void:
	print("PASS  " if good else "FAIL  ", what)
	ok = ok and good
func _initialize() -> void: _run()
func _start(ship: RigidBody3D, accel: float) -> void:
	ship.linear_velocity = Vector3.ZERO
	for i in 5: await physics_frame
	var v := 0.0
	while v < 260.0:
		v += accel / Engine.physics_ticks_per_second
		ship.linear_velocity = Vector3(0, 0, -v)
		await physics_frame
	await physics_frame
func _run() -> void:
	var a := OS.get_cmdline_user_args()
	var ship: RigidBody3D = load(a[0]).instantiate()
	root.add_child(ship)
	ship.set("FlightAssist", false)
	for i in 10: await physics_frame
	var board: Node = ship.get_node("SplitBoard")
	await _start(ship, 40.0)
	for i in 3:
		var want: float = ([50.0, 150.0, 250.0][i] - 1.0) / 40.0
		_check(absf(board.call("Split", i) - want) < 0.03, "mark %d after %.3f s, expected %.3f" % [i, board.call("Split", i), want])
	await _start(ship, 30.0)
	_check(board.call("Split", 2) > 8.0 and board.call("Best", 2) < 6.5, "a slower run keeps the best (%.2f, best %.2f)" % [board.call("Split", 2), board.call("Best", 2)])
	ship.linear_velocity = Vector3.ZERO
	for i in 5: await physics_frame
	ship.linear_velocity = Vector3(0, 0, -200)
	for i in 5: await physics_frame
	_check(not board.get("Running"), "a jump in speed is not a run")
	if a.size() > 1 and a[1].ends_with(".png"):
		var cam := Camera3D.new()
		cam.fov = 70
		cam.near = 0.02
		ship.add_child(cam)
		cam.position = ship.get_node("PilotSeat").position + Vector3(0, 0.85, 0.1)
		cam.rotation = Vector3(-0.36, 0, 0)
		cam.make_current()
		ship.set("FlightAssist", true) # braking from here, so the g-meter shows something
		ship.linear_velocity = Vector3(0, 0, -250)
		root.size = Vector2i(1600, 900)
		for i in 70: await process_frame
		root.get_texture().get_image().save_png(a[1])
	quit(0 if ok else 1)
