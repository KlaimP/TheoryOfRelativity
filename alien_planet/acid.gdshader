// Glowing acid lakes: colour by depth, bright rim at the shore, slow waves.
shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_back, specular_schlick_ggx;

uniform vec3 shallow_color : source_color = vec3(0.75, 1.0, 0.2);
uniform vec3 deep_color : source_color = vec3(0.08, 0.32, 0.05);
uniform float glow : hint_range(0.0, 10.0) = 1.2;
uniform float depth_fade : hint_range(0.5, 40.0) = 6.0;
uniform float rim_width : hint_range(0.0, 3.0) = 0.8;
uniform float wave_strength : hint_range(0.0, 1.0) = 0.15;
uniform float wave_speed : hint_range(0.0, 4.0) = 0.4;
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

float wave(vec3 p, float t) {
	return sin(p.x * 0.4 + t) * sin(p.z * 0.37 - t * 0.7) + sin(p.y * 0.5 + t * 1.1) * 0.5;
}

void fragment() {
	float depth = texture(depth_texture, SCREEN_UV).r;
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	view.xyz /= view.w;
	float d = max(length(view.xyz) - length(VERTEX), 0.0);
	float t = clamp(d / depth_fade, 0.0, 1.0);
	float rim = 1.0 - smoothstep(0.0, rim_width, d);
	vec3 col = mix(shallow_color, deep_color, t);

	vec3 wp = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float tt = TIME * wave_speed;
	float e = 0.5;
	float w0 = wave(wp, tt);
	vec3 grad = vec3(wave(wp + vec3(e, 0.0, 0.0), tt) - w0,
	                 wave(wp + vec3(0.0, e, 0.0), tt) - w0,
	                 wave(wp + vec3(0.0, 0.0, e), tt) - w0) / e;
	NORMAL = normalize(NORMAL - (VIEW_MATRIX * vec4(grad, 0.0)).xyz * wave_strength);

	ALBEDO = col;
	EMISSION = (col * (1.0 - t * 0.6) + vec3(0.9, 1.0, 0.5) * rim) * glow;
	ALPHA = clamp(mix(0.7, 0.96, t) + rim * 0.2, 0.0, 1.0);
	ROUGHNESS = 0.1;
	SPECULAR = 0.5;
}
