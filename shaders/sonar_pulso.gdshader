shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;

uniform float progreso : hint_range(0.0, 1.0) = 0.0;
uniform float radio_max = 135.0;
uniform vec4 color_onda : source_color = vec4(0.18, 0.88, 1.0, 1.0);

varying vec3 v_local;

void vertex() {
	v_local = VERTEX;
}

void fragment() {
	float dist = length(v_local.xz);
	float radio_actual = max(0.5, progreso * radio_max);
	float grosor = mix(3.2, 6.8, progreso);

	// Anillo principal luminoso en el frente de onda
	float d_borde = abs(dist - radio_actual);
	float anillo = smoothstep(grosor, 0.0, d_borde);

	// Estela interior decreciente detrás del frente de onda
	float dentro = step(dist, radio_actual) * smoothstep(max(0.0, radio_actual - grosor * 5.2), radio_actual, dist);

	// Cuadrícula holográfica táctica sobre las calles dentro de la estela
	vec2 g = abs(fract(v_local.xz * 0.125 - 0.5) - 0.5) / 0.045;
	float grid = 1.0 - min(min(g.x, g.y), 1.0);

	float fade_final = 1.0 - smoothstep(0.76, 1.0, progreso);
	float alpha = (anillo * 0.85 + dentro * (0.14 + grid * 0.24)) * fade_final;
	if (alpha < 0.01) {
		discard;
	}

	vec3 col = mix(color_onda.rgb, vec3(0.82, 0.98, 1.0), anillo * 0.55);
	ALBEDO = col * alpha;
	ALPHA = alpha;
}
