shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;

uniform vec4 glow_color : source_color = vec4(1.0, 0.54, 0.28, 1.0);
uniform float glow_strength : hint_range(0.0, 8.0) = 1.8;
uniform float opacity : hint_range(0.0, 1.0) = 0.88;
uniform float pulse_speed : hint_range(0.0, 10.0) = 1.6;
uniform float pulse_amount : hint_range(0.0, 0.5) = 0.12;
uniform float rim_power : hint_range(0.5, 6.0) = 2.0;

void fragment() {
	float fresnel = pow(1.0 - clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0), rim_power);
	float pulse = 1.0 + sin(TIME * pulse_speed) * pulse_amount;
	ALBEDO = glow_color.rgb * 0.25;
	EMISSION = glow_color.rgb * glow_strength * pulse;
	ALPHA = clamp((0.20 + fresnel * 0.68) * opacity, 0.0, 0.9);
}
