// Shield impact: a bright core at the hit direction plus a ring expanding over the shield ellipsoid, fading out.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;

uniform vec3 hit_dir = vec3(0.0, 0.0, -1.0); // model space (unit sphere before scaling)
uniform float progress : hint_range(0.0, 1.0) = 1.0;
uniform vec4 tint : source_color = vec4(0.35, 0.7, 1.0, 1.0);

varying vec3 local_dir;

void vertex() {
	local_dir = normalize(VERTEX);
}

void fragment() {
	float angle = acos(clamp(dot(normalize(local_dir), normalize(hit_dir)), -1.0, 1.0));
	float fade = 1.0 - progress;
	float ring = 1.0 - smoothstep(0.0, 0.22, abs(angle - progress * 2.4));
	float core = (1.0 - smoothstep(0.0, 0.55, angle)) * fade;
	float rim = pow(1.0 - abs(dot(NORMAL, VIEW)), 3.0);
	ALBEDO = tint.rgb * 2.0;
	ALPHA = clamp((ring * 0.7 + core) * fade + rim * 0.2 * fade, 0.0, 1.0);
}
