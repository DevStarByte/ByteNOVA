// Procedural deep-space sky: hashed point stars plus a sun disc and halo from the first directional light.
shader_type sky;

uniform float star_density : hint_range(0.0, 0.05) = 0.006;
uniform float star_brightness = 4.0;
uniform float grid = 1400.0;

float hash(vec3 p) {
	p = fract(p * vec3(0.1031, 0.1030, 0.0973));
	p += dot(p, p.yxz + 33.33);
	return fract((p.x + p.y) * p.z);
}

void sky() {
	vec3 cell = floor(EYEDIR * grid);
	float star = step(1.0 - star_density, hash(cell));
	float b = hash(cell + 17.0);
	vec3 tint = mix(vec3(0.65, 0.75, 1.0), vec3(1.0, 0.85, 0.7), hash(cell + 41.0));
	vec3 col = star * tint * star_brightness * b * b * b;
	if (LIGHT0_ENABLED) {
		float d = max(dot(EYEDIR, LIGHT0_DIRECTION), 0.0);
		col += LIGHT0_COLOR * (smoothstep(0.9996, 0.9998, d) * 60.0 + pow(d, 600.0) * 0.8);
	}
	COLOR = col;
}
