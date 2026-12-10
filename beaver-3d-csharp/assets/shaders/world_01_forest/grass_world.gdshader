shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 grass_base : source_color = vec4(0.20, 0.39, 0.18, 1.0);
uniform vec4 grass_light : source_color = vec4(0.36, 0.55, 0.24, 1.0);
uniform vec4 grass_fleck : source_color = vec4(0.57, 0.62, 0.29, 1.0);
uniform float detail_scale : hint_range(0.1, 8.0) = 1.0;
uniform float fleck_strength : hint_range(0.0, 1.0) = 0.16;
uniform float roughness : hint_range(0.0, 1.0) = 0.94;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float specular : hint_range(0.0, 1.0) = 0.25;

varying vec3 world_position;
varying vec3 world_normal;

float hash_cell(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float value_noise(vec2 p) {
	vec2 cell = floor(p);
	vec2 local = fract(p);
	local = local * local * (3.0 - 2.0 * local);
	float a = hash_cell(cell);
	float b = hash_cell(cell + vec2(1.0, 0.0));
	float c = hash_cell(cell + vec2(0.0, 1.0));
	float d = hash_cell(cell + vec2(1.0, 1.0));
	return mix(mix(a, b, local.x), mix(c, d, local.x), local.y);
}

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 n = abs(world_normal);
	vec3 w = n / max(n.x + n.y + n.z, 0.001);
	vec2 p = (world_position.xz * w.y + world_position.xy * w.z + world_position.zy * w.x) * detail_scale;

	float broad = value_noise(p * 0.32);
	float blades = value_noise(p * 3.4);
	float flecks = smoothstep(0.72, 0.88, value_noise(p * 9.5));
	vec3 color = mix(grass_base.rgb, grass_light.rgb, smoothstep(0.24, 0.78, broad));
	color = mix(color, grass_fleck.rgb, smoothstep(0.58, 0.9, blades) * 0.24);
	color = mix(color, grass_fleck.rgb * 0.76, flecks * fleck_strength);
	ALBEDO = color;
	ROUGHNESS = roughness;
	METALLIC = metallic;
	SPECULAR = specular;
}
