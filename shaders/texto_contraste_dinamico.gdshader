shader_type canvas_item;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear;

varying vec3 v_col;
varying float v_es_borde;

vec3 rgb2hsv(vec3 c) {
	vec4 K = vec4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
	vec4 p = mix(vec4(c.bg, K.wz), vec4(c.gb, K.xy), step(c.b, c.g));
	vec4 q = mix(vec4(p.xyw, c.r), vec4(c.r, p.yzx), step(p.x, c.r));
	float d = q.x - min(q.w, q.y);
	float e = 1.0e-5;
	return vec3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
}

vec3 hsv2rgb(vec3 c) {
	vec4 K = vec4(1.0, 2.0 / 3.0, 1.0 / 3.0, 3.0);
	vec3 p = abs(fract(c.xxx + K.xyz) * 6.0 - K.www);
	return c.z * mix(K.xxx, clamp(p - K.xxx, 0.0, 1.0), c.y);
}

void vertex() {
	v_col = COLOR.rgb;
	// El outline del Label tiene color casi negro (0.01, 0.01, 0.01); las letras reales tienen suma > 0.5
	v_es_borde = step(COLOR.r + COLOR.g + COLOR.b, 0.06);
}

void fragment() {
	if (COLOR.a <= 0.001) {
		discard;
	}

	// Muestreo compacto en cruz de 5 puntos sobre el fondo real justo detrás de cada letra
	vec2 dx = vec2(0.006, 0.0);
	vec2 dy = vec2(0.0, 0.009);
	vec3 bg = (
		texture(screen_tex, clamp(SCREEN_UV, vec2(0.002), vec2(0.998))).rgb * 0.40 +
		texture(screen_tex, clamp(SCREEN_UV + dx, vec2(0.002), vec2(0.998))).rgb * 0.15 +
		texture(screen_tex, clamp(SCREEN_UV - dx, vec2(0.002), vec2(0.998))).rgb * 0.15 +
		texture(screen_tex, clamp(SCREEN_UV + dy, vec2(0.002), vec2(0.998))).rgb * 0.15 +
		texture(screen_tex, clamp(SCREEN_UV - dy, vec2(0.002), vec2(0.998))).rgb * 0.15
	);

	vec3 bg_hsv = rgb2hsv(bg);
	float bg_luma = dot(bg, vec3(0.299, 0.587, 0.114));
	float fondo_claro = step(0.49, bg_luma);

	// Tono complementario real (opuesto 180° en la rueda cromática HSV según el color real del fondo):
	// Cielo azul -> naranja/ámbar vivo | Tejas terracota -> cian/azul eléctrico | Grama verde -> magenta neón | Crema/amarillo -> azul cobalto
	float h_opp = fract(bg_hsv.x + 0.5);

	// Cuando el fondo es neutro (asfalto gris, concreto blanco, sombra negra con baja saturación),
	// usar un color cromático vivo opuesto a la luminancia y diferenciado según el tipo de etiqueta (nunca blanco/negro plano).
	float es_amarillo = step(0.82, v_col.r) * step(0.80, v_col.g) * step(v_col.b, 0.55);
	float es_cian = step(0.75, v_col.b) * step(v_col.r, 0.72);
	float es_rojo = step(0.80, v_col.r) * step(v_col.g, 0.55);

	float h_neutro_osc = 0.51; // Cian neón eléctrico sobre fondos oscuros neutros
	float h_neutro_cla = 0.64; // Azul cobalto vivo sobre fondos claros/blancos neutros
	if (es_amarillo > 0.5) {
		h_neutro_osc = 0.16; // Amarillo-oro neón sobre asfalto/noche
		h_neutro_cla = 0.90; // Magenta-carmín vivo sobre concreto blanco/nubes
	} else if (es_cian > 0.5) {
		h_neutro_osc = 0.47; // Turquesa neón
		h_neutro_cla = 0.04; // Rojo-naranja bermellón vivo
	} else if (es_rojo > 0.5) {
		h_neutro_osc = 0.09; // Ámbar-coral brillante
		h_neutro_cla = 0.96; // Carmesí profundo
	}
	float h_neutro = mix(h_neutro_osc, h_neutro_cla, fondo_claro);

	// Mezcla angular más corta entre tono neutro vivo y tono complementario real del fondo
	float chroma_w = smoothstep(0.07, 0.19, bg_hsv.y);
	float dh = fract(h_opp - h_neutro + 0.5) - 0.5;
	float h_final = fract(h_neutro + dh * chroma_w);

	// Compensar luminancia perceptual del tono elegido para garantizar máximo contraste cromático siempre
	vec3 pure_rgb = hsv2rgb(vec3(h_final, 0.96, 1.0));
	float pure_luma = dot(pure_rgb, vec3(0.299, 0.587, 0.114));

	// Sobre fondo oscuro: color neón luminoso (si cae en azul/violeta oscuro, aclara saturación para mantener brillo alto)
	float s_on_dark = mix(0.60, 0.88, smoothstep(0.18, 0.45, pure_luma));
	vec3 col_sobre_oscuro = hsv2rgb(vec3(h_final, s_on_dark, 1.0));

	// Sobre fondo claro: color saturado intenso y profundo (nunca grisáceo ni negro apagado)
	float v_on_light = clamp(0.41 / max(pure_luma, 0.22), 0.56, 0.92);
	vec3 col_sobre_claro = hsv2rgb(vec3(h_final, 0.98, v_on_light));

	if (v_es_borde > 0.5) {
		vec3 borde = mix(vec3(0.01, 0.01, 0.03), vec3(0.99, 0.99, 1.0), fondo_claro);
		COLOR = vec4(borde, COLOR.a);
	} else {
		vec3 texto = mix(col_sobre_oscuro, col_sobre_claro, fondo_claro);
		COLOR = vec4(texto, COLOR.a);
	}
}
