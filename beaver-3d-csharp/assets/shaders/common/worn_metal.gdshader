shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 metal_dark : source_color = vec4(0.16, 0.17, 0.22, 1.0);
uniform vec4 metal_warm : source_color = vec4(0.38, 0.35, 0.34, 1.0);
uniform float patina_scale : hint_range(0.1, 10.0) = 2.6;
uniform float patina_strength : hint_range(0.0, 1.0) = 0.46;
uniform float scratch_strength : hint_range(0.0, 1.0) = 0.16;
uniform float use_local_space : hint_range(0.0, 1.0) = 0.0;
uniform float roughness : hint_range(0.0, 1.0) = 0.42;
uniform float metallic : hint_range(0.0, 1.0) = 0.72;
uniform float specular : hint_range(0.0, 1.0) = 0.55;

varying vec3 sample_pos;
varying vec3 sample_normal;

float hash2(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float value_noise2(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash2(i);
	float b = hash2(i + vec2(1.0, 0.0));
	float c = hash2(i + vec2(0.0, 1.0));
	float d = hash2(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	sample_pos = mix(wp, VERTEX, use_local_space);
	sample_normal = normalize(mix(wn, NORMAL, use_local_space));
}

void fragment() {
	vec3 n = abs(sample_normal);
	vec3 w = n / max(n.x + n.y + n.z, 0.001);
	vec2 p = sample_pos.xz * patina_scale * w.y
		+ sample_pos.xy * patina_scale * w.z
		+ sample_pos.zy * patina_scale * w.x;

	float patina = smoothstep(0.25, 0.78, value_noise2(p));
	float scratch_wave = abs(sin((p.y * 5.5 + p.x * 2.1)));
	float scratches = smoothstep(0.86, 0.99, scratch_wave);

	float blend = clamp(patina * patina_strength + scratches * scratch_strength, 0.0, 1.0);
	ALBEDO = mix(metal_dark.rgb, metal_warm.rgb, blend);
	METALLIC = metallic;
	ROUGHNESS = clamp(roughness + patina * 0.24, 0.05, 1.0);
	SPECULAR = specular;
}
