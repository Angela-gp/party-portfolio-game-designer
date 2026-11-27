extends Node2D
## Starhop — мобильный one-tap прототип на Godot 4.
##
## Core loop: комета кружит по орбите -> касание экрана -> прыжок по радиусу ->
## захват орбитой следующей планеты -> планеты быстрее, меньше и начинают двигаться.
## Сессия 30–90 секунд, мгновенный рестарт.
##
## Вся графика рисуется кодом. Баланс собран в константах ниже.

# ---------------- БАЛАНС ----------------
const ORBIT_GAP := 26.0             # расстояние орбиты от поверхности планеты
const BASE_ANG_SPEED := 2.0         # скорость вращения по орбите в начале, рад/сек
const ANG_SPEED_PER_SCORE := 0.06   # прирост скорости за каждое очко
const MAX_ANG_SPEED := 4.4
const LAUNCH_SPEED := 950.0         # скорость прыжка, пикс/сек
const MAX_FLIGHT_TIME := 1.3        # если за это время не поймали — проигрыш
const CAPTURE_PAD := 14.0           # «прощение» при захвате орбитой
const PERFECT_ANGLE := 0.12         # рад: прыжок почти точно в центр = «идеально»
const GAP_MIN := 250.0              # расстояние между планетами по вертикали
const GAP_MAX := 350.0
const PLANET_R_START := 64.0        # радиус первых планет
const PLANET_R_MIN := 30.0
const PLANET_R_SHRINK := 0.9        # насколько меньше каждая следующая планета
const MOVING_FROM := 8              # с какой планеты некоторые начинают двигаться
const MOVING_CHANCE := 0.45
const STAR_CHANCE := 0.75
const STAR_PICK_RADIUS := 34.0

const PLANET_COLORS := [
	Color(0.98, 0.55, 0.36), Color(0.45, 0.82, 0.98), Color(0.98, 0.82, 0.38),
	Color(0.72, 0.55, 0.98), Color(0.45, 0.95, 0.7), Color(0.98, 0.45, 0.62),
]

enum State { READY, PLAY, OVER }

var state: State = State.READY
var rng := RandomNumberGenerator.new()
var font: Font
var demo := false
var t := 0.0
var W := 720.0
var H := 1280.0

var planets: Array = []
var stars: Array = []
var cur := 0
var angle := 0.0
var ang_speed := BASE_ANG_SPEED

var flying := false
var fly_pos := Vector2.ZERO
var fly_vel := Vector2.ZERO
var fly_time := 0.0
var perfect_pending := false

var score := 0
var star_count := 0
var best := 0
var combo := 0
var new_best := false

var cam_y := 0.0
var last_planet_y := 0.0
var trail: Array = []
var particles: Array = []
var popups: Array = []
var bg_stars: Array = []
var shake := 0.0
var over_timer := 0.0
var ready_timer := 0.0
var bot_error := 0.0


func _ready() -> void:
	font = ThemeDB.fallback_font
	demo = "--demo" in OS.get_cmdline_user_args()
	rng.seed = 3
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--seed="):
			rng.seed = int(arg.get_slice("=", 1))
	_load_best()
	_update_size()
	for i in 90:
		bg_stars.append({
			"pos": Vector2(randf() * W, randf() * 2000.0),
			"depth": randf_range(0.05, 0.35),
			"size": randf_range(0.8, 2.2),
		})
	reset_game()


func _update_size() -> void:
	var s := get_viewport_rect().size
	W = s.x
	H = s.y


func reset_game() -> void:
	state = State.READY
	planets.clear()
	stars.clear()
	trail.clear()
	popups.clear()
	score = 0
	star_count = 0
	combo = 0
	new_best = false
	flying = false
	cur = 0
	ready_timer = 0.0
	last_planet_y = H * 0.72
	planets.append(_make_planet(W * 0.5, last_planet_y, PLANET_R_START, 0))
	_ensure_planets()
	angle = -PI * 0.5
	ang_speed = BASE_ANG_SPEED
	cam_y = _cam_target()


# ---------------- ГЕНЕРАЦИЯ ----------------
func _make_planet(x: float, y: float, r: float, index: int) -> Dictionary:
	var moving := index >= MOVING_FROM and rng.randf() < MOVING_CHANCE
	return {
		"base_x": x,
		"y": y,
		"r": r,
		"dir": 1.0 if rng.randf() < 0.5 else -1.0,
		"col": PLANET_COLORS[index % PLANET_COLORS.size()],
		"amp": rng.randf_range(70.0, 150.0) if moving else 0.0,
		"mspeed": rng.randf_range(0.8, 1.5),
		"phase": rng.randf() * TAU,
	}


func _ensure_planets() -> void:
	while last_planet_y > cam_y - H * 0.6:
		var index := planets.size()
		var prev: Dictionary = planets[index - 1]
		var prev_x: float = prev["base_x"]
		var y := last_planet_y - rng.randf_range(GAP_MIN, GAP_MAX)
		var r := maxf(PLANET_R_MIN, PLANET_R_START * pow(PLANET_R_SHRINK, index))
		var x := clampf(prev_x + rng.randf_range(-260.0, 260.0), 120.0, W - 120.0)
		planets.append(_make_planet(x, y, r, index))
		if rng.randf() < STAR_CHANCE:
			var mid := Vector2((prev_x + x) * 0.5, (last_planet_y + y) * 0.5)
			stars.append({"pos": mid + Vector2(rng.randf_range(-40.0, 40.0), 0.0), "taken": false})
		last_planet_y = y


func planet_pos(i: int) -> Vector2:
	var p: Dictionary = planets[i]
	var amp: float = p["amp"]
	var x: float = p["base_x"]
	if amp > 0.0:
		x = clampf(x + sin(t * float(p["mspeed"]) + float(p["phase"])) * amp, 70.0, W - 70.0)
	return Vector2(x, float(p["y"]))


func orbit_radius(i: int) -> float:
	return float(planets[i]["r"]) + ORBIT_GAP


func player_pos() -> Vector2:
	if flying:
		return fly_pos
	return planet_pos(cur) + Vector2(cos(angle), sin(angle)) * orbit_radius(cur)


func _cam_target() -> float:
	return float(planets[cur]["y"]) - H * 0.68


# ---------------- ВВОД ----------------
func _unhandled_input(event: InputEvent) -> void:
	var touch := event as InputEventScreenTouch
	if touch != null and touch.pressed:
		_tap()
		return
	var k := event as InputEventKey
	if k != null and k.pressed and not k.echo:
		if k.physical_keycode == KEY_SPACE:
			_tap()
		elif k.physical_keycode == KEY_TAB:
			demo = not demo


func _tap() -> void:
	match state:
		State.READY:
			state = State.PLAY
			_launch()
		State.PLAY:
			if not flying:
				_launch()
		State.OVER:
			if over_timer > 0.6:
				reset_game()


func _launch() -> void:
	var center := planet_pos(cur)
	var from := player_pos()
	var dir := (from - center).normalized()
	var to_next := (planet_pos(cur + 1) - from).normalized()
	perfect_pending = absf(dir.angle_to(to_next)) < PERFECT_ANGLE
	flying = true
	fly_pos = from
	fly_vel = dir * LAUNCH_SPEED
	fly_time = 0.0
	for i in 10:
		_spawn_particle(from, Color(1, 1, 1), 0.5)


# ---------------- ЦИКЛ ----------------
func _process(delta: float) -> void:
	t += delta
	_update_size()
	shake = maxf(shake - delta * 3.0, 0.0)
	_update_particles(delta)

	match state:
		State.READY:
			angle += ang_speed * delta * float(planets[cur]["dir"])
			ready_timer += delta
			if demo and ready_timer > 1.2:
				_demo_think()
		State.PLAY:
			if flying:
				_update_flight(delta)
			else:
				angle += ang_speed * delta * float(planets[cur]["dir"])
				if demo:
					_demo_think()
		State.OVER:
			over_timer += delta
			if demo and over_timer > 3.0:
				if OS.has_feature("movie"):
					get_tree().quit()
				else:
					reset_game()

	trail.append(player_pos())
	if trail.size() > 18:
		trail.pop_front()

	cam_y = lerpf(cam_y, _cam_target(), minf(1.0, delta * 3.0))
	_ensure_planets()
	queue_redraw()


func _update_flight(delta: float) -> void:
	fly_pos += fly_vel * delta
	fly_time += delta
	if randf() < 0.6:
		_spawn_particle(fly_pos, Color(0.7, 0.85, 1.0), 0.15)

	for s in stars:
		if not s["taken"] and fly_pos.distance_to(s["pos"]) < STAR_PICK_RADIUS:
			s["taken"] = true
			star_count += 1
			_popup(s["pos"], "+★", Color(1.0, 0.85, 0.35))
			for i in 12:
				_spawn_particle(s["pos"], Color(1.0, 0.85, 0.35), 0.6)

	for i in range(cur + 1, planets.size()):
		var c := planet_pos(i)
		if fly_pos.distance_to(c) < orbit_radius(i) + CAPTURE_PAD:
			_capture(i)
			return

	var screen_y := fly_pos.y - cam_y
	if fly_time > MAX_FLIGHT_TIME or fly_pos.x < -40.0 or fly_pos.x > W + 40.0 or screen_y < -60.0 or screen_y > H + 60.0:
		_game_over()


func _capture(i: int) -> void:
	var c := planet_pos(i)
	var gained := i - cur
	if perfect_pending and gained == 1:
		combo += 1
		gained += mini(combo, 5)
		_popup(c + Vector2(0, -orbit_radius(i) - 30.0), "ИДЕАЛЬНО ×%d" % combo, Color(0.6, 1.0, 0.8))
	else:
		combo = 0
		if gained > 1:
			_popup(c + Vector2(0, -orbit_radius(i) - 30.0), "ЧЕРЕЗ ПЛАНЕТУ!", Color(1.0, 0.7, 0.5))
	score += gained
	cur = i
	flying = false
	angle = (fly_pos - c).angle()
	ang_speed = minf(MAX_ANG_SPEED, BASE_ANG_SPEED + score * ANG_SPEED_PER_SCORE)
	shake = 0.25
	var col: Color = planets[i]["col"]
	for k in 18:
		_spawn_particle(fly_pos, col, 0.7)
	bot_error = rng.randf_range(-1.0, 1.0) * 0.05 * (1.0 + score * 0.05)
	print("[t=%.1f] очки %d, звёзды %d, комбо %d" % [t, score, star_count, combo])


func _game_over() -> void:
	state = State.OVER
	over_timer = 0.0
	flying = false
	shake = 0.8
	for i in 30:
		_spawn_particle(fly_pos, Color(1.0, 0.5, 0.4), 1.0)
	if score > best:
		best = score
		new_best = true
		_save_best()
	print("[t=%.1f] КОНЕЦ: очки %d, рекорд %d" % [t, score, best])


# ---------------- ДЕМО-БОТ ----------------
## Бот для записи ролика: прыгает, когда направление на следующую планету
## совпадает с радиусом. Ошибается тем сильнее, чем выше сложность,
## и не предсказывает движение планет, поэтому рано или поздно промахивается.
func _demo_think() -> void:
	var center := planet_pos(cur)
	var from := player_pos()
	var dir := (from - center).normalized()
	var to_next := (planet_pos(cur + 1) - from).normalized()
	if absf(dir.angle_to(to_next) - bot_error) < 0.06:
		_tap()


# ---------------- ЭФФЕКТЫ ----------------
func _spawn_particle(p: Vector2, col: Color, power: float) -> void:
	var ang := randf() * TAU
	var spd := randf_range(60.0, 320.0) * power
	particles.append({
		"pos": p, "vel": Vector2(cos(ang), sin(ang)) * spd,
		"life": 0.0, "max": randf_range(0.35, 0.8), "col": col, "size": randf_range(2.0, 4.0),
	})


func _update_particles(delta: float) -> void:
	var alive: Array = []
	for prt in particles:
		prt["life"] = float(prt["life"]) + delta
		if float(prt["life"]) < float(prt["max"]):
			var v: Vector2 = prt["vel"]
			var p: Vector2 = prt["pos"]
			prt["pos"] = p + v * delta
			prt["vel"] = v * 0.9
			alive.append(prt)
	particles = alive
	var alive_pop: Array = []
	for pp in popups:
		pp["life"] = float(pp["life"]) + delta
		if float(pp["life"]) < 1.1:
			alive_pop.append(pp)
	popups = alive_pop


func _popup(p: Vector2, text: String, col: Color) -> void:
	popups.append({"pos": p, "text": text, "col": col, "life": 0.0})


# ---------------- РЕКОРД ----------------
func _load_best() -> void:
	if FileAccess.file_exists("user://best.save"):
		var f := FileAccess.open("user://best.save", FileAccess.READ)
		if f != null:
			best = f.get_32()


func _save_best() -> void:
	var f := FileAccess.open("user://best.save", FileAccess.WRITE)
	if f != null:
		f.store_32(best)


# ---------------- ОТРИСОВКА ----------------
func _star_shape(c: Vector2, r: float, rot: float) -> PackedVector2Array:
	var pts := PackedVector2Array()
	for i in 10:
		var rr := r if i % 2 == 0 else r * 0.45
		var a := rot + i * TAU / 10.0 - PI / 2.0
		pts.append(c + Vector2(cos(a), sin(a)) * rr)
	return pts


func _draw() -> void:
	# Фон: цвет неба меняется с высотой
	var height_k := clampf(float(score) / 40.0, 0.0, 1.0)
	var sky := Color(0.04, 0.05, 0.12).lerp(Color(0.13, 0.04, 0.17), height_k)
	draw_rect(Rect2(Vector2(-50, -50), Vector2(W + 100, H + 100)), sky)
	for s in bg_stars:
		var p: Vector2 = s["pos"]
		var depth: float = s["depth"]
		var y := fposmod(p.y - cam_y * depth, H)
		var tw := 0.5 + 0.5 * sin(t * 2.0 + p.x)
		draw_circle(Vector2(p.x, y), float(s["size"]), Color(1, 1, 1, 0.25 + 0.35 * tw))

	var off := Vector2(randf_range(-1.0, 1.0), randf_range(-1.0, 1.0)) * shake * 10.0
	draw_set_transform(off + Vector2(0, -cam_y))

	# Планеты
	for i in planets.size():
		var c := planet_pos(i)
		if c.y - cam_y < -150.0 or c.y - cam_y > H + 150.0:
			continue
		var r: float = planets[i]["r"]
		var col: Color = planets[i]["col"]
		var is_next := i == cur + 1 and state != State.OVER
		var ring_a := 0.35 if is_next else 0.12
		if is_next:
			var pulse := 1.0 + 0.06 * sin(t * 5.0)
			draw_arc(c, orbit_radius(i) * pulse, 0.0, TAU, 64, Color(1, 1, 1, 0.25), 2.0)
		draw_arc(c, orbit_radius(i), 0.0, TAU, 64, Color(1, 1, 1, ring_a), 1.5)
		draw_circle(c, r + 10.0, Color(col.r, col.g, col.b, 0.12))
		draw_circle(c, r, col)
		draw_circle(c + Vector2(r * 0.25, r * 0.25), r * 0.75, col.darkened(0.25))
		draw_circle(c + Vector2(-r * 0.35, -r * 0.35), r * 0.22, col.lightened(0.35))
		# Направление вращения: точка бегает по орбите
		var d: float = planets[i]["dir"]
		var marker_a := t * 2.0 * d
		draw_circle(c + Vector2(cos(marker_a), sin(marker_a)) * orbit_radius(i), 3.0, Color(1, 1, 1, ring_a + 0.1))
		if float(planets[i]["amp"]) > 0.0:
			draw_line(c + Vector2(-r - 6.0, 0), c + Vector2(-r - 18.0, 0), Color(1, 1, 1, 0.4), 2.0)
			draw_line(c + Vector2(r + 6.0, 0), c + Vector2(r + 18.0, 0), Color(1, 1, 1, 0.4), 2.0)

	# Звёзды
	for s in stars:
		if s["taken"]:
			continue
		var sp: Vector2 = s["pos"]
		draw_circle(sp, 20.0, Color(1.0, 0.85, 0.35, 0.12))
		draw_colored_polygon(_star_shape(sp, 13.0, t * 1.5), Color(1.0, 0.85, 0.35))

	# Линия прицела: куда полетит комета
	if state != State.OVER and not flying:
		var center := planet_pos(cur)
		var pp := player_pos()
		var dir := (pp - center).normalized()
		for k in 6:
			var a0 := pp + dir * (22.0 + k * 18.0)
			draw_circle(a0, 2.5 - k * 0.3, Color(1, 1, 1, 0.5 - k * 0.07))

	# След и комета
	for k in trail.size():
		var tp: Vector2 = trail[k]
		var kk := float(k) / float(trail.size())
		draw_circle(tp, 9.0 * kk, Color(0.6, 0.85, 1.0, 0.35 * kk))
	if state != State.OVER:
		var pp2 := player_pos()
		draw_circle(pp2, 20.0, Color(0.7, 0.9, 1.0, 0.18))
		draw_circle(pp2, 11.0, Color(0.92, 0.97, 1.0))
		draw_circle(pp2, 5.0, Color(1, 1, 1))

	for prt in particles:
		var col2: Color = prt["col"]
		col2.a = 1.0 - float(prt["life"]) / float(prt["max"])
		draw_circle(prt["pos"], float(prt["size"]), col2)

	for pp3 in popups:
		var life: float = pp3["life"]
		var pos3: Vector2 = pp3["pos"]
		var col3: Color = pp3["col"]
		col3.a = clampf(1.1 - life, 0.0, 1.0)
		draw_string(font, pos3 + Vector2(-200, -life * 60.0), String(pp3["text"]), HORIZONTAL_ALIGNMENT_CENTER, 400, 30, col3)

	draw_set_transform(Vector2.ZERO)
	_draw_hud()


func _draw_hud() -> void:
	var top := 70.0
	if state != State.READY:
		draw_string(font, Vector2(0, top + 50.0), str(score), HORIZONTAL_ALIGNMENT_CENTER, W, 88, Color(1, 1, 1, 0.95))
	draw_string(font, Vector2(28, top), "РЕКОРД %d" % best, HORIZONTAL_ALIGNMENT_LEFT, -1, 24, Color(1, 1, 1, 0.55))
	draw_colored_polygon(_star_shape(Vector2(W - 120.0, top - 9.0), 13.0, 0.0), Color(1.0, 0.85, 0.35))
	draw_string(font, Vector2(W - 100.0, top), str(star_count), HORIZONTAL_ALIGNMENT_LEFT, -1, 28, Color(1, 1, 1, 0.9))
	if combo >= 2 and state == State.PLAY:
		draw_string(font, Vector2(0, top + 100.0), "КОМБО ×%d" % combo, HORIZONTAL_ALIGNMENT_CENTER, W, 26, Color(0.6, 1.0, 0.8, 0.9))
	if demo:
		draw_string(font, Vector2(W - 100.0, top + 34.0), "ДЕМО", HORIZONTAL_ALIGNMENT_LEFT, -1, 18, Color(1, 1, 1, 0.4))

	if state == State.READY:
		draw_string(font, Vector2(0, H * 0.3), "STARHOP", HORIZONTAL_ALIGNMENT_CENTER, W, 96, Color(1, 1, 1))
		draw_string(font, Vector2(0, H * 0.3 + 60.0), "Прыгай с орбиты на орбиту", HORIZONTAL_ALIGNMENT_CENTER, W, 30, Color(1, 1, 1, 0.7))
		var a := 0.5 + 0.5 * sin(t * 4.0)
		draw_string(font, Vector2(0, H * 0.88), "Коснись экрана, чтобы прыгнуть", HORIZONTAL_ALIGNMENT_CENTER, W, 30, Color(1, 1, 1, 0.4 + 0.5 * a))

	if state == State.OVER:
		var k := clampf(over_timer / 0.4, 0.0, 1.0)
		draw_rect(Rect2(Vector2.ZERO, Vector2(W, H)), Color(0.02, 0.02, 0.06, 0.65 * k))
		var y0 := H * 0.38
		draw_string(font, Vector2(0, y0), "Орбита потеряна", HORIZONTAL_ALIGNMENT_CENTER, W, 48, Color(1.0, 0.6, 0.5, k))
		draw_string(font, Vector2(0, y0 + 130.0), str(score), HORIZONTAL_ALIGNMENT_CENTER, W, 120, Color(1, 1, 1, k))
		var best_text := "НОВЫЙ РЕКОРД!" if new_best else "Рекорд: %d" % best
		draw_string(font, Vector2(0, y0 + 200.0), best_text, HORIZONTAL_ALIGNMENT_CENTER, W, 34, Color(1.0, 0.85, 0.35, k))
		draw_string(font, Vector2(0, y0 + 250.0), "Звёзды: %d" % star_count, HORIZONTAL_ALIGNMENT_CENTER, W, 28, Color(1, 1, 1, 0.7 * k))
		if over_timer > 0.6:
			draw_string(font, Vector2(0, H * 0.88), "Коснись, чтобы начать заново", HORIZONTAL_ALIGNMENT_CENTER, W, 30, Color(1, 1, 1, 0.7))
