shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 bark_dark : source_color = vec4(0.24, 0.13, 0.07, 1.0);
uniform vec4 bark_light : source_color = vec4(0.50, 0.30, 0.15, 1.0);
uniform float grain_scale : hint_range(0.1, 8.0) = 1.0;
uniform float knot_strength : hint_range(0.0, 1.0) = 0.18;
uniform float use_local_space : hint_range(0.0, 1.0) = 0.0;
uniform float roughness : hint_range(0.0, 1.0) = 0.86;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float specular : hint_range(0.0, 1.0) = 0.35;

varying vec3 sample_pos;

void vertex() {
	vec3 world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	sample_pos = mix(world_pos, VERTEX, use_local_space);
}

void fragment() {
	vec3 p = sample_pos * grain_scale;
	float warp = sin(p.z * 2.2 + p.y * 0.8) * 1.1;
	float fiber_coord = (p.x * 0.82 + p.y * 0.57) * 10.5 + warp;
	float fw = max(fwidth(fiber_coord), 0.05);
	float grain = smoothstep(-0.45 - fw, 0.75 + fw, sin(fiber_coord));
	float knots = sin(p.z * 4.4 + sin(p.x * 2.4) * 1.6) * 0.5 + 0.5;
	float blend = clamp(grain * 0.68 + knots * knot_strength, 0.0, 1.0);
	ALBEDO = mix(bark_dark.rgb, bark_light.rgb, blend);
	ROUGHNESS = roughness;
	METALLIC = metallic;
	SPECULAR = specular;
}
