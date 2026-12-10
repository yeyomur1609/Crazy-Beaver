shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 ice_deep : source_color = vec4(0.32, 0.62, 0.86, 1.0);
uniform vec4 ice_highlight : source_color = vec4(0.80, 0.93, 0.99, 1.0);
uniform float crystal_scale : hint_range(0.1, 8.0) = 1.4;
uniform float streak_strength : hint_range(0.0, 1.0) = 0.36;
uniform float emission_strength : hint_range(0.0, 1.0) = 0.05;
uniform float roughness : hint_range(0.0, 1.0) = 0.22;
uniform float metallic : hint_range(0.0, 1.0) = 0.04;
uniform float specular : hint_range(0.0, 1.0) = 0.68;

varying vec3 world_position;
varying vec3 world_normal;

float hash_cell(vec2 p) {
	return fract(sin(dot(p, vec2(41.7, 289.3))) * 15731.743);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(hash_cell(i), hash_cell(i + vec2(1.0, 0.0)), f.x),
		mix(hash_cell(i + vec2(0.0, 1.0)), hash_cell(i + vec2(1.0, 1.0)), f.x),
		f.y);
}

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 n = abs(world_normal);
	vec3 w = n / max(n.x + n.y + n.z, 0.001);
	vec2 p = (world_position.xz * w.y + world_position.xy * w.z + world_position.zy * w.x) * crystal_scale;

	float facet = value_noise(p * 1.8);
	float streak = smoothstep(0.62, 0.96, sin(p.x * 2.8 + p.y * 1.7 + facet * 4.0) * 0.5 + 0.5);
	float blend = clamp(facet * 0.42 + streak * streak_strength, 0.0, 1.0);
	ALBEDO = mix(ice_deep.rgb, ice_highlight.rgb, blend);
	EMISSION = ice_highlight.rgb * streak * emission_strength;
	ROUGHNESS = roughness;
	METALLIC = metallic;
	SPECULAR = specular;
}
