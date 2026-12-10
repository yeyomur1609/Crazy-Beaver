shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 leaf_dark : source_color = vec4(0.09, 0.28, 0.12, 1.0);
uniform vec4 leaf_light : source_color = vec4(0.24, 0.56, 0.22, 1.0);
uniform float detail_scale : hint_range(0.1, 8.0) = 1.0;
uniform float wind_speed : hint_range(0.0, 5.0) = 1.25;
uniform float wind_strength : hint_range(0.0, 0.25) = 0.045;
uniform float emission_strength : hint_range(0.0, 1.0) = 0.08;
uniform float roughness : hint_range(0.0, 1.0) = 0.90;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float specular : hint_range(0.0, 1.0) = 0.25;

varying vec3 stable_sample_pos;

float hash2(vec2 p) {
	return fract(sin(dot(p, vec2(41.7, 289.3))) * 15731.743);
}

float value_noise2(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(hash2(i), hash2(i + vec2(1.0, 0.0)), f.x),
		mix(hash2(i + vec2(0.0, 1.0)), hash2(i + vec2(1.0, 1.0)), f.x),
		f.y);
}

void vertex() {
	vec3 local_position = VERTEX;
	// Sample shading coordinates before wind sway so blocks never flicker across texel borders.
	stable_sample_pos = local_position + MODEL_MATRIX[3].xyz * 0.35;

	float height_weight = max(local_position.y + 0.45, 0.0);
	float wind_phase = TIME * wind_speed + MODEL_MATRIX[3].x * 0.7 + MODEL_MATRIX[3].z * 0.42;
	local_position.x += sin(wind_phase + local_position.y * 1.6) * wind_strength * height_weight;
	local_position.z += cos(wind_phase * 0.78 + local_position.x) * (wind_strength * 0.78) * height_weight;
	VERTEX = local_position;
}

void fragment() {
	vec2 p = (stable_sample_pos.xz + vec2(stable_sample_pos.y * 0.45)) * (3.2 * detail_scale);
	float leaf_variation = value_noise2(p);
	float sunlit = smoothstep(0.18, 0.88, leaf_variation);
	ALBEDO = mix(leaf_dark.rgb, leaf_light.rgb, sunlit * 0.78);
	EMISSION = leaf_light.rgb * sunlit * emission_strength;
	ROUGHNESS = roughness;
	METALLIC = metallic;
	SPECULAR = specular;
}
