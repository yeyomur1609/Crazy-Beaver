shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 stone_dark : source_color = vec4(0.075, 0.062, 0.11, 1.0);
uniform vec4 stone_light : source_color = vec4(0.23, 0.17, 0.27, 1.0);
uniform float tile_scale : hint_range(0.1, 8.0) = 1.0;
uniform float seam_width : hint_range(0.005, 0.15) = 0.035;
uniform float seam_darkness : hint_range(0.0, 1.0) = 0.42;
uniform float roughness : hint_range(0.0, 1.0) = 0.88;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float specular : hint_range(0.0, 1.0) = 0.35;

varying vec3 world_position;
varying vec3 world_normal;

float hash_cell(vec2 p) {
	return fract(sin(dot(p, vec2(41.7, 289.3))) * 15731.743);
}

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 n = abs(world_normal);
	vec3 w = n / max(n.x + n.y + n.z, 0.001);
	vec2 tiled = (world_position.xz * w.y + world_position.xy * w.z + world_position.zy * w.x) * (tile_scale * 2.5);

	vec2 cell = floor(tiled);
	vec2 local = fract(tiled);
	vec2 edge_dist = min(local, 1.0 - local);
	vec2 aa = max(fwidth(tiled), vec2(0.004));
	float seam_x = smoothstep(seam_width - aa.x, seam_width + aa.x, edge_dist.x);
	float seam_y = smoothstep(seam_width - aa.y, seam_width + aa.y, edge_dist.y);
	float seams = seam_x * seam_y;

	float variation = hash_cell(cell);
	float grain = sin((tiled.x + tiled.y * 0.63) * 8.0 + variation * 7.0) * 0.04;
	float t = clamp(variation * 0.55 + grain, 0.0, 1.0);
	vec3 stone = mix(stone_dark.rgb, stone_light.rgb, t);
	ALBEDO = mix(stone_dark.rgb * (1.0 - seam_darkness), stone, seams);
	ROUGHNESS = roughness;
	METALLIC = metallic;
	SPECULAR = specular;
}
