// Ocean sphere: shallow/deep colour by depth, shore foam, small animated waves.
shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec3 shallow_color : source_color = vec3(0.20, 0.75, 0.78);
uniform vec3 deep_color : source_color = vec3(0.02, 0.16, 0.34);
uniform float depth_fade : hint_range(0.5, 40.0) = 7.0;
uniform float foam_width : hint_range(0.0, 3.0) = 0.7;
uniform float wave_strength : hint_range(0.0, 1.0) = 0.12;
uniform float wave_speed : hint_range(0.0, 4.0) = 0.6;
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

float wave(vec3 p, float t) {
	return sin(p.x * 0.35 + t) * sin(p.z * 0.31 - t * 0.8) + sin(p.y * 0.42 + t * 1.3) * 0.5;
}

void fragment() {
	float depth = texture(depth_texture, SCREEN_UV).r;
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	view.xyz /= view.w;
	float water_depth = max(length(view.xyz) - length(VERTEX), 0.0);
	float t = clamp(water_depth / depth_fade, 0.0, 1.0);
	vec3 col = mix(shallow_color, deep_color, t);
	float foam = 1.0 - smoothstep(0.0, foam_width, water_depth);

	vec3 wp = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float tt = TIME * wave_speed;
	float e = 0.5;
	float w0 = wave(wp, tt);
	vec3 grad = vec3(wave(wp + vec3(e, 0.0, 0.0), tt) - w0,
	                 wave(wp + vec3(0.0, e, 0.0), tt) - w0,
	                 wave(wp + vec3(0.0, 0.0, e), tt) - w0) / e;
	vec3 grad_view = (VIEW_MATRIX * vec4(grad, 0.0)).xyz;
	NORMAL = normalize(NORMAL - grad_view * wave_strength);

	ALBEDO = mix(col, vec3(0.95), foam * 0.85);
	ALPHA = clamp(mix(0.6, 0.94, t) + foam * 0.3, 0.0, 1.0);
	ROUGHNESS = mix(0.06, 0.6, foam);
	SPECULAR = 0.6;
}
