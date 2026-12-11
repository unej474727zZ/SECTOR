shader_type canvas_item;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear;

varying vec3 v_col;
varying float v_es_borde;

void vertex() {
	v_col = COLOR.rgb;
	// El outline del Label tiene color casi negro (0.01, 0.01, 0.01), mientras todos los colores de texto tienen suma > 0.5
	v_es_borde = step(COLOR.r + COLOR.g + COLOR.b, 0.06);
}

void fragment() {
	if (COLOR.a <= 0.001) {
		discard;
	}

	// Muestreo regional de 9 puntos para promediar texturas ruidosas (grama, follaje, ladrillo)
	// evitando parpadeos pixel-a-pixel y garantizando contraste nítido y uniforme por letra.
	vec2 dx = vec2(0.028, 0.0);
	vec2 dy = vec2(0.0, 0.022);
	vec3 bg = (
		texture(screen_tex, clamp(SCREEN_UV, vec2(0.002), vec2(0.998))).rgb * 2.0 +
		texture(screen_tex, clamp(SCREEN_UV + dx, vec2(0.002), vec2(0.998))).rgb +
		texture(screen_tex, clamp(SCREEN_UV - dx, vec2(0.002), vec2(0.998))).rgb +
		texture(screen_tex, clamp(SCREEN_UV + dy, vec2(0.002), vec2(0.998))).rgb +
		texture(screen_tex, clamp(SCREEN_UV - dy, vec2(0.002), vec2(0.998))).rgb +
		texture(screen_tex, clamp(SCREEN_UV + dx + dy, vec2(0.002), vec2(0.998))).rgb +
		texture(screen_tex, clamp(SCREEN_UV - dx + dy, vec2(0.002), vec2(0.998))).rgb +
		texture(screen_tex, clamp(SCREEN_UV + dx - dy, vec2(0.002), vec2(0.998))).rgb +
		texture(screen_tex, clamp(SCREEN_UV - dx - dy, vec2(0.002), vec2(0.998))).rgb
	) * 0.1;

	float bg_luma = dot(bg, vec3(0.299, 0.587, 0.114));
	// Umbral firme en 0.58:
	// - Sobre cielo/pared blanca (>= 0.58): tinta ultra oscura de alto contraste + borde blanco puro.
	// - Sobre asfalto/noche/grama verde (< 0.58): letra brillante viva + borde negro puro (sin zona gris borrosa!).
	float es_claro = step(0.58, bg_luma);

	if (v_es_borde > 0.5) {
		vec3 borde = mix(vec3(0.01, 0.01, 0.02), vec3(0.99, 0.99, 1.0), es_claro);
		// Conservar el alpha anti-aliased real del glifo (NUNCA forzar max(COLOR.a, 0.98) o crea bloques sólidos!)
		COLOR = vec4(borde, COLOR.a);
	} else {
		// Tinta clara para fondos oscuros o verdes: si el fondo es muy verde (grama), potenciar contraste cálido/blanco
		float es_grama = smoothstep(0.10, 0.24, bg.g - max(bg.r, bg.b));
		vec3 tinta_clara = mix(v_col, vec3(1.0, 0.97, 0.36), es_grama * 0.45 * step(0.85, v_col.r));

		// Tinta oscura cromática para fondos muy claros (cielo, nubes, paredes blancas)
		vec3 tinta_oscura = vec3(0.02, 0.03, 0.09);
		if (v_col.r > 0.85 && v_col.g > 0.85 && v_col.b < 0.45) {
			tinta_oscura = vec3(0.58, 0.02, 0.08);
		} else if (v_col.r > 0.8 && v_col.g < 0.65) {
			tinta_oscura = vec3(0.58, 0.03, 0.03);
		} else if (v_col.b > 0.78 && v_col.r < 0.75) {
			tinta_oscura = vec3(0.02, 0.16, 0.48);
		} else if (v_col.g > 0.82 && v_col.r < 0.60) {
			tinta_oscura = vec3(0.02, 0.24, 0.08);
		}
		vec3 texto = mix(tinta_clara, tinta_oscura, es_claro);
		COLOR = vec4(texto, COLOR.a);
	}
}
