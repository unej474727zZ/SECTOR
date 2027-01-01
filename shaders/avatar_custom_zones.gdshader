shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform bool use_normal_map = false;
uniform float base_roughness : hint_range(0.0, 1.0) = 0.72;
uniform float base_metallic : hint_range(0.0, 1.0) = 0.04;

// Avatar ID (0..6) y umbrales calibrados para clasificación pixel-por-pixel sin franjas de interpolación
uniform int avatar_id = 0;
uniform float hand_x_min = 0.52;

// Colores por zona: rgb = color destino, a = 0.0 (Original sin cambio) o 1.0 (Activo)
uniform vec4 col_skin   = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 col_hair   = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 col_top    = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 col_bottom = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 col_shoes  = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 col_acc    = vec4(1.0, 1.0, 1.0, 0.0);

// Guantes: 0 = sin guantes, 1 = tácticos, 2 = cyber neón
uniform int gloves_mode = 0;
uniform vec3 col_gloves = vec3(0.14, 0.15, 0.18);
uniform vec3 col_gloves_neon = vec3(0.16, 0.90, 1.00);

// Ocultar islas nativas geométricas (cabello/moños, lentes originales, audífonos originales) sin afectar cejas ni rostro
uniform float hide_native_hair = 0.0;
uniform float hide_native_glasses = 0.0;
uniform float hide_native_headphones = 0.0;

// Luminancias de referencia por zona
uniform float ref_lum_skin   = 0.34;
uniform float ref_lum_top    = 0.42;
uniform float ref_lum_bottom = 0.58;
uniform float ref_lum_shoes  = 0.35;

// COLOR.r = T-pose Y / 2.0, COLOR.g = abs(T-pose X), COLOR.b = hide_hair mask, COLOR.a = fixed mesh zone
varying vec4 v_body;

void vertex() {
	v_body = COLOR;
}

bool is_skin_pixel(vec3 c) {
	float maxc = max(c.r, max(c.g, c.b));
	float minc = min(c.r, min(c.g, c.b));
	if (maxc < 0.14 || maxc > 0.96) return false;
	if (c.r < c.g * 1.08 || c.g < c.b * 0.95) return false;
	// Excluir amarillo vivo del pantalón
	if (c.r > 0.62 && c.g > 0.56 && (c.r - c.g) < 0.20 && c.b < 0.46) return false;
	// Excluir rojo saturado (audífonos / trajes rojos)
	if (c.r > 0.44 && (c.r - c.g) > 0.32 && c.g < 0.26) return false;
	return (c.r - minc) > 0.068;
}

vec3 recolor_cloth(vec3 orig_rgb, vec3 target_rgb, float ref_lum) {
	float lum = dot(orig_rgb, vec3(0.299, 0.587, 0.114));
	float shade = clamp(lum / max(ref_lum, 0.16), 0.38, 1.28);
	return target_rgb * shade;
}

vec3 recolor_skin(vec3 orig_rgb, vec3 target_rgb, float ref_lum) {
	float lum = dot(orig_rgb, vec3(0.299, 0.587, 0.114));
	// Sombreado uniforme y limpio sin oscurecer ojeras/sombras horneadas bajo lentes originales
	float shade = mix(0.86, 1.08, smoothstep(0.055, max(ref_lum * 1.45, 0.28), lum));
	// Preservar únicamente pupilas y pestañas negras reales (lum < 0.046), nunca manchas grises de AO
	float face_detail = smoothstep(0.020, 0.046, lum);
	// Conservar matiz rosado cálido natural en labios
	float lip_w = smoothstep(0.11, 0.24, orig_rgb.r - orig_rgb.g) * smoothstep(0.06, 0.18, orig_rgb.r - orig_rgb.b);
	vec3 skin_col = mix(target_rgb, target_rgb * vec3(1.04, 0.72, 0.68), lip_w * 0.65) * shade;
	return mix(orig_rgb, skin_col, face_detail);
}

void fragment() {
	// COLOR.b codifica islas geométricas desconectadas en Operador Alfa:
	// 0.00 = Cuerpo/rostro, 0.12 = Cejas, 0.33 = Lentes nativos, 0.66 = Cabello/moños nativos, 0.95 = Audífonos nativos
	if (hide_native_glasses > 0.5 && v_body.b > 0.22 && v_body.b < 0.50) {
		discard;
	}
	if (hide_native_hair > 0.5 && v_body.b >= 0.50 && v_body.b < 0.82) {
		discard;
	}
	if (hide_native_headphones > 0.5 && v_body.b >= 0.82) {
		discard;
	}

	vec4 tex = texture(albedo_tex, UV);
	vec3 out_col = tex.rgb;
	vec3 out_emissive = vec3(0.0);
	float out_rough = base_roughness;
	float out_metal = base_metallic;

	float y = v_body.r * 2.0;
	float ax = v_body.g;
	float fixed_z = v_body.a;

	// Guantes sobre manos/muñecas (en T-pose: ax > hand_x_min y y > 1.00)
	if (gloves_mode > 0 && ax > hand_x_min && y > 1.00) {
		float lum_h = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
		float fold_h = clamp(lum_h / max(ref_lum_skin, 0.18), 0.50, 1.20);
		out_col = col_gloves * fold_h;
		out_rough = 0.42;
		out_metal = 0.18;
		if (gloves_mode == 2) {
			float pulse = smoothstep(hand_x_min, hand_x_min + 0.09, ax);
			out_emissive = col_gloves_neon * (0.45 + 1.05 * pulse);
		}
	} else {
		// Determinar zona exacta por píxel: 0=Piel, 1=Cabello, 2=Camisa/Top, 3=Pantalón, 4=Zapatos, 5=Accesorios
		int zone = 2;
		if (fixed_z > 0.08) {
			if (fixed_z < 0.28) zone = 0;       // Malla dedicada Piel (Ch23_Body, Ch47_Face)
			else if (fixed_z < 0.48) zone = 1;  // Malla dedicada Cabello
			else if (fixed_z < 0.66) zone = 2;  // Malla dedicada Camisa/Traje
			else if (fixed_z < 0.82) zone = 3;  // Malla dedicada Pantalón
			else if (fixed_z < 0.94) zone = 4;  // Malla dedicada Zapatos
			else zone = 5;                      // Malla dedicada Cinturón/Acc
		} else if (avatar_id == 0) {
			// Operador Alfa (Ch03): clasificación limpia usando islas geométricas exactas (0 manchas en rostro/frente/párpados!)
			bool skin_px = is_skin_pixel(tex.rgb);
			bool yellow_px = tex.r > 0.58 && tex.g > 0.52 && tex.b < 0.48;
			float chroma_px = max(tex.r, max(tex.g, tex.b)) - min(tex.r, min(tex.g, tex.b));
			// Preservar ojos completos (esclerótica blanca/sombreada, iris, pupilas y pestañas negras neutras; la piel nativa de Alfa siempre tiene calidez R > G)
			bool eye_px = y >= 1.405 && y <= 1.482 && ax < 0.074 && (chroma_px < 0.085 || (tex.b >= tex.r * 0.90 && tex.g >= tex.r * 0.90));

			if (v_body.b >= 0.82 || (v_body.b > 0.22 && v_body.b < 0.50)) {
				zone = 5; // Audífonos nativos o lentes nativos -> Color Equipo/Acc
			} else if (v_body.b >= 0.50 && v_body.b < 0.82) {
				zone = 1; // Isla exacta de cabello + moños nativos -> Color Cabello
			} else if (v_body.b > 0.06 && v_body.b <= 0.22) {
				zone = 1; // Islas exactas de cejas -> acompañan limpiamente el color de cabello
			} else if (eye_px) {
				zone = -1; // Esclerótica, iris, pupilas y pestañas siempre intactas y nítidas!
			} else if (y < 0.138) {
				zone = 4; // Zapatos
			} else if (y < 1.005) {
				zone = (y < 0.225 && skin_px) ? 0 : 3; // Tobillos piel vs Pantalón
			} else if (y >= 1.325) {
				// Rostro, cuello y frente 100% piel limpia (nunca teñir sombras de párpados/nariz como cabello!)
				zone = 0;
			} else {
				// Torso y brazos: top gris/cian completo (borde inferior exacto en Y=1.102m) vs brazos y abdomen piel
				// Nota: la tela gris cálida de la espalda superior (RGB ~119,104,99) tiene (r-b)/r ~0.17; la piel real siempre supera 0.32
				if (yellow_px) zone = 3;
				else if (ax > 0.185 || y < 1.102) zone = 0;
				else if (y > 1.255 && ax < 0.068 && skin_px && (tex.r - tex.b) > tex.r * 0.32) zone = 0;
				else if (skin_px && ax > 0.132) zone = 0;
				else zone = 2;
			}
		} else if (avatar_id == 4) {
			// Explorador Eco (Ch47_Body1)
			if (y < 0.14) zone = 4;
			else if (y < 0.98) zone = 3;
			else zone = 2;
		} else if (avatar_id == 5) {
			// Asalto Foxtrot (Ch48)
			if (y < 0.13) zone = 4;
			else if (y > 1.43 && is_skin_pixel(tex.rgb)) zone = 0;
			else if (y < 0.94) zone = 3;
			else zone = 2;
		} else {
			// Avatares tácticos 02, 04, 07
			bool skin_px = is_skin_pixel(tex.rgb);
			float y_neck = (avatar_id == 6) ? 1.44 : 1.47;
			if (y < 0.145) zone = 4;
			else if (y >= y_neck) {
				if (skin_px) zone = 0;
				else if (avatar_id == 3) zone = 5;
				else zone = 1;
			} else if (y < 0.96) zone = 3;
			else zone = skin_px ? 0 : 2;
		}

		if (zone == 0 && col_skin.a > 0.5) {
			out_col = recolor_skin(tex.rgb, col_skin.rgb, ref_lum_skin);
		} else if (zone == 0 && avatar_id == 0 && hide_native_glasses > 0.5 && y >= 1.405 && y <= 1.490 && ax < 0.075) {
			// Al ocultar los lentes oscuros originales de Alfa en piel Original, suavizar las sombras AO horneadas
			// debajo de sus lentes sin tocar pupilas/pestañas negras (lum < 0.048) ni esclerótica blanca
			float lum_ao = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
			float ao_mask = smoothstep(0.046, 0.072, lum_ao) * (1.0 - smoothstep(0.145, 0.210, lum_ao));
			float lift = mix(1.0, 1.38, ao_mask);
			out_col = clamp(tex.rgb * lift, vec3(0.0), vec3(0.95));
		} else if (zone == 1 && col_hair.a > 0.5) {
			out_col = recolor_cloth(tex.rgb, col_hair.rgb, 0.22);
		} else if (zone == 2 && col_top.a > 0.5) {
			out_col = recolor_cloth(tex.rgb, col_top.rgb, ref_lum_top);
		} else if (zone == 3 && col_bottom.a > 0.5) {
			out_col = recolor_cloth(tex.rgb, col_bottom.rgb, ref_lum_bottom);
		} else if (zone == 4 && col_shoes.a > 0.5) {
			out_col = recolor_cloth(tex.rgb, col_shoes.rgb, ref_lum_shoes);
		} else if (zone == 5 && col_acc.a > 0.5) {
			out_col = recolor_cloth(tex.rgb, col_acc.rgb, 0.36);
		}
	}

	ALBEDO = out_col;
	EMISSION = out_emissive;
	ROUGHNESS = out_rough;
	METALLIC = out_metal;
	if (use_normal_map) {
		NORMAL_MAP = texture(normal_tex, UV).rgb;
	}
}
