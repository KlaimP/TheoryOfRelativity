// Glowing mineral crystal: fresnel rim + slow pulsing inner glow.
shader_type spatial;
render_mode blend_mix, cull_back, specular_schlick_ggx;

uniform vec3 core_color : source_color = vec3(0.1, 0.9, 1.0);
uniform vec3 edge_color : source_color = vec3(0.75, 0.35, 1.0);
uniform float glow : hint_range(0.0, 20.0) = 3.5;
uniform float pulse_speed : hint_range(0.0, 10.0) = 1.5;

void fragment() {
	float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.5);
	vec3 wp = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float pulse = 0.65 + 0.35 * sin(TIME * pulse_speed + wp.y * 1.5 + wp.x * 0.7);
	ALBEDO = mix(core_color * 0.25, edge_color * 0.5, fres);
	EMISSION = mix(core_color, edge_color, fres) * glow * pulse;
	ROUGHNESS = 0.08;
	METALLIC = 0.2;
	SPECULAR = 0.9;
}
