shader_type sky;

uniform vec3 zenith_color : source_color = vec3(0.018, 0.012, 0.055);
uniform vec3 horizon_color : source_color = vec3(0.24, 0.055, 0.12);
uniform vec3 horizon_glow_color : source_color = vec3(0.12, 0.018, 0.055);
uniform vec3 moon_color : source_color = vec3(1.0, 0.58, 0.31);
uniform vec3 moon_direction = vec3(-0.2, 0.48, -0.85);
uniform float moon_radius : hint_range(0.02, 0.4) = 0.16;
uniform float moon_halo_strength : hint_range(0.0, 1.5) = 0.35;
uniform float star_intensity : hint_range(0.0, 2.0) = 0.7;
uniform float star_twinkle_speed : hint_range(0.0, 5.0) = 1.2;

float hash3(vec3 p) {
	return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453);
}

void sky() {
	vec3 direction = normalize(EYEDIR);
	float height = clamp(direction.y * 0.5 + 0.5, 0.0, 1.0);
	vec3 color = mix(horizon_color, zenith_color, smoothstep(0.0, 0.82, height));
	color += horizon_glow_color * exp(-abs(direction.y + 0.08) * 8.0);

	// 3D isotropic star lattice avoids pole pinching and horizon stretching.
	vec3 star_grid = direction * 185.0;
	vec3 star_cell = floor(star_grid);
	vec3 star_local = fract(star_grid) - vec3(0.5);
	float cell_rand = hash3(star_cell);
	float is_star = smoothstep(0.992, 0.999, cell_rand);
	float point_shape = 1.0 - smoothstep(0.08, 0.34, length(star_local));
	float twinkle = 0.75 + 0.25 * sin(TIME * star_twinkle_speed + cell_rand * 42.0);
	float sky_mask = smoothstep(0.04, 0.38, direction.y);
	float star = is_star * point_shape * twinkle * sky_mask;

	vec3 moon_dir = normalize(moon_direction);
	float moon_dot = dot(direction, moon_dir);
	float moon_disk = smoothstep(cos(moon_radius + 0.009), cos(moon_radius - 0.009), moon_dot);

	// Hide stars across the moon silhouette, including the dark half of the crescent.
	color += vec3(0.62, 0.60, 0.84) * star * star_intensity * (1.0 - moon_disk);

	vec3 ref_up = abs(moon_dir.y) > 0.98 ? vec3(0.0, 0.0, 1.0) : vec3(0.0, 1.0, 0.0);
	vec3 moon_right = normalize(cross(moon_dir, ref_up));
	vec3 moon_up = normalize(cross(moon_right, moon_dir));
	vec2 moon_uv = vec2(dot(direction, moon_right), dot(direction, moon_up)) / max(sin(moon_radius), 0.01);
	float crater_a = 1.0 - smoothstep(0.085, 0.115, length(moon_uv - vec2(-0.34, 0.27)));
	float crater_b = 1.0 - smoothstep(0.06, 0.085, length(moon_uv - vec2(0.24, -0.42)));
	float crater_c = 1.0 - smoothstep(0.045, 0.065, length(moon_uv - vec2(0.4, 0.18)));
	vec3 lunar_surface = moon_color * (1.0 - 0.14 * max(max(crater_a, crater_b), crater_c));
	float crescent_cut = smoothstep(cos(moon_radius + 0.03), cos(moon_radius - 0.03), dot(direction, normalize(moon_dir + moon_right * 0.24)));
	float crescent = moon_disk * (1.0 - crescent_cut);
	color = mix(color, lunar_surface, moon_disk * (1.0 - crescent_cut * 0.82));
	color += moon_color * crescent * 0.45;

	float halo = exp(-max(0.0, 1.0 - moon_dot) * 180.0) * moon_halo_strength;
	color += moon_color * halo;
	COLOR = color;
}
