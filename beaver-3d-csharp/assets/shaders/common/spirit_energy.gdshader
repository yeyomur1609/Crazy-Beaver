shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;

uniform vec4 energy_color : source_color = vec4(0.54, 0.24, 1.0, 1.0);
uniform float pulse_speed = 2.6;
uniform float opacity : hint_range(0.0, 1.0) = 0.62;

varying vec3 local_position;

void vertex() {
	local_position = VERTEX;
}

void fragment() {
	float bands = 0.5 + 0.5 * sin((local_position.y * 9.0 + local_position.x * 4.0) - TIME * pulse_speed);
	float edge = pow(1.0 - abs(NORMAL.z), 1.8);
	float alpha = clamp((0.18 + bands * 0.34 + edge * 0.52) * opacity, 0.0, 0.9);
	ALBEDO = energy_color.rgb;
	EMISSION = energy_color.rgb * (0.65 + bands * 1.2);
	ALPHA = alpha;
}
