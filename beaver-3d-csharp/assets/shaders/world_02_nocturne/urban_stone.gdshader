shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 stone_dark : source_color = vec4(0.055, 0.045, 0.085, 1.0);
uniform vec4 stone_light : source_color = vec4(0.22, 0.16, 0.25, 1.0);
uniform float tile_scale = 1.0;

varying vec3 world_position;

float hash_cell(vec2 p) {
	return fract(sin(dot(p, vec2(41.7, 289.3))) * 15731.743);
}

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 tiled = world_position.xz * tile_scale;
	vec2 cell = floor(tiled * 2.5);
	vec2 local = fract(tiled * 2.5);
	float variation = hash_cell(cell);
	float seams = step(0.035, local.x) * step(0.035, local.y);
	float grain = sin((tiled.x + tiled.y * 0.63) * 26.0 + variation * 9.0) * 0.035;
	vec3 stone = mix(stone_dark.rgb, stone_light.rgb, variation * 0.5 + grain);
	ALBEDO = mix(stone_dark.rgb * 0.55, stone, seams);
	ROUGHNESS = 0.88;
	METALLIC = 0.08;
}
