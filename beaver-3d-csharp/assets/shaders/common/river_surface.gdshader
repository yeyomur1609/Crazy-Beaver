shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 river_deep : source_color = vec4(0.05, 0.22, 0.38, 1.0);
uniform vec4 river_shallow : source_color = vec4(0.14, 0.48, 0.65, 1.0);
uniform vec4 shimmer_color : source_color = vec4(0.76, 0.93, 1.0, 1.0);
uniform float wave_scale : hint_range(0.1, 8.0) = 1.0;
uniform float flow_speed : hint_range(0.0, 5.0) = 1.0;
uniform float shimmer_strength : hint_range(0.0, 1.0) = 0.28;
uniform float shimmer_sharpness : hint_range(2.0, 24.0) = 6.5;
uniform float roughness : hint_range(0.0, 1.0) = 0.18;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float specular : hint_range(0.0, 1.0) = 0.72;

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = world_position.xz * wave_scale;
	float t = TIME * flow_speed;
	float wave_a = sin(p.x * 1.6 + p.y * 1.15 + t * 1.25);
	float wave_b = cos(p.x * 0.95 - p.y * 2.1 - t * 0.85);
	float ripples = smoothstep(-0.35, 0.85, wave_a * 0.56 + wave_b * 0.44);

	float glint_wave = sin(p.x * 2.6 + p.y * 1.7 + t * 1.75) * 0.65
		+ cos(p.x * 1.3 - p.y * 2.4 - t * 1.1) * 0.35;
	float shimmer = pow(max(0.0, glint_wave), shimmer_sharpness);

	vec3 color = mix(river_deep.rgb, river_shallow.rgb, ripples * 0.76);
	color += shimmer_color.rgb * shimmer * shimmer_strength;
	ALBEDO = color;
	ROUGHNESS = roughness;
	METALLIC = metallic;
	SPECULAR = specular;
}
