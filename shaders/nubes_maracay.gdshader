shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;

uniform sampler2D tex_nubes : filter_linear, repeat_enable;
uniform float cobertura : hint_range(0.0, 1.0) = 0.28;
uniform float tiempo = 0.0;
uniform float velocidad_viento = 0.008;
uniform vec3 color_luz : source_color = vec3(0.98, 0.98, 1.0);
uniform vec3 color_sombra : source_color = vec3(0.62, 0.68, 0.78);
uniform float opacidad_max : hint_range(0.0, 1.0) = 0.86;

varying vec3 v_local_pos;

void vertex() {
	v_local_pos = VERTEX;
}

void fragment() {
	float dist = length(v_local_pos.xz) / 680.0;
	float borde_fade = 1.0 - smoothstep(0.42, 0.96, dist);

	// 2 lecturas de textura procedural seamless (20x más rápido que FBM por píxel en GPU móvil)
	vec2 drift = vec2(tiempo * velocidad_viento, tiempo * velocidad_viento * 0.42);
	vec2 uv1 = v_local_pos.xz * 0.00115 + drift;
	vec2 uv2 = v_local_pos.xz * 0.00245 - drift * 0.55 + vec2(0.37, 0.61);

	float n1 = texture(tex_nubes, uv1).r;
	float n2 = texture(tex_nubes, uv2).r;
	float forma = n1 * 0.65 + n2 * 0.35;

	float umbral = mix(0.80, 0.24, clamp(cobertura, 0.0, 1.0));
	float densidad = smoothstep(umbral, umbral + 0.22, forma);
	float volumen = smoothstep(umbral, umbral + 0.38, forma);

	ALBEDO = mix(color_luz, color_sombra, volumen * 0.62);
	ALPHA = densidad * borde_fade * opacidad_max * smoothstep(0.03, 0.14, cobertura + 0.03);
}
