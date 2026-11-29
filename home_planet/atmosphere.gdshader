// Stylised planet atmosphere (single scattering approximation).
// Put on a sphere a bit larger than the planet. Works from space and from the surface.
// sun_direction (world space, pointing TO the sun) is fed by home_planet.gd.
shader_type spatial;
render_mode unshaded, cull_front, depth_draw_never, depth_test_disabled, blend_premul_alpha, shadows_disabled, fog_disabled;

uniform float planet_radius = 180.0;
uniform float atmosphere_radius = 250.0;
uniform vec3 sun_direction = vec3(0.5, 0.707, 0.5);
uniform vec3 day_color : source_color = vec3(0.32, 0.58, 1.0);
uniform vec3 sunset_color : source_color = vec3(1.0, 0.42, 0.18);
uniform float density_falloff : hint_range(0.5, 12.0) = 4.5;
uniform float sky_intensity : hint_range(0.0, 20.0) = 4.0;
// how opaque the sky is when you look up from the surface (hides the stars at day)
uniform float sky_opacity : hint_range(0.0, 40.0) = 12.0;
// how much haze lies over the ground (keep low so the planet stays visible from space)
uniform float haze_opacity : hint_range(0.0, 10.0) = 1.0;
uniform float sun_glow : hint_range(0.0, 4.0) = 0.8;
uniform float sun_glow_size : hint_range(10.0, 2000.0) = 350.0;
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

vec2 ray_sphere(vec3 ro, vec3 rd, float r) {
	float b = dot(ro, rd);
	float c = dot(ro, ro) - r * r;
	float h = b * b - c;
	if (h < 0.0) {
		return vec2(-1.0);
	}
	h = sqrt(h);
	return vec2(-b - h, -b + h);
}

void fragment() {
	vec3 cam = (INV_VIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	vec3 frag_world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 center = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float scale = length(MODEL_MATRIX[0].xyz);
	float pr = planet_radius * scale;
	float ar = atmosphere_radius * scale;
	vec3 rd = normalize(frag_world - cam);
	vec3 ro = cam - center;

	vec2 ta = ray_sphere(ro, rd, ar);
	if (ta.y < 0.0) {
		discard;
	}
	float t0 = max(ta.x, 0.0);
	float t1 = ta.y;

	// distance to the opaque scene along this ray (terrain, trees, ship...)
	float depth = texture(depth_texture, SCREEN_UV).r;
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	view.xyz /= view.w;
	float scene_dist = length(view.xyz);
	bool hit_ground = scene_dist < t1;
	vec2 tp = ray_sphere(ro, rd, pr - 1.0);
	if (tp.x > 0.0) {
		t1 = min(t1, tp.x);
		hit_ground = true;
	}
	t1 = min(t1, scene_dist);
	if (t1 <= t0) {
		discard;
	}

	vec3 sd = normalize(sun_direction);
	const int STEPS = 16;
	float ds = (t1 - t0) / float(STEPS);
	float thickness = ar - pr;
	float od = 0.0;
	float lit_sum = 0.0;
	vec3 scatter = vec3(0.0);
	for (int i = 0; i < STEPS; i++) {
		vec3 p = ro + rd * (t0 + ds * (float(i) + 0.5));
		float r = length(p);
		float h = clamp((r - pr) / thickness, 0.0, 1.0);
		float dens = exp(-h * density_falloff) * (1.0 - h);
		float d = dens * ds / thickness;
		od += d;
		float sun_dot = dot(p / r, sd);
		float lit = smoothstep(-0.25, 0.25, sun_dot);
		vec3 tint = mix(sunset_color, day_color, smoothstep(-0.05, 0.5, sun_dot));
		scatter += d * lit * tint * exp(-od * 1.5);
		lit_sum += d * lit;
	}
	float lit_avg = od > 0.0 ? lit_sum / od : 0.0;
	float k = hit_ground ? haze_opacity : sky_opacity;
	float alpha = (1.0 - exp(-od * k)) * lit_avg;
	vec3 col = scatter * sky_intensity;
	if (!hit_ground) {
		float g = pow(max(dot(rd, sd), 0.0), sun_glow_size) * sun_glow * lit_avg;
		col += vec3(1.0, 0.9, 0.7) * g;
	}
	ALBEDO = col;
	ALPHA = clamp(alpha, 0.0, 1.0);
}
