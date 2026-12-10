shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 bark_dark : source_color = vec4(0.075, 0.035, 0.055, 1.0);
uniform vec4 bark_light : source_color = vec4(0.39, 0.17, 0.12, 1.0);
uniform float grain_scale = 1.0;

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 p = world_position * grain_scale;
	float fibers = sin((p.x * 0.82 + p.y * 0.57) * 21.0 + sin(p.z * 2.7) * 1.4);
	float grain = smoothstep(-0.45, 0.78, fibers);
	float knots = sin(p.z * 5.2 + sin(p.x * 3.0) * 2.0) * 0.5 + 0.5;
	vec3 color = mix(bark_dark.rgb, bark_light.rgb, grain * 0.66 + knots * 0.18);
	ALBEDO = color;
	ROUGHNESS = 0.76;
	METALLIC = 0.08;
}
