shader_type sky;

uniform vec3 zenith_color : source_color = vec3(0.08, 0.22, 0.48);
uniform vec3 horizon_color : source_color = vec3(0.62, 0.85, 0.98);
uniform vec3 aurora_color : source_color = vec3(0.34, 0.95, 0.78);
uniform vec3 sun_direction = vec3(-0.35, 0.55, -0.75);

void sky() {
	vec3 dir = normalize(EYEDIR);
	float h = clamp(dir.y * 0.5 + 0.5, 0.0, 1.0);
	vec3 col = mix(horizon_color, zenith_color, smoothstep(0.15, 0.9, h));
	float ribbon = sin(dir.x * 6.0 + TIME * 0.45) * cos(dir.z * 5.0 - TIME * 0.3);
	float aurora = smoothstep(0.15, 0.55, dir.y) * (1.0 - smoothstep(0.55, 0.9, dir.y)) * max(0.0, ribbon);
	col += aurora_color * aurora * 0.45;
	float sun_dot = max(0.0, dot(dir, normalize(sun_direction)));
	col += vec3(1.0, 0.97, 0.88) * pow(sun_dot, 96.0) * 1.1;
	COLOR = col;
}
