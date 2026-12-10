shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 leaf_dark : source_color = vec4(0.075, 0.035, 0.12, 1.0);
uniform vec4 leaf_light : source_color = vec4(0.36, 0.11, 0.24, 1.0);

varying vec3 world_position;

float hash_cell(vec2 p) {
	return fract(sin(dot(p, vec2(41.7, 289.3))) * 15731.743);
}

void vertex() {
	vec3 local_position = VERTEX;
	float height_weight = max(local_position.y + 0.45, 0.0);
	float wind = TIME * 1.25 + MODEL_MATRIX[3].x * 0.7 + MODEL_MATRIX[3].z * 0.42;
	local_position.x += sin(wind + local_position.y * 1.6) * 0.045 * height_weight;
	local_position.z += cos(wind * 0.78 + local_position.x) * 0.035 * height_weight;
	VERTEX = local_position;
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 cell = floor(world_position.xz * 5.0);
	float leaf_variation = hash_cell(cell);
	float sunlit = smoothstep(0.15, 0.9, leaf_variation);
	ALBEDO = mix(leaf_dark.rgb, leaf_light.rgb, sunlit * 0.72);
	EMISSION = leaf_light.rgb * sunlit * 0.14;
	ROUGHNESS = 0.92;
}
