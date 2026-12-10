shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;

uniform vec4 energy_color : source_color = vec4(0.54, 0.28, 1.0, 1.0);
uniform float pulse_speed : hint_range(0.0, 12.0) = 2.6;
uniform float opacity : hint_range(0.0, 1.0) = 0.62;
uniform float emission_strength : hint_range(0.0, 4.0) = 1.05;
uniform float band_scale : hint_range(0.1, 4.0) = 1.0;
uniform float rim_power : hint_range(0.5, 6.0) = 1.8;

varying vec3 local_position;

void vertex() {
	local_position = VERTEX;
}

void fragment() {
	float band_coord = (local_position.y * 7.5 + local_position.z * 6.5 + local_position.x * 3.5) * band_scale;
	float bands = 0.5 + 0.5 * sin(band_coord - TIME * pulse_speed);
	float fresnel = pow(1.0 - clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0), rim_power);
	float alpha = clamp((0.16 + bands * 0.28 + fresnel * 0.48) * opacity, 0.0, 0.88);
	ALBEDO = energy_color.rgb * 0.22;
	EMISSION = energy_color.rgb * (0.45 + bands * 0.65) * emission_strength;
	ALPHA = alpha;
}
