extends Node3D
## Cartoon 3D Factory (Free): a small running belt line built from the free .glb models in res://Models/.
## Press Play (F5). Every belt plays its looping "run_loop" animation; the demo moves the goods along at the same speed.
## Command line (after "--"): --shot=<png> --res=<w>x<h> --cam=px,py,pz,tx,ty,tz[,fov] --still

const BELT_SPEED := 1.0              # m/s: the belt chevrons move this fast at animation speed 1
const ITEM_Y := 0.464                # goods stand on the belt (belt surface at 0.45 m)

var res := Vector2i(1280, 720)
var world: Node3D
var cam: Camera3D
var sub: SubViewport
var _target := Vector3(0.9, 0.35, -0.6)
var _cam_off := Vector3.ZERO
var _still := false
var _shot := ""
var _frames := 0
var _t := 0.0
var _path: Array[Vector3] = []
var _lens: Array[float] = []
var _items: Array[Node3D] = []


func _ready() -> void:
	var cam_arg := ""
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--shot="): _shot = a.substr(7)
		elif a == "--still": _still = true
		elif a.begins_with("--res="): res = Vector2i(int(a.substr(6).split("x")[0]), int(a.substr(6).split("x")[1]))
		elif a.begins_with("--cam="): cam_arg = a.substr(6)
	sub = SubViewport.new()
	sub.size = res
	sub.msaa_3d = Viewport.MSAA_8X
	sub.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	add_child(sub)
	var rect := TextureRect.new()
	rect.texture = sub.get_texture()
	rect.stretch_mode = TextureRect.STRETCH_SCALE
	rect.set_anchors_preset(Control.PRESET_FULL_RECT)
	var cl := CanvasLayer.new()
	add_child(cl)
	cl.add_child(rect)
	world = Node3D.new()
	sub.add_child(world)
	_environment()
	_line()
	cam = Camera3D.new()
	world.add_child(cam)
	cam.fov = 40.0
	cam.position = Vector3(5.2, 4.6, 4.4)
	if cam_arg != "":
		var v := cam_arg.split(",")
		cam.position = Vector3(float(v[0]), float(v[1]), float(v[2]))
		_target = Vector3(float(v[3]), float(v[4]), float(v[5]))
		if v.size() > 6: cam.fov = float(v[6])
	cam.look_at(_target)
	_cam_off = cam.position - _target
	_move_goods()


func _environment() -> void:
	var env := Environment.new()
	var sky := Sky.new()
	var sm := ProceduralSkyMaterial.new()                        # a plain blue-to-cream gradient behind the line
	sm.sky_top_color = Color("6fb2ff")
	sm.sky_horizon_color = Color("fff3d6")
	sm.ground_horizon_color = sm.sky_horizon_color
	sm.ground_bottom_color = Color("6fb2ff")
	sm.sun_angle_max = 1.0
	sm.sky_curve = 0.3
	sky.sky_material = sm
	env.sky = sky
	env.background_mode = Environment.BG_SKY
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color("eef6ff")
	env.ambient_light_energy = 0.42
	env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	env.ssao_enabled = true
	env.ssao_radius = 0.5
	env.ssao_intensity = 1.2
	env.glow_enabled = true
	env.glow_intensity = 0.35
	env.glow_hdr_threshold = 1.4
	env.adjustment_enabled = true
	env.adjustment_contrast = 1.06
	env.adjustment_saturation = 1.18
	var we := WorldEnvironment.new()
	we.environment = env
	world.add_child(we)
	var sun := DirectionalLight3D.new()
	sun.light_color = Color("fff3e0")
	sun.light_energy = 0.8
	sun.rotation_degrees = Vector3(-52, 28, 0)
	sun.shadow_enabled = true
	sun.shadow_blur = 1.5
	sun.directional_shadow_max_distance = 30.0
	world.add_child(sun)


func _put(model: String, p: Vector3, yaw_deg := 0.0) -> Node3D:
	# every model: origin at the bottom centre, front facing +Z, sizes in metres
	var n: Node3D = load("res://Models/" + model + ".glb").instantiate()
	n.position = p
	n.rotation_degrees.y = yaw_deg
	world.add_child(n)
	var ap := n.find_child("AnimationPlayer", true, false) as AnimationPlayer
	if ap and ap.has_animation("run_loop"):                      # belts: start the looping belt animation
		if ap.get_animation("run_loop").loop_mode == Animation.LOOP_NONE:
			push_warning("run_loop does not loop in " + model)
		ap.play("run_loop")
	return n


func _arc(c: Vector3, r: float, a0: float, a1: float) -> void:
	for i in range(1, 9):
		var a := lerpf(a0, a1, i / 8.0)
		_path.append(c + Vector3(cos(a), 0, sin(a)) * r)


func _line() -> void:
	# floor: 6 x 6 m of 2 m tiles (4 cm thick, top at y = 0)
	for i in 3:
		for j in 3:
			_put("room/floor_tile", Vector3(-1.0 + i * 2.0, -0.04, -3.0 + j * 2.0))
	# belts on a 1 m grid, tile centres at (x, z + 0.5); goods travel towards +Z, the turns follow the travel direction
	_put("belts/conveyor_straight", Vector3(0, 0, -2.5))
	_put("belts/conveyor_straight", Vector3(0, 0, -1.5))
	_put("belts/conveyor_curve_left", Vector3(0, 0, -0.5))          # comes in at -Z, leaves at +X
	_put("belts/conveyor_straight", Vector3(1, 0, -0.5), 90.0)
	_put("belts/conveyor_curve_right", Vector3(2, 0, -0.5), 90.0)   # turned: comes in from -X, leaves at +Z
	_put("belts/conveyor_straight", Vector3(2, 0, 0.5))
	_put("belts/conveyor_end_stop", Vector3(2, 0, 1.5))
	# the path of the goods along the belt surface
	_path = [Vector3(0, ITEM_Y, -3.0), Vector3(0, ITEM_Y, -1.0)]
	_arc(Vector3(0.5, ITEM_Y, -1.0), 0.5, PI, PI / 2)
	_path.append(Vector3(1.5, ITEM_Y, -0.5))
	_arc(Vector3(1.5, ITEM_Y, 0.0), 0.5, -PI / 2, 0.0)
	_path.append(Vector3(2, ITEM_Y, 1.82))
	_lens = [0.0]
	for i in range(1, _path.size()):
		_lens.append(_lens[-1] + _path[i].distance_to(_path[i - 1]))
	var goods := ["goods/crate_wood", "goods/cardboard_box", "goods/ore_iron", "goods/ingot_iron", "goods/gear_small"]
	for k in int(ceil(_lens[-1])):                                # one item every metre
		var it: Node3D = load("res://Models/" + goods[k % goods.size()] + ".glb").instantiate()
		world.add_child(it)
		_items.append(it)
	# around the line
	_put("storage/pallet", Vector3(-1.3, 0, 0.6), 12.0)
	_put("goods/crate_wood", Vector3(-1.5, 0.11, 0.5), 20.0)
	_put("goods/cardboard_box", Vector3(-1.05, 0.11, 0.75), -8.0)
	_put("goods/ingot_iron", Vector3(-1.1, 0.11, 0.35), 40.0)
	_put("decor/safety_cone", Vector3(3.2, 0, 1.6))
	_put("decor/safety_cone", Vector3(1.0, 0, 1.4))
	_put("decor/sign_warning", Vector3(1.2, 0, -2.4), -20.0)
	_put("goods/ore_iron", Vector3(-0.8, 0, -2.6))
	_put("goods/gear_small", Vector3(3.0, 0, -1.6), 30.0)


func _move_goods() -> void:
	var total: float = _lens[-1]
	for k in _items.size():
		var s := fmod(k + _t * BELT_SPEED, float(_items.size()))
		var it := _items[k]
		it.visible = s <= total
		if not it.visible:
			continue
		var i := 1
		while i < _lens.size() - 1 and _lens[i] < s:
			i += 1
		var seg: float = _lens[i] - _lens[i - 1]
		var u: float = (s - _lens[i - 1]) / seg if seg > 0.0 else 0.0
		it.position = _path[i - 1].lerp(_path[i], u)
		var d := _path[i] - _path[i - 1]
		it.rotation.y = atan2(d.x, d.z)


func _process(delta: float) -> void:
	_t += delta
	_move_goods()
	if not _still and _shot.is_empty():
		cam.position = _target + _cam_off.rotated(Vector3.UP, sin(_t * 0.25) * 0.18)
		cam.look_at(_target)
	_frames += 1
	if not _shot.is_empty() and _frames == 30:
		sub.get_texture().get_image().save_png(_shot)
		get_tree().quit()
