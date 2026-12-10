shader_type sky;

uniform vec3 zenith_color : source_color = vec3(0.08, 0.22, 0.48);
uniform vec3 horizon_color : source_color = vec3(0.58, 0.82, 0.96);
uniform vec3 aurora_color : source_color = vec3(0.32, 0.92, 0.76);
uniform float aurora_strength : hint_range(0.0, 2.0) = 0.38;
uniform float aurora_speed : hint_range(0.0, 4.0) = 0.45;
uniform vec3 sun_direction = vec3(-0.35, 0.55, -0.75);
uniform vec3 sun_color : source_color = vec3(1.0, 0.97, 0.88);
uniform float sun_strength : hint_range(0.0, 3.0) = 1.05;
uniform float sun_sharpness : hint_range(8.0, 512.0) = 96.0;

void sky() {
	vec3 dir = normalize(EYEDIR);
	float h = clamp(dir.y * 0.5 + 0.5, 0.0, 1.0);
	vec3 col = mix(horizon_color, zenith_color, smoothstep(0.15, 0.9, h));

	float t = TIME * aurora_speed;
	float curtain_a = sin(dir.x * 4.5 + dir.z * 2.2 + t);
	float curtain_b = sin(dir.x * 8.5 - dir.z * 3.8 - t * 0.72 + curtain_a * 0.9);
	float ribbon = smoothstep(0.1, 0.95, (curtain_a * 0.45 + curtain_b * 0.55) * 0.5 + 0.5);
	float band_height = smoothstep(0.12, 0.42, dir.y) * (1.0 - smoothstep(0.45, 0.86, dir.y));
	col += aurora_color * ribbon * band_height * aurora_strength;

	float sun_dot = max(0.0, dot(dir, normalize(sun_direction)));
	col += sun_color * pow(sun_dot, sun_sharpness) * sun_strength;
	COLOR = col;
}
