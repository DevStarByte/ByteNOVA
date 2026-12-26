shader_type spatial;
// One surface for every built part (ships, stations, props): painted or bare metal with plate seams, fasteners, worn
// rounded edges, scratches and grime, all in object space so it stays put on moving hulls.
// Edges come from the mesh itself: an unsubdivided BoxMesh has vertices only at its corners, so abs(VERTEX) is its half size.

uniform vec3 base_color : source_color = vec3(0.5);
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float roughness : hint_range(0.0, 1.0) = 0.5;
uniform bool round_part = false;      // CylinderMesh (axis Y) instead of BoxMesh
uniform bool free_form = false;       // any other mesh: no edge rounding (model the chamfers)
uniform vec2 plate_m = vec2(0.0);     // plate size, m (0 = no seams)
uniform float seam_m = 0.006;
uniform bool fasteners = false;
uniform float bevel_m = 0.012;
uniform float wear : hint_range(0.0, 1.0) = 0.4;   // paint gone from edges and scratches
uniform float grime : hint_range(0.0, 1.0) = 0.4;
uniform vec3 bare_color : source_color = vec3(0.55, 0.56, 0.57);
uniform sampler2D scratch_map : hint_default_black, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D grime_map : hint_default_white, repeat_enable, filter_linear_mipmap_anisotropic;
// Optional tiled material (tread plate, fabric, solar cells); its colour is multiplied with base_color.
uniform float map_m = 0.0;            // tile size, m (0 = unused)
uniform float map_depth = 1.0;
uniform sampler2D map_color : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D map_normal : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D map_rough : hint_default_white, repeat_enable, filter_linear_mipmap_anisotropic;

varying vec3 pos;
varying vec3 obj_normal;
varying flat vec3 half_size;

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

void vertex() {
	pos = VERTEX;
	obj_normal = NORMAL;
	half_size = abs(VERTEX);
}

void fragment() {
	vec3 n = normalize(obj_normal);
	vec3 an = abs(n);
	vec3 ax, bx;       // surface axes in object space
	vec2 uv, h;        // position on the face and the face's half size, m
	bool side = false;
	if (round_part) {
		side = an.y < 0.7;
		if (side) {
			float r = max(length(pos.xz), 0.001);
			ax = normalize(vec3(n.z, 0.0, -n.x));
			bx = vec3(0.0, 1.0, 0.0);
			uv = vec2(atan(pos.x, pos.z) * r, pos.y);
			h = vec2(1e4, half_size.y);
		} else {
			ax = vec3(1.0, 0.0, 0.0); bx = vec3(0.0, 0.0, 1.0);
			uv = pos.xz; h = vec2(1e4);
		}
	} else if (an.x > an.y && an.x > an.z) {
		ax = vec3(0.0, 0.0, 1.0); bx = vec3(0.0, 1.0, 0.0); uv = pos.zy; h = half_size.zy;
	} else if (an.y > an.z) {
		ax = vec3(1.0, 0.0, 0.0); bx = vec3(0.0, 0.0, 1.0); uv = pos.xz; h = half_size.xz;
	} else {
		ax = vec3(1.0, 0.0, 0.0); bx = vec3(0.0, 1.0, 0.0); uv = pos.xy; h = half_size.xy;
	}
	if (free_form) h = vec2(1e4);
	// Different parts get different scratches and grime.
	vec2 seed = round_part || free_form ? vec2(0.0) : vec2(hash(floor(half_size.xy * 97.0)), hash(floor(half_size.zx * 89.0))) * 7.0;
	float px = max(length(dFdx(pos)), length(dFdy(pos))); // metres per pixel: fine detail fades before it can shimmer

	vec2 tilt = vec2(0.0);
	// Rounded edge
	vec2 edge = h - abs(uv);
	float bevel = min(bevel_m, 0.35 * min(h.x, h.y));
	vec2 round_off = clamp(1.0 - edge / max(bevel, 1e-4), 0.0, 1.0);
	tilt += sign(uv) * round_off * round_off * 0.9 * (1.0 - smoothstep(0.5, 2.0, px / max(bevel, 1e-4)));
	float edge_d = min(edge.x, edge.y);

	float grime_a = texture(grime_map, (uv + seed) * 0.43).r;
	float grime_b = texture(grime_map, (uv + seed.yx) * 0.083).r;
	float scratch = texture(scratch_map, (uv + seed) * 0.9).r;

	// Plate seams: rows with shifted joints, some plates split in two
	float seam = 0.0, plate_tone = 0.0, bolt = 0.0;
	if (plate_m.x > 0.0) {
		vec2 g = uv / plate_m + 0.5;
		float row = floor(g.y);
		g.x += floor(hash(vec2(row, 3.7)) * 4.0) * 0.25;
		vec2 cell = floor(g);
		vec2 size = plate_m;
		vec2 f = fract(g);
		if (hash(cell + 11.3) > 0.62) { cell.x += 0.5 * floor(f.x * 2.0); f.x = fract(f.x * 2.0); size.x *= 0.5; }
		vec2 d2 = min(f, 1.0 - f) * size;
		float d = min(d2.x, d2.y);
		float w = max(seam_m, px * 0.7);
		float strength = clamp(seam_m / w, 0.0, 1.0);
		seam = (1.0 - smoothstep(w * 0.5, w, d)) * strength;
		vec2 lip = (1.0 - smoothstep(vec2(w), vec2(w * 2.5), d2)) * sign(f - 0.5);
		tilt += lip * 0.35 * strength;
		plate_tone = hash(cell + 5.1) - 0.5;
		if (fasteners && px < 0.01) {
			vec2 from_edge = d2 - 0.035;                              // a row of bolts 35 mm inside the seam
			vec2 along = (fract((f * size) / 0.18) - 0.5) * 0.18;
			vec2 b1 = vec2(from_edge.x, along.y), b2 = vec2(along.x, from_edge.y);
			vec2 b = dot(b1, b1) < dot(b2, b2) ? b1 : b2;
			float r = length(b);
			float fade = 1.0 - smoothstep(0.003, 0.01, px);
			bolt = (1.0 - smoothstep(0.007, 0.007 + max(px, 0.001), r)) * fade;
			seam = max(seam, (1.0 - smoothstep(0.0, 0.002 + px, abs(r - 0.009))) * 0.6 * fade);
		}
	}

	vec3 color = base_color * (1.0 + plate_tone * 0.14);
	float rough = roughness + plate_tone * 0.08;
	if (map_m > 0.0) {
		vec2 m = uv / map_m;
		color *= texture(map_color, m).rgb;
		rough *= texture(map_rough, m).r;
		vec2 t = texture(map_normal, m).xy * 2.0 - 1.0;
		tilt += vec2(t.x, -t.y) * map_depth;
	}

	// Paint worn through to bare metal on edges, bolts and scratches
	float chip = (1.0 - smoothstep(0.0, bevel_m * (0.6 + 2.2 * grime_a), edge_d)) * step(0.0001, bevel_m);
	chip *= smoothstep(0.42, 0.62, grime_a + wear * 0.35);
	float bare = clamp(max(chip, max(scratch * smoothstep(0.35, 0.7, grime_b) * 0.9, bolt * 0.6)) * wear * 1.6, 0.0, 1.0);
	color = mix(color, bare_color, bare);
	float metal = mix(metallic, 1.0, bare);
	rough = mix(rough, 0.38, bare);

	// Dirt collects by seams and in broad stains; it dulls the surface
	float stain = smoothstep(0.50, 0.12, grime_a * 0.55 + grime_b * 0.45);
	float dirt = clamp(stain * 0.75 + (1.0 - smoothstep(0.0, 0.10, edge_d)) * 0.25, 0.0, 1.0) * grime * (1.0 - bare);
	color *= 1.0 - dirt * 0.55;
	metal *= 1.0 - dirt * 0.5;
	rough = mix(rough, 0.85, dirt * 0.6) + (grime_a - 0.4) * 0.16;

	color *= 1.0 - seam * 0.75;
	ALBEDO = color;
	METALLIC = metal * (1.0 - seam);
	ROUGHNESS = clamp(rough, 0.08, 1.0);
	AO = 1.0 - seam * 0.7;
	AO_LIGHT_AFFECT = 0.5;
	vec3 bent = normalize(n + ax * tilt.x + bx * tilt.y);
	NORMAL = normalize((VIEW_MATRIX * (MODEL_MATRIX * vec4(bent, 0.0))).xyz);
}
