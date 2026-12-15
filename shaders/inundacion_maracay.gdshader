shader_type spatial;
render_mode cull_disabled, depth_draw_never, blend_mix, diffuse_lambert, specular_schlick_ggx;

// Shader de inundación urbana dinámica adaptado al relieve real de Maracay (1 draw call, sin screen_texture blit)
uniform sampler2D tex_ruido : filter_linear, repeat_enable;
uniform float tiempo = 0.0;
uniform float nivel : hint_range(0.0, 1.0) = 0.0;
uniform float altura_extra = 0.0;
uniform float flash_relampago : hint_range(0.0, 1.0) = 0.0;
uniform vec3 color_agua : source_color = vec3(0.14, 0.22, 0.26);
uniform vec3 color_cielo : source_color = vec3(0.42, 0.50, 0.58);

varying vec3 v_world_pos;
varying vec2 v_local_xz;

void vertex() {
	VERTEX.y += altura_extra;
	v_local_xz = VERTEX.xz;
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float dist_r = length(v_local_xz);
	float borde_fade = 1.0 - smoothstep(42.0, 62.0, dist_r);

	// Doble capa de ondas y corriente de agua turbia por la avenida + anillos de lluvia
	vec2 uv1 = v_world_pos.xz * 0.11 + vec2(tiempo * 0.13, tiempo * 0.08);
	vec2 uv2 = v_world_pos.xz * 0.22 - vec2(tiempo * 0.09, -tiempo * 0.12);
	float w1 = texture(tex_ruido, uv1).r;
	float w2 = texture(tex_ruido, uv2).r;
	float onda = w1 * 0.56 + w2 * 0.44;

	// Espuma blanca visible en crestas y corriente sobre el asfalto
	float espuma = smoothstep(0.56, 0.80, onda) * 0.58;
	vec3 col = mix(color_agua, color_cielo, 0.36 + onda * 0.34);
	col += vec3(0.78, 0.86, 0.94) * espuma;
	col = mix(col, vec3(0.84, 0.92, 1.0), flash_relampago * (0.38 + onda * 0.30));

	ALBEDO = col;
	ROUGHNESS = mix(0.14, 0.04, onda);
	METALLIC = 0.16;
	ALPHA = clamp((0.64 + onda * 0.26) * nivel * borde_fade, 0.0, 0.86);
}
