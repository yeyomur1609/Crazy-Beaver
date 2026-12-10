shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;

uniform vec4 glow_color : source_color = vec4(1.0, 0.36, 0.18, 1.0);
uniform float glow_strength : hint_range(0.0, 8.0) = 2.4;

void fragment() {
	float rim = pow(1.0 - abs(NORMAL.z), 2.0);
	ALBEDO = glow_color.rgb;
	EMISSION = glow_color.rgb * glow_strength;
	ALPHA = clamp(0.18 + rim * 0.72, 0.0, 0.9);
}
