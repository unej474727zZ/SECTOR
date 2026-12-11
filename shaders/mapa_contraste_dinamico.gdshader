shader_type canvas_item;

// Contraste dinámico píxel a píxel para el Mapa Táctico y Minimapa Holográfico:
// Lee el fondo real detrás de cada línea, edificio, icono y letra y adapta color,
// opacidad y contorno (halo oscuro sobre fondo oscuro, halo blanco sobre fondo claro)
// para garantizar legibilidad total sobre cielo, acera clara, asfalto oscuro y fachadas.
uniform sampler2D screen_tex : hint_screen_texture, filter_linear;

varying vec3 v_col;
varying float v_alpha;
varying float v_es_borde;

void vertex() {
	v_col = COLOR.rgb;
	v_alpha = COLOR.a;
	// Color centinela casi negro (0.01, 0.01, 0.01) usado para contornos de texto e íconos
	v_es_borde = step(COLOR.r + COLOR.g + COLOR.b, 0.06);
}

void fragment() {
	if (COLOR.a <= 0.002) {
		discard;
	}

	// Muestreo en cruz compacta para reaccionar justo en el borde entre acera clara y asfalto oscuro
	vec2 uv0 = clamp(SCREEN_UV, vec2(0.002), vec2(0.998));
	vec2 uv1 = clamp(SCREEN_UV + vec2(0.007, 0.0), vec2(0.002), vec2(0.998));
	vec2 uv2 = clamp(SCREEN_UV + vec2(-0.007, 0.0), vec2(0.002), vec2(0.998));
	vec2 uv3 = clamp(SCREEN_UV + vec2(0.0, 0.011), vec2(0.002), vec2(0.998));
	vec2 uv4 = clamp(SCREEN_UV + vec2(0.0, -0.011), vec2(0.002), vec2(0.998));

	vec3 bg = (
		texture(screen_tex, uv0).rgb * 0.36 +
		texture(screen_tex, uv1).rgb * 0.16 +
		texture(screen_tex, uv2).rgb * 0.16 +
		texture(screen_tex, uv3).rgb * 0.16 +
		texture(screen_tex, uv4).rgb * 0.16
	);

	float bg_luma = dot(bg, vec3(0.299, 0.587, 0.114));

	if (v_es_borde > 0.5) {
		float es_claro_borde = smoothstep(0.42, 0.54, bg_luma);
		vec3 borde = mix(vec3(0.01, 0.02, 0.05), vec3(0.99, 0.99, 1.00), es_claro_borde);
		COLOR = vec4(borde, clamp(COLOR.a * 0.95, 0.0, 1.0));
	} else {
		// Paleta dual por categoría semántica: luminosa sobre fondo oscuro, tinta profunda sobre fondo claro
		vec3 col_claro = clamp(v_col * 1.05, vec3(0.0), vec3(1.0));
		vec3 col_oscuro = vec3(0.03, 0.06, 0.16);

		bool es_amarillo = (v_col.r > 0.80 && v_col.g > 0.70 && v_col.b < 0.68);
		bool es_rojo = (v_col.r > 0.80 && v_col.g < 0.58 && v_col.b < 0.45);
		bool es_verde = (v_col.g > 0.78 && v_col.r < 0.55 && v_col.b < 0.75);
		bool es_cian = (v_col.b > 0.78 && v_col.r < 0.55);

		if (es_amarillo) {
			// Landmarks, Norte, T-72: dorado vivo en oscuro -> vino/ámbar intenso en claro
			col_claro = vec3(1.00, 0.94, 0.38);
			col_oscuro = vec3(0.60, 0.10, 0.02);
		} else if (es_rojo) {
			// Hostiles, edificios derrumbados: rojo neón en oscuro -> carmesí oscuro en claro
			col_claro = vec3(1.00, 0.26, 0.22);
			col_oscuro = vec3(0.70, 0.01, 0.05);
		} else if (es_verde) {
			// Tu Esquina / Home: verde neón en oscuro -> verde esmeralda profundo en claro
			col_claro = vec3(0.28, 1.00, 0.56);
			col_oscuro = vec3(0.01, 0.38, 0.12);
		} else if (es_cian) {
			// Motos / bando azul: cian eléctrico en oscuro -> azul cobalto profundo en claro
			col_claro = vec3(0.26, 0.93, 1.00);
			col_oscuro = vec3(0.01, 0.18, 0.64);
		} else {
			// Calles, edificios, grilla, jugador, encabezados: blanco hielo en oscuro -> azul marino casi negro en claro
			col_claro = vec3(0.96, 0.99, 1.00);
			col_oscuro = vec3(0.03, 0.06, 0.16);
		}

		// Sesgo por contraste cromático real para evitar perder contraste en tonos intermedios o fachadas de color
		float dist_oscuro = length(col_oscuro - bg);
		float dist_claro = length(col_claro - bg);
		float sesgo = clamp((dist_oscuro - dist_claro) * 0.24, -0.14, 0.14);
		float es_claro = smoothstep(0.43, 0.53, bg_luma + sesgo);

		vec3 final_rgb = mix(col_claro, col_oscuro, es_claro);

		// Refuerzo de opacidad para líneas finas sobre superficies muy iluminadas (acera/cielo)
		float alpha_out = COLOR.a;
		if (v_alpha >= 0.20 && v_alpha < 0.92) {
			alpha_out = clamp(COLOR.a * mix(1.06, 1.38, es_claro), 0.0, 0.96);
		} else if (v_alpha < 0.20) {
			alpha_out = clamp(COLOR.a * mix(1.00, 1.45, es_claro), 0.0, 0.34);
		}

		COLOR = vec4(final_rgb, alpha_out);
	}
}
