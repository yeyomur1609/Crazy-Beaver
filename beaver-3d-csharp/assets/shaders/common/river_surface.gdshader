shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 river_deep : source_color = vec4(0.065, 0.018, 0.15, 1.0);
uniform vec4 river_shallow : source_color = vec4(0.38, 0.075, 0.46, 1.0);
uniform vec4 shimmer_color : source_color = vec4(1.0, 0.29, 0.11, 1.0);

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = world_position.xz;
	float wave_a = sin(p.x * 2.1 + p.y * 1.4 + TIME * 1.35);
	float wave_b = cos(p.x * 1.2 - p.y * 2.8 - TIME * 0.92);
	float ripples = smoothstep(-0.25, 0.82, wave_a * 0.58 + wave_b * 0.42);
	float shimmer = pow(max(0.0, sin(p.x * 5.0 + p.y * 3.1 + TIME * 2.2)), 18.0);
	vec3 color = mix(river_deep.rgb, river_shallow.rgb, ripples * 0.74);
	color += shimmer_color.rgb * shimmer * 0.42;
	ALBEDO = color;
	ROUGHNESS = 0.18;
	METALLIC = 0.26;
	SPECULAR = 0.72;
}
