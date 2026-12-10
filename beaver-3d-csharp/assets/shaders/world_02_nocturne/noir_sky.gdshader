shader_type sky;

uniform vec3 zenith_color : source_color = vec3(0.018, 0.012, 0.055);
uniform vec3 horizon_color : source_color = vec3(0.24, 0.055, 0.12);
uniform vec3 moon_color : source_color = vec3(1.0, 0.58, 0.31);
uniform vec3 moon_direction = vec3(-0.2, 0.48, -0.85);
uniform float moon_radius = 0.16;
uniform float star_intensity = 0.7;

float hash_cell(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void sky() {
	vec3 direction = normalize(EYEDIR);
	float height = clamp(direction.y * 0.5 + 0.5, 0.0, 1.0);
	vec3 color = mix(horizon_color, zenith_color, smoothstep(0.0, 0.82, height));
	color += vec3(0.12, 0.018, 0.055) * exp(-abs(direction.y + 0.08) * 8.0);

	vec2 star_cell = floor(direction.xz * 420.0);
	float star = step(0.9978, hash_cell(star_cell)) * smoothstep(0.03, 0.42, direction.y);
	color += vec3(0.56, 0.54, 0.78) * star * star_intensity;

	vec3 moon_dir = normalize(moon_direction);
	float moon_dot = dot(direction, moon_dir);
	float moon_disk = smoothstep(cos(moon_radius + 0.009), cos(moon_radius - 0.009), moon_dot);
	vec3 moon_right = normalize(cross(moon_dir, vec3(0.0, 1.0, 0.0)));
	vec3 moon_up = normalize(cross(moon_right, moon_dir));
	vec2 moon_uv = vec2(dot(direction, moon_right), dot(direction, moon_up)) / sin(moon_radius);
	float crater_a = 1.0 - smoothstep(0.095, 0.10, length(moon_uv - vec2(-0.34, 0.27)));
	float crater_b = 1.0 - smoothstep(0.07, 0.075, length(moon_uv - vec2(0.24, -0.42)));
	float crater_c = 1.0 - smoothstep(0.05, 0.055, length(moon_uv - vec2(0.4, 0.18)));
	vec3 lunar_surface = moon_color * (1.0 - 0.14 * max(max(crater_a, crater_b), crater_c));
	float crescent_cut = smoothstep(cos(moon_radius + 0.03), cos(moon_radius - 0.03), dot(direction, normalize(moon_dir + moon_right * 0.24)));
	float crescent = moon_disk * (1.0 - crescent_cut);
	color = mix(color, lunar_surface, moon_disk * (1.0 - crescent_cut * 0.82));
	color += moon_color * crescent * 0.55;

	float halo = exp(-max(0.0, 1.0 - moon_dot) * 180.0) * 0.35;
	color += moon_color * halo;
	COLOR = color;
}
