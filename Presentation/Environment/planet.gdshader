shader_type spatial;
// Procedural planet surface (no texture maps exist for these worlds): rocky bodies get fbm terrain shading,
// gas giants get turbulent latitude bands. Driven by the body's colour from the star-system data.

uniform vec3 base_color : source_color = vec3(0.5);
uniform bool gas_giant = false;
uniform float seed = 0.0;

varying vec3 sphere_dir;

// sin-free hash: sin() of large arguments loses precision on GPUs and turned the high octaves into blocky shards
float hash(vec3 p) {
	p = fract((p + seed * 13.7) * vec3(0.1031, 0.1030, 0.0973));
	p += dot(p, p.yxz + 33.33);
	return fract((p.x + p.y) * p.z);
}

float noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
	           mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

float fbm(vec3 p) {
	float v = 0.0, a = 0.5;
	for (int i = 0; i < 6; i++) { v += a * noise(p); p *= 2.03; a *= 0.5; }
	return v;
}

void vertex() { sphere_dir = normalize(VERTEX); } // object space: the pattern turns with the body, not the camera

void fragment() {
	vec3 d = sphere_dir;
	float shade;
	if (gas_giant) {
		float bands = sin((d.y + 0.08 * fbm(d * 4.0)) * 28.0) * 0.5 + 0.5;
		shade = mix(0.72, 1.12, bands) * mix(0.9, 1.05, fbm(d * 9.0));
	} else {
		float h = fbm(d * 3.5);
		shade = mix(0.55, 1.25, smoothstep(0.3, 0.75, h)) * mix(0.85, 1.05, fbm(d * 24.0));
	}
	ALBEDO = base_color * shade;
	ROUGHNESS = gas_giant ? 0.9 : 1.0;
}
