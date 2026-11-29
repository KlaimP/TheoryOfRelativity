// =====================================================================
//  ЧЁРНАЯ ДЫРА: искривление света, аккреционный диск, горизонт событий
// =====================================================================
//
//  ИДЕЯ
//
//  Вокруг дыры - невидимая сфера-"линза" (её создаёт скрипт BlackHole.cs). Для каждого пикселя этой сферы
//  пускаем луч света из камеры и ведём его маленькими шагами (ray marching), на каждом шаге подгибая к дыре.
//  (На самом деле свет летит от предметов к камере, но путь тот же, только наоборот - так считать проще.)
//  Чем луч закончился - то и рисуем:
//    - упал в дыру (ближе радиуса горизонта)  -> чёрный цвет;
//    - пересёк плоскость диска                -> светящийся газ диска (диск полупрозрачный, луч летит дальше);
//    - улетел из линзы                        -> берём цвет того, что видно в новом, искривлённом направлении.
//
//  Самое красивое получается само: свет от ЗАДНЕЙ части диска огибает дыру и приходит к нам
//  сверху и снизу - поэтому диск виден "обёрнутым" вокруг дыры, как Гаргантюа в "Интерстелларе".
//
//  ЕДИНИЦЫ
//
//  Внутри шейдера всё считаем в "радиусах горизонта": горизонт = 1, фотонная сфера = 1.5,
//  внутренний край диска ~ 3. Так формулы простые и не зависят от размера дыры в мире.
//
//  Про основы шейдеров (vertex/fragment, uniform, varying, render_mode) - см. начало atmosphere_rim.gdshader.
// =====================================================================

shader_type spatial;

// blend_mix + ALPHA = 1        - полностью заменяем то, что за линзой (картинку за ней рисуем сами, искривлённой);
// cull_front                   - внутренняя сторона сферы: линза работает, даже если камера внутри неё;
// depth_test_disabled          - что перед линзой, проверяем сами по буферу глубины.
render_mode unshaded, blend_mix, cull_front, depth_test_disabled, depth_draw_never, shadows_disabled, fog_disabled;

#include "res://Shaders/noise.gdshaderinc"

// ---- задаёт скрипт BlackHole.cs ----
uniform float horizon_radius = 300.0;  // радиус горизонта в единицах меша
uniform float lens_radius = 9000.0;    // радиус сферы-линзы в единицах меша

group_uniforms Quality;
uniform int max_steps : hint_range(32, 600) = 240;          // больше = точнее, но тяжелее для видеокарты
uniform float step_size : hint_range(0.01, 0.2) = 0.035;    // длина шага (в долях расстояния до дыры)

group_uniforms Disk;
uniform float disk_inner : hint_range(1.5, 10.0) = 2.6;     // внутренний край диска (в радиусах горизонта)
uniform float disk_outer : hint_range(3.0, 14.0) = 11.0;    // внешний край
uniform float disk_brightness : hint_range(0.0, 50.0) = 7.0;
uniform float disk_density : hint_range(0.0, 5.0) = 1.3;    // плотность газа: меньше = прозрачнее, видны звёзды сквозь диск
uniform vec3 color_hot : source_color = vec3(1.0, 0.93, 0.82);   // у внутреннего края (самый горячий газ)
uniform vec3 color_warm : source_color = vec3(1.0, 0.55, 0.18);  // середина
uniform vec3 color_cool : source_color = vec3(0.55, 0.12, 0.04); // внешний край
uniform float disk_speed : hint_range(0.0, 20.0) = 4.0;          // скорость вращения газа
uniform float doppler_strength : hint_range(0.0, 1.0) = 0.7;     // одна сторона диска ярче другой (газ летит к нам)

group_uniforms Background;
// Звёздное небо для лучей, которые после искривления смотрят за пределы экрана. Поставь ту же панораму, что в WorldEnvironment.
uniform sampler2D sky_panorama : hint_default_black, filter_linear, repeat_enable;
uniform float sky_energy : hint_range(0.0, 5.0) = 1.0;
group_uniforms;

// Картинка уже нарисованной сцены (небо, планеты) - её искажаем для лучей, которые смотрят в пределах экрана
uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// Пересечение луча со сферой: расстояния до входа и выхода (нет пересечения -> x > y)
vec2 ray_sphere(vec3 ro, vec3 rd, vec3 center, float radius) {
	vec3 oc = ro - center;
	float b = dot(oc, rd);
	float c = dot(oc, oc) - radius * radius;
	float h = b * b - c;
	if (h < 0.0) return vec2(1e20, -1e20);
	h = sqrt(h);
	return vec2(-b - h, -b + h);
}

// Цвет звёздного неба в направлении dir (та же развёртка, что у PanoramaSkyMaterial в Godot)
vec3 sample_panorama(vec3 dir) {
	vec2 uv = vec2(atan(dir.x, -dir.z) + PI, acos(clamp(dir.y, -1.0, 1.0))) / vec2(TAU, PI);
	return texture(sky_panorama, uv).rgb * sky_energy;
}

// Что видно в направлении dir (мировом): если оно попадает на экран - берём готовую картинку сцены
// (там и небо, и планеты), иначе - панораму неба. На краю экрана плавно смешиваем.
// foreground_distance - всё, что ближе этого расстояния от камеры, стоит ПЕРЕД дырой (земля, горы, корабль).
// Свет от него не может пройти через линзу, поэтому вместо таких пикселей берём звёздное небо -
// иначе горизонт планеты "затягивало" бы в линзу, и это выглядело бы как искажение.
vec3 background(vec3 dir, mat4 view_matrix, mat4 projection_matrix, mat4 inv_projection, float foreground_distance) {
	vec3 sky = sample_panorama(dir);

	vec3 view_dir = (view_matrix * vec4(dir, 0.0)).xyz; // направление в координатах камеры
	if (view_dir.z > -0.01) return sky;                 // смотрит назад, за камеру - на экране этого нет

	vec4 clip = projection_matrix * vec4(view_dir, 1.0);
	vec2 uv = clip.xy / clip.w * 0.5 + 0.5;              // точка на экране (0..1)
	vec2 edge = min(uv, 1.0 - uv);
	float on_screen = smoothstep(0.0, 0.05, min(edge.x, edge.y));

	// Насколько далеко то, что нарисовано в этой точке экрана
	float d = texture(depth_texture, clamp(uv, 0.0, 1.0)).x;
	vec4 v = inv_projection * vec4(uv * 2.0 - 1.0, d, 1.0);
	float pixel_distance = length(v.xyz / v.w);
	on_screen *= smoothstep(foreground_distance * 0.9, foreground_distance, pixel_distance);

	return mix(sky, texture(screen_texture, uv).rgb, on_screen);
}

// Газ диска в точке p (координаты дыры). Возвращает цвет (rgb) и непрозрачность (a).
// photon_dir - куда летит свет из этой точки (к камере).
vec4 disk_sample(vec3 p, vec3 photon_dir) {
	float r = length(p.xz);
	if (r < disk_inner || r > disk_outer) return vec4(0.0);

	float x = (r - disk_inner) / (disk_outer - disk_inner); // 0 у внутреннего края, 1 у внешнего

	// Вращение: внутренние кольца крутятся быстрее внешних (как планеты: скорость ~ r^-1.5) -> газ закручивается
	float angle = atan(p.z, p.x) + TIME * disk_speed / pow(r, 1.5);

	// Шум по углу и радиусу. cos/sin угла вместо самого угла - чтобы не было шва на стыке -180/180 градусов.
	// По углу шум растянут сильнее, чем по радиусу -> газ лежит вытянутыми вдоль орбиты полосами.
	float clouds = fbm3(vec3(cos(angle) * 2.5, sin(angle) * 2.5, r * 1.7), 4);
	float streaks = fbm3(vec3(cos(angle) * 8.0, sin(angle) * 8.0, r * 6.0), 3);
	float density = disk_density * (0.3 + 0.9 * clouds + 0.4 * streaks);

	// Края диска размытые, а не обрезанные
	float edges = smoothstep(0.0, 0.08, x) * (1.0 - smoothstep(0.5, 1.0, x));
	float alpha = clamp(density * edges, 0.0, 1.0);

	// Цвет по температуре: белый у центра -> оранжевый -> тёмно-красный к краю
	vec3 color = x < 0.35 ? mix(color_hot, color_warm, x / 0.35)
	                      : mix(color_warm, color_cool, (x - 0.35) / 0.65);
	float heat = 0.1 + 0.9 * pow(1.0 - x, 2.2); // внутри ярче

	// Эффект Доплера: газ, летящий к нам, ярче (релятивистское "прожекторное" усиление).
	// v_dir - направление движения газа по орбите, beta - его скорость в долях скорости света.
	vec3 v_dir = normalize(vec3(-p.z, 0.0, p.x));
	float beta = clamp(sqrt(0.5 / r), 0.0, 0.7);
	float g = sqrt(1.0 - beta * beta) / (1.0 - beta * dot(v_dir, photon_dir));
	float doppler = pow(g, 3.0 * doppler_strength);

	// Гравитационное красное смещение: свет теряет энергию, выбираясь из глубокой "ямы" у горизонта
	float redshift = sqrt(max(1.0 - 1.0 / r, 0.0));

	return vec4(color * heat * disk_brightness * doppler * redshift, alpha);
}

void fragment() {
	// ---------- 1. Луч из камеры ----------

	float scale = length(MODEL_MATRIX[0].xyz); // масштаб узла (далёкие тела рисуются уменьшенными)
	vec3 center = NODE_POSITION_WORLD;
	float rs = horizon_radius * scale;         // радиус горизонта в мире
	float lens_world = lens_radius * scale;
	float lens = lens_radius / horizon_radius; // радиус линзы в радиусах горизонта

	// Повороты узла: можно наклонить дыру в редакторе, и диск наклонится вместе с ней.
	// basis переводит направления из координат дыры в мировые, to_local - обратно (для поворота это транспонирование).
	mat3 basis = mat3(normalize(MODEL_MATRIX[0].xyz), normalize(MODEL_MATRIX[1].xyz), normalize(MODEL_MATRIX[2].xyz));
	mat3 to_local = transpose(basis);

	vec3 ro = CAMERA_POSITION_WORLD;
	vec3 rd = normalize(world_pos - ro);

	vec2 t_lens = ray_sphere(ro, rd, center, lens_world);
	if (t_lens.x > t_lens.y || t_lens.y < 0.0) discard;
	float t_start = max(t_lens.x, 0.0); // если камера внутри линзы - начинаем прямо от неё

	// Объект перед линзой (корабль, планета ближе дыры) - его не трогаем
	float depth = texture(depth_texture, SCREEN_UV).x;
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	if (length(view.xyz / view.w) < t_start) discard;

	// Переходим в координаты дыры: центр в нуле, горизонт = 1, диск в плоскости XZ
	vec3 pos = to_local * (ro + rd * t_start - center) / rs;
	vec3 vel = to_local * rd;

	// h - "момент импульса" света: не меняется при полёте, от него зависит сила искривления.
	// sqrt(h2) - прицельное расстояние: насколько близко к дыре прошёл бы луч, если бы летел прямо.
	vec3 h = cross(pos, vel);
	float h2 = dot(h, h);

	// ---------- 2. Ведём луч шагами ----------

	vec3 color = vec3(0.0); // накопленный свет диска
	float alpha = 0.0;      // насколько диск уже закрыл то, что за ним
	bool fell = false;      // упал в дыру

	for (int i = 0; i < max_steps; i++) {
		float r = length(pos);
		if (r < 1.0) { fell = true; break; }                    // за горизонтом свет не выбирается
		if (r > lens && dot(pos, vel) > 0.0) break;             // вылетел из линзы и удаляется - дальше прямо

		float dt = step_size * r; // у дыры шаги мельче (там свет гнётся сильнее), вдали крупнее

		// Искривление: ускорение к центру ~ 1.5 * h^2 / r^4. Это приближение уравнения движения света
		// у невращающейся (шварцшильдовской) чёрной дыры - даёт правильные фотонную сферу и форму тени.
		vec3 acceleration = -1.5 * h2 * pos / pow(r, 5.0);
		vec3 old_pos = pos;
		vel += acceleration * dt;
		pos += vel * dt;

		// Пересекли плоскость диска (y сменил знак)? Находим точку пересечения и добавляем свет газа.
		if (old_pos.y * pos.y < 0.0) {
			vec3 cross_point = mix(old_pos, pos, old_pos.y / (old_pos.y - pos.y));
			vec4 gas = disk_sample(cross_point, -normalize(vel));
			// "Слои": каждый следующий слой виден только сквозь непрозрачность предыдущих
			color += (1.0 - alpha) * gas.rgb * gas.a;
			alpha += (1.0 - alpha) * gas.a;
			if (alpha > 0.99) break;
		}
	}

	// ---------- 3. Что за диском ----------

	vec3 behind = vec3(0.0); // упал в дыру -> чёрный
	if (!fell) {
		vec3 out_dir = normalize(basis * vel); // куда смотрит луч после искривления (в мире)

		// У края линзы плавно убираем искривление, чтобы не было видно её границу
		float b = sqrt(h2);
		out_dir = normalize(mix(out_dir, rd, smoothstep(lens * 0.5, lens, b)));

		// всё ближе передней границы линзы - точно перед дырой
		float foreground = max(length(center - ro) - lens_world, 0.0);
		behind = background(out_dir, VIEW_MATRIX, PROJECTION_MATRIX, INV_PROJECTION_MATRIX, foreground);
	}

	ALBEDO = color + (1.0 - alpha) * behind;
	ALPHA = 1.0;
}
