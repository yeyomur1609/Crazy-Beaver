shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec4 ice_deep : source_color = vec4(0.35, 0.66, 0.90, 1.0);
uniform vec4 ice_highlight : source_color = vec4(0.84, 0.96, 1.0, 1.0);
uniform float crystal_scale = 1.4;

varying vec3 world_position;

float hash_cell(vec2 p) {
	return fract(sin(dot(p, vec2(41.7, 289.3))) * 15731.743);
}

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = world_position.xz * crystal_scale;
	vec2 cell = floor(p * 2.2);
	float facet = hash_cell(cell);
	float streak = smoothstep(0.65, 0.98, sin(p.x * 3.5 + p.y * 2.0 + facet * 6.28) * 0.5 + 0.5);
	ALBEDO = mix(ice_deep.rgb, ice_highlight.rgb, facet * 0.35 + streak * 0.5);
	EMISSION = ice_highlight.rgb * streak * 0.08;
	ROUGHNESS = 0.14;
	METALLIC = 0.12;
	SPECULAR = 0.85;
}
