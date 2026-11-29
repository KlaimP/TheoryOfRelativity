// Simple procedural starfield for the preview scene (use your own skybox in the game).
shader_type sky;

uniform float star_density : hint_range(0.0, 0.05) = 0.012;
uniform float star_brightness : hint_range(0.0, 10.0) = 2.5;
uniform vec3 nebula_color : source_color = vec3(0.10, 0.06, 0.18);

float hash(vec3 p) {
	p = fract(p * 0.3183099 + vec3(0.1, 0.2, 0.3));
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

void sky() {
	vec3 d = EYEDIR;
	vec3 p = d * 220.0;
	vec3 cell = floor(p);
	float star = 0.0;
	if (hash(cell) > 1.0 - star_density) {
		vec3 jitter = vec3(hash(cell + 1.7), hash(cell + 3.1), hash(cell + 5.3)) - 0.5;
		vec3 c = cell + 0.5 + jitter * 0.6;
		star = smoothstep(0.5, 0.0, length(p - c)) * (0.4 + 0.6 * hash(cell + 9.1));
	}
	float neb = pow(max(0.0, 1.0 - abs(d.y + 0.2 * sin(d.x * 3.0))), 6.0);
	COLOR = vec3(star) * star_brightness + nebula_color * neb * 0.6;
}
