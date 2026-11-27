extends Node2D
## Akihira — Зимний лес. Прототип на Godot 4.
##
## Core loop: найти осколок памяти -> услышать голос демона ->
## лес становится опаснее -> найти следующий осколок.
## Нарратив и сложность растут вместе: каждый осколок открывает реплику
## и одновременно усиливает духов, а мир постепенно окрашивается в красный.
##
## Вся графика рисуется кодом, ассеты не нужны.
## Все параметры баланса собраны в константах ниже.

# ---------------- БАЛАНС ----------------
const PLAYER_SPEED := 250.0
const PLAYER_RADIUS := 14.0
const DASH_SPEED := 720.0
const DASH_TIME := 0.18           # длительность рывка, сек (неуязвимость)
const DASH_COOLDOWN := 1.1        # перезарядка рывка, сек
const INVULN_AFTER_HIT := 1.2     # неуязвимость после удара, сек
const MAX_HUMANITY := 3           # «жизни»
const SHARDS_TO_WIN := 7          # семь, счастливое число Акихиры
const SHARD_RADIUS := 10.0
const SPIRIT_RADIUS := 13.0
const SPIRIT_BASE_SPEED := 85.0
const SPIRIT_SPEED_PER_SHARD := 14.0
const SPIRIT_SPAWN_BASE := 3.2    # сек между появлениями духов в начале
const SPIRIT_SPAWN_STEP := 0.3    # на сколько быстрее с каждым осколком
const SPIRIT_SPAWN_MIN := 1.1
const MAX_SPIRITS_BASE := 3       # +1 за каждый осколок
const TREE_COUNT := 26
const HUD_HEIGHT := 56.0

const VIEW := Vector2(1280, 720)

# Реплики голоса: открываются по одной за каждый осколок.
const VOICE_LINES := [
	"— Разве не ты сам в этом виноват?",
	"— Ну же, дай волю мыслям.",
	"— Этот лес — тюрьма. Ты хочешь всё забыть?",
	"— Почему молчишь, убийца?",
	"— Я знаю многое. Просто ты слеп.",
	"— Зачем ты убил своего брата?   — …Зависть.",
	"— Кто ты?   — Я – убийца.",
]

enum State { PLAY, WIN, LOSE }

var state: State = State.PLAY
var rng := RandomNumberGenerator.new()
var font: Font
var demo := false
var demo_dash := false
var t := 0.0

var player_pos := Vector2.ZERO
var player_vel := Vector2.ZERO
var facing := Vector2.RIGHT
var dash_timer := 0.0
var dash_cd := 0.0
var invuln := 0.0
var humanity := MAX_HUMANITY
var shards := 0
var shard_pos := Vector2.ZERO

var trees: Array = []
var spirits: Array = []
var snow: Array = []
var particles: Array = []
var spawn_timer := 0.0
var shake := 0.0
var end_timer := 0.0

var voice_text := ""
var voice_shown := 0.0
var voice_timer := 0.0


func _ready() -> void:
	font = ThemeDB.fallback_font
	# Демо-режим (игра играет сама) для записи ролика: запуск с аргументом -- --demo
	demo = "--demo" in OS.get_cmdline_user_args()
	rng.seed = 7
	_make_snow()
	reset_game()


func reset_game() -> void:
	state = State.PLAY
	player_pos = VIEW * 0.5
	player_vel = Vector2.ZERO
	facing = Vector2.RIGHT
	dash_timer = 0.0
	dash_cd = 0.0
	invuln = 1.0
	humanity = MAX_HUMANITY
	shards = 0
	spirits.clear()
	particles.clear()
	spawn_timer = 2.5
	end_timer = 0.0
	_make_trees()
	_place_shard()
	say("Зимний лес. Найди семь осколков памяти.")


func say(text: String) -> void:
	voice_text = text
	voice_shown = 0.0
	voice_timer = 0.0


# ---------------- ВВОД ----------------
func _unhandled_input(event: InputEvent) -> void:
	var k := event as InputEventKey
	if k == null or not k.pressed or k.echo:
		return
	match k.physical_keycode:
		KEY_SPACE, KEY_SHIFT:
			_try_dash()
		KEY_TAB:
			demo = not demo
		KEY_R:
			if state != State.PLAY:
				reset_game()


func _read_keyboard() -> Vector2:
	var x := float(Input.is_physical_key_pressed(KEY_D) or Input.is_physical_key_pressed(KEY_RIGHT)) \
		- float(Input.is_physical_key_pressed(KEY_A) or Input.is_physical_key_pressed(KEY_LEFT))
	var y := float(Input.is_physical_key_pressed(KEY_S) or Input.is_physical_key_pressed(KEY_DOWN)) \
		- float(Input.is_physical_key_pressed(KEY_W) or Input.is_physical_key_pressed(KEY_UP))
	return Vector2(x, y)


func _try_dash() -> void:
	if state != State.PLAY or dash_cd > 0.0:
		return
	dash_timer = DASH_TIME
	dash_cd = DASH_COOLDOWN
	for i in 10:
		_spawn_particle(player_pos, Color(0.9, 0.2, 0.25), 0.6)


# ---------------- ЦИКЛ ----------------
func _process(delta: float) -> void:
	t += delta
	_update_snow(delta)
	_update_particles(delta)
	shake = maxf(shake - delta * 2.5, 0.0)
	voice_shown += delta * 38.0
	voice_timer += delta

	if state == State.PLAY:
		_update_play(delta)
	else:
		end_timer += delta
		if demo and end_timer > 5.0:
			if OS.has_feature("movie"):
				get_tree().quit()
			else:
				reset_game()
	queue_redraw()


func _update_play(delta: float) -> void:
	var input := _demo_input() if demo else _read_keyboard()
	if input.length() > 1.0:
		input = input.normalized()
	if input.length() > 0.1:
		facing = input.normalized()
	if demo and demo_dash:
		_try_dash()

	dash_cd = maxf(dash_cd - delta, 0.0)
	invuln = maxf(invuln - delta, 0.0)

	if dash_timer > 0.0:
		dash_timer -= delta
		player_vel = facing * DASH_SPEED
		_spawn_particle(player_pos, Color(0.9, 0.2, 0.25), 0.3)
	else:
		player_vel = player_vel.lerp(input * PLAYER_SPEED, minf(1.0, delta * 12.0))

	player_pos += player_vel * delta
	player_pos = _resolve_trees(player_pos, PLAYER_RADIUS)
	player_pos = player_pos.clamp(
		Vector2(PLAYER_RADIUS, HUD_HEIGHT + PLAYER_RADIUS),
		VIEW - Vector2(PLAYER_RADIUS, PLAYER_RADIUS))

	# Осколок памяти
	if player_pos.distance_to(shard_pos) < PLAYER_RADIUS + SHARD_RADIUS + 4.0:
		shards += 1
		shake = 0.6
		for i in 26:
			_spawn_particle(shard_pos, Color(0.6, 0.85, 1.0), 0.9)
		say(VOICE_LINES[shards - 1])
		if shards >= SHARDS_TO_WIN:
			state = State.WIN
			end_timer = 0.0
			for s in spirits:
				for i in 8:
					_spawn_particle(s["pos"], Color(0.1, 0.05, 0.1), 0.7)
			spirits.clear()
			return
		_place_shard()
		spawn_timer = minf(spawn_timer, 0.6)   # всплеск давления после находки

	# Появление духов
	spawn_timer -= delta
	if spawn_timer <= 0.0 and spirits.size() < MAX_SPIRITS_BASE + shards:
		_spawn_spirit()
		spawn_timer = maxf(SPIRIT_SPAWN_MIN, SPIRIT_SPAWN_BASE - shards * SPIRIT_SPAWN_STEP)

	_update_spirits(delta)


# ---------------- ДУХИ ----------------
func _spawn_spirit() -> void:
	var p := Vector2.ZERO
	for i in 20:
		match rng.randi_range(0, 3):
			0:
				p = Vector2(rng.randf_range(0.0, VIEW.x), HUD_HEIGHT - 10.0)
			1:
				p = Vector2(rng.randf_range(0.0, VIEW.x), VIEW.y + 10.0)
			2:
				p = Vector2(-10.0, rng.randf_range(HUD_HEIGHT, VIEW.y))
			_:
				p = Vector2(VIEW.x + 10.0, rng.randf_range(HUD_HEIGHT, VIEW.y))
		if p.distance_to(player_pos) > 380.0:
			break
	spirits.append({"pos": p, "vel": Vector2.ZERO, "phase": rng.randf() * TAU, "life": 0.0, "dead": false})


func _update_spirits(delta: float) -> void:
	var speed := SPIRIT_BASE_SPEED + shards * SPIRIT_SPEED_PER_SHARD
	var count := spirits.size()
	for i in count:
		var s: Dictionary = spirits[i]
		var pos: Vector2 = s["pos"]
		var vel: Vector2 = s["vel"]
		var phase: float = s["phase"]
		s["life"] = float(s["life"]) + delta

		var to_player := (player_pos - pos).normalized()
		var wobble := Vector2(cos(t * 2.0 + phase), sin(t * 1.7 + phase)) * 0.45
		var sep := Vector2.ZERO
		for j in count:
			if j == i:
				continue
			var other_pos: Vector2 = spirits[j]["pos"]
			var d := pos.distance_to(other_pos)
			if d < 40.0 and d > 0.01:
				sep += (pos - other_pos) / d * (40.0 - d) / 40.0
		var desired := (to_player + wobble + sep * 1.5).normalized() * speed
		vel = vel.lerp(desired, minf(1.0, delta * 2.5))
		pos += vel * delta
		s["pos"] = pos
		s["vel"] = vel

		var touching := pos.distance_to(player_pos) < PLAYER_RADIUS + SPIRIT_RADIUS
		if touching and invuln <= 0.0 and dash_timer <= 0.0:
			s["dead"] = true
			_hurt(pos)

	var alive: Array = []
	for s in spirits:
		if not s["dead"]:
			alive.append(s)
		else:
			for i in 12:
				_spawn_particle(s["pos"], Color(0.05, 0.03, 0.08), 0.6)
	spirits = alive


func _hurt(from: Vector2) -> void:
	humanity -= 1
	invuln = INVULN_AFTER_HIT
	shake = 1.0
	player_vel = (player_pos - from).normalized() * 500.0
	for i in 30:
		_spawn_particle(player_pos, Color(0.85, 0.1, 0.15), 0.9)
	if humanity <= 0:
		state = State.LOSE
		end_timer = 0.0
		say("Тьма поглотила тебя.")


# ---------------- МИР ----------------
func _make_trees() -> void:
	trees.clear()
	var tries := 0
	while trees.size() < TREE_COUNT and tries < 3000:
		tries += 1
		var p := Vector2(rng.randf_range(40.0, VIEW.x - 40.0), rng.randf_range(HUD_HEIGHT + 50.0, VIEW.y - 30.0))
		var r := rng.randf_range(18.0, 34.0)
		if p.distance_to(VIEW * 0.5) < 150.0:
			continue
		var ok := true
		for tree in trees:
			var tp: Vector2 = tree["pos"]
			var tr_r: float = tree["r"]
			if p.distance_to(tp) < r + tr_r + 50.0:
				ok = false
				break
		if ok:
			trees.append({"pos": p, "r": r})


func _hits_tree(p: Vector2, pad: float) -> bool:
	for tree in trees:
		var tp: Vector2 = tree["pos"]
		var r: float = tree["r"]
		if p.distance_to(tp) < r + pad:
			return true
	return false


func _resolve_trees(p: Vector2, radius: float) -> Vector2:
	var out := p
	for tree in trees:
		var tp: Vector2 = tree["pos"]
		var r: float = tree["r"]
		var min_d := r * 0.6 + radius
		var d := out.distance_to(tp)
		if d < min_d and d > 0.001:
			out = tp + (out - tp) / d * min_d
	return out


func _place_shard() -> void:
	for i in 300:
		var p := Vector2(rng.randf_range(70.0, VIEW.x - 70.0), rng.randf_range(HUD_HEIGHT + 60.0, VIEW.y - 60.0))
		if p.distance_to(player_pos) < 320.0:
			continue
		if _hits_tree(p, 30.0):
			continue
		shard_pos = p
		return
	shard_pos = Vector2(VIEW.x - 120.0, VIEW.y - 120.0)


func _make_snow() -> void:
	snow.clear()
	for i in 160:
		snow.append({
			"pos": Vector2(randf() * VIEW.x, randf() * VIEW.y),
			"spd": randf_range(20.0, 60.0),
			"size": randf_range(0.8, 2.2),
			"ph": randf() * TAU,
		})


func _update_snow(delta: float) -> void:
	for f in snow:
		var p: Vector2 = f["pos"]
		p.y += float(f["spd"]) * delta
		p.x += sin(t + float(f["ph"])) * 12.0 * delta
		if p.y > VIEW.y + 4.0:
			p.y = -4.0
			p.x = randf() * VIEW.x
		f["pos"] = p


func _spawn_particle(p: Vector2, col: Color, power: float) -> void:
	var ang := randf() * TAU
	var spd := randf_range(40.0, 220.0) * power
	particles.append({
		"pos": p,
		"vel": Vector2(cos(ang), sin(ang)) * spd,
		"life": 0.0,
		"max": randf_range(0.4, 0.9),
		"col": col,
		"size": randf_range(1.5, 3.5),
	})


func _update_particles(delta: float) -> void:
	var alive: Array = []
	for prt in particles:
		prt["life"] = float(prt["life"]) + delta
		if float(prt["life"]) < float(prt["max"]):
			var v: Vector2 = prt["vel"]
			var p: Vector2 = prt["pos"]
			prt["pos"] = p + v * delta
			prt["vel"] = v * 0.92
			alive.append(prt)
	particles = alive


# ---------------- ДЕМО-ИИ ----------------
## Простой бот для записи ролика: идёт к осколку, обходит деревья и духов,
## делает рывок, когда дух слишком близко.
func _demo_input() -> Vector2:
	demo_dash = false
	var dir := (shard_pos - player_pos).normalized()
	var avoid := Vector2.ZERO

	for s in spirits:
		var sp: Vector2 = s["pos"]
		var d := player_pos.distance_to(sp)
		if d < 170.0:
			avoid += (player_pos - sp).normalized() * (170.0 - d) / 170.0 * 2.2
			if d < 55.0:
				demo_dash = true

	for tree in trees:
		var tp: Vector2 = tree["pos"]
		var r: float = tree["r"]
		var reach := r + 40.0
		var d2 := player_pos.distance_to(tp)
		if d2 < reach:
			var away := (player_pos - tp).normalized()
			var tang := away.orthogonal()
			if tang.dot(dir) < 0.0:
				tang = -tang
			avoid += (away * 0.6 + tang) * (reach - d2) / reach * 1.4

	var m := 80.0
	if player_pos.x < m:
		avoid.x += (m - player_pos.x) / m
	if player_pos.x > VIEW.x - m:
		avoid.x -= (player_pos.x - (VIEW.x - m)) / m
	if player_pos.y < HUD_HEIGHT + m:
		avoid.y += (HUD_HEIGHT + m - player_pos.y) / m
	if player_pos.y > VIEW.y - m:
		avoid.y -= (player_pos.y - (VIEW.y - m)) / m

	var result := dir + avoid
	if result.length() < 0.05:
		return dir
	return result.normalized()


# ---------------- ОТРИСОВКА ----------------
func _diamond(c: Vector2, s: float) -> PackedVector2Array:
	return PackedVector2Array([c + Vector2(0, -s * 1.4), c + Vector2(s, 0), c + Vector2(0, s * 1.4), c + Vector2(-s, 0)])


func _draw() -> void:
	var corruption := float(shards) / SHARDS_TO_WIN
	var off := Vector2.ZERO
	if shake > 0.0:
		off = Vector2(randf_range(-1.0, 1.0), randf_range(-1.0, 1.0)) * shake * 8.0
	draw_set_transform(off)

	# Земля
	var bg := Color(0.07, 0.09, 0.14).lerp(Color(0.16, 0.04, 0.07), corruption)
	draw_rect(Rect2(Vector2(-20, -20), VIEW + Vector2(40, 40)), bg)

	# Деревья
	var leaf := Color(0.11, 0.2, 0.23).lerp(Color(0.2, 0.08, 0.11), corruption)
	for tree in trees:
		var p: Vector2 = tree["pos"]
		var r: float = tree["r"]
		draw_circle(p + Vector2(8, r * 0.75), r * 0.7, Color(0, 0, 0, 0.25))
		draw_rect(Rect2(p + Vector2(-r * 0.12, r * 0.25), Vector2(r * 0.24, r * 0.6)), Color(0.22, 0.15, 0.12))
		for k in 3:
			var w := r * (1.0 - k * 0.22)
			var y := p.y + r * 0.4 - k * r * 0.55
			draw_colored_polygon(PackedVector2Array([
				Vector2(p.x - w, y), Vector2(p.x + w, y), Vector2(p.x, y - r * 0.95)]), leaf)
			draw_colored_polygon(PackedVector2Array([
				Vector2(p.x - w * 0.32, y - r * 0.65), Vector2(p.x + w * 0.32, y - r * 0.65), Vector2(p.x, y - r * 0.95)]),
				Color(0.86, 0.9, 0.96))

	# Осколок памяти и подсказка направления
	if state == State.PLAY:
		var pulse := 1.0 + sin(t * 4.0) * 0.15
		draw_circle(shard_pos, 28.0 * pulse, Color(0.5, 0.8, 1.0, 0.1))
		draw_circle(shard_pos, 18.0 * pulse, Color(0.5, 0.8, 1.0, 0.14))
		draw_colored_polygon(_diamond(shard_pos, SHARD_RADIUS * pulse), Color(0.75, 0.92, 1.0))
		var to_shard := shard_pos - player_pos
		if to_shard.length() > 140.0:
			draw_circle(player_pos + to_shard.normalized() * 36.0, 3.0, Color(0.75, 0.92, 1.0, 0.7))

	# Духи
	for s in spirits:
		var sp: Vector2 = s["pos"]
		var sv: Vector2 = s["vel"]
		var appear := minf(1.0, float(s["life"]) / 0.8)
		var back := sv.normalized() if sv.length() > 1.0 else Vector2.ZERO
		for k in 4:
			var c := sp - back * (k * 8.0)
			draw_circle(c, SPIRIT_RADIUS * (1.0 - k * 0.2), Color(0.02, 0.02, 0.05, 0.85 * appear * (1.0 - k * 0.22)))
		var eye_side := back.orthogonal() * 4.0 if back != Vector2.ZERO else Vector2(4, 0)
		draw_circle(sp + eye_side - back * -3.0, 2.2, Color(1.0, 0.25, 0.25, appear))
		draw_circle(sp - eye_side - back * -3.0, 2.2, Color(1.0, 0.25, 0.25, appear))

	# Акихира
	var blink := invuln > 0.0 and int(t * 12.0) % 2 == 0 and state == State.PLAY
	if state != State.LOSE and not blink:
		draw_circle(player_pos + Vector2(0, 11), 12.0, Color(0, 0, 0, 0.3))
		draw_circle(player_pos, PLAYER_RADIUS, Color(0.13, 0.1, 0.15))
		draw_arc(player_pos, PLAYER_RADIUS, 0.0, TAU, 28, Color(0.85, 0.15, 0.2), 2.0)
		var side := facing.orthogonal()
		for sgn in [-1.0, 1.0]:
			var base: Vector2 = player_pos + side * sgn * 7.0 - facing * 2.0
			var tip: Vector2 = base + side * sgn * 5.0 + Vector2(0, -15)
			draw_colored_polygon(PackedVector2Array([base - side * 3.0, base + side * 3.0, tip]), Color(0.85, 0.15, 0.2))
		var mask := player_pos + facing * 4.0
		draw_circle(mask, 8.0, Color(0.93, 0.91, 0.88))
		draw_circle(mask + side * 3.0, 1.6, Color(0.8, 0.1, 0.15))
		draw_circle(mask - side * 3.0, 1.6, Color(0.8, 0.1, 0.15))
		if dash_cd > 0.0:
			var ready_k := 1.0 - dash_cd / DASH_COOLDOWN
			draw_arc(player_pos, 22.0, -PI / 2.0, -PI / 2.0 + TAU * ready_k, 32, Color(1, 1, 1, 0.25), 2.0)

	# Частицы и снег
	for prt in particles:
		var life_k := 1.0 - float(prt["life"]) / float(prt["max"])
		var col: Color = prt["col"]
		col.a = life_k
		draw_circle(prt["pos"], float(prt["size"]), col)
	for f in snow:
		draw_circle(f["pos"], float(f["size"]), Color(1, 1, 1, 0.75))

	# Красная тень по мере «потери человечности»
	draw_rect(Rect2(Vector2(-20, -20), VIEW + Vector2(40, 40)), Color(0.6, 0.0, 0.05, corruption * 0.1))
	if invuln > INVULN_AFTER_HIT - 0.25 and state == State.PLAY and humanity < MAX_HUMANITY:
		draw_rect(Rect2(Vector2(-20, -20), VIEW + Vector2(40, 40)), Color(0.8, 0.0, 0.05, 0.25))

	draw_set_transform(Vector2.ZERO)
	_draw_hud()


func _draw_hud() -> void:
	draw_rect(Rect2(0, 0, VIEW.x, HUD_HEIGHT), Color(0, 0, 0, 0.45))
	draw_string(font, Vector2(24, 35), "АКИХИРА · ЗИМНИЙ ЛЕС", HORIZONTAL_ALIGNMENT_LEFT, -1, 18, Color(0.92, 0.92, 0.96))

	for i in SHARDS_TO_WIN:
		var c := Vector2(VIEW.x * 0.5 - 3.0 * 34.0 + i * 34.0, 28.0)
		var col := Color(0.75, 0.92, 1.0) if i < shards else Color(1, 1, 1, 0.15)
		draw_colored_polygon(_diamond(c, 7.0), col)

	draw_string(font, Vector2(VIEW.x - 330, 34), "ЧЕЛОВЕЧНОСТЬ", HORIZONTAL_ALIGNMENT_LEFT, -1, 14, Color(0.7, 0.7, 0.78))
	for i in MAX_HUMANITY:
		var col := Color(0.93, 0.91, 0.88) if i < humanity else Color(0.85, 0.15, 0.2, 0.35)
		draw_circle(Vector2(VIEW.x - 170 + i * 30, 29), 9.0, col)
	if demo:
		draw_string(font, Vector2(VIEW.x - 70, 34), "ДЕМО", HORIZONTAL_ALIGNMENT_LEFT, -1, 12, Color(0.75, 0.92, 1.0, 0.8))

	# Подсказка управления в начале
	if state == State.PLAY and shards == 0 and voice_timer < 7.0 and not demo:
		draw_string(font, Vector2(0, HUD_HEIGHT + 34), "WASD — движение   ·   Пробел — рывок сквозь духов   ·   Tab — демо-режим",
			HORIZONTAL_ALIGNMENT_CENTER, VIEW.x, 16, Color(1, 1, 1, 0.55))

	# Голос демона (печатается по буквам)
	if voice_text != "" and voice_timer < 6.0 and state == State.PLAY:
		var a := clampf(6.0 - voice_timer, 0.0, 1.0)
		var n := mini(voice_text.length(), int(voice_shown))
		draw_rect(Rect2(VIEW.x * 0.5 - 440, VIEW.y - 96, 880, 58), Color(0, 0, 0, 0.6 * a))
		draw_string(font, Vector2(VIEW.x * 0.5 - 440, VIEW.y - 58), voice_text.substr(0, n),
			HORIZONTAL_ALIGNMENT_CENTER, 880, 22, Color(0.96, 0.9, 0.9, a))

	# Финалы
	if state != State.PLAY:
		var a := clampf(end_timer / 1.2, 0.0, 1.0)
		draw_rect(Rect2(Vector2.ZERO, VIEW), Color(0.02, 0.01, 0.03, 0.8 * a))
		var title := "— Я – убийца." if state == State.WIN else "Тьма поглотила тебя"
		var sub := "Конец пролога. Акихира вспомнил, кто он." if state == State.WIN else "Человечность утрачена."
		draw_string(font, Vector2(0, VIEW.y * 0.5 - 10), title, HORIZONTAL_ALIGNMENT_CENTER, VIEW.x, 52, Color(0.95, 0.25, 0.3, a))
		draw_string(font, Vector2(0, VIEW.y * 0.5 + 40), sub, HORIZONTAL_ALIGNMENT_CENTER, VIEW.x, 20, Color(0.9, 0.9, 0.95, a))
		draw_string(font, Vector2(0, VIEW.y * 0.5 + 90), "R — заново", HORIZONTAL_ALIGNMENT_CENTER, VIEW.x, 16, Color(1, 1, 1, 0.5 * a))
