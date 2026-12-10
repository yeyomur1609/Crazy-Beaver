shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 metal_dark : source_color = vec4(0.035, 0.027, 0.052, 1.0);
uniform vec4 metal_warm : source_color = vec4(0.38, 0.12, 0.095, 1.0);
uniform float patina_scale = 3.2;

varying vec3 world_position;

float hash_cell(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 cell = floor(world_position.xz * patina_scale);
	float patina = smoothstep(0.28, 0.78, hash_cell(cell));
	float scratches = smoothstep(0.93, 1.0, abs(sin(world_position.y * 51.0 + world_position.x * 8.0)));
	ALBEDO = mix(metal_dark.rgb, metal_warm.rgb, patina * 0.46 + scratches * 0.22);
	METALLIC = 0.76;
	ROUGHNESS = 0.42 + patina * 0.32;
}
