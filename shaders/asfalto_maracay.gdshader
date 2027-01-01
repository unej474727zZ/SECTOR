shader_type spatial;
render_mode diffuse_lambert, specular_schlick_ggx;

// 0 = Vereda peatonal, 1 = Calle residencial, 2 = Avenida principal, 3 = Intersección limpia (sin rayas ni aceras)
uniform int tipo_via = 1;
uniform float humedad_lluvia : hint_range(0.0, 1.0) = 0.0;
uniform float nieve_cobertura : hint_range(0.0, 1.0) = 0.0;
uniform bool modo_movil = false;
uniform float grieta_activa = 0.0;
uniform vec4 grieta_seg = vec4(0.0);
uniform float grieta_ancho = 0.0;
uniform float grieta_sin_zigzag = 0.0;
uniform vec4 crater_info = vec4(0.0);

// Pack PBR Vial v1.36 (asfalto CC0 escaneado + acera concreto real)
uniform sampler2D tex_asfalto : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_acera : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D norm_acera : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;

varying vec3 v_world_pos;
varying vec3 v_world_normal;
varying vec2 v_uv;
varying vec2 v_uv2; // x = distancia en metros al extremo de calle en intersección (para pasos de cebra)

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 19.19);
	return fract(p.x * p.y);
}

float noise2d(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_uv = UV;
	v_uv2 = UV2;
}

void fragment() {
	float borde_grieta_osc = 0.0;
	float borde_crater_calor = 0.0;
	if (grieta_activa > 0.5 && grieta_ancho > 0.12) {
		vec2 ab = grieta_seg.zw - grieta_seg.xy;
		float len_ab = max(length(ab), 0.01);
		vec2 dir_ab = ab / len_ab;
		vec2 rel = v_world_pos.xz - grieta_seg.xy;
		float along = dot(rel, dir_ab);
		float t_seg = clamp(along / len_ab, 0.0, 1.0);
		vec2 perp = vec2(-dir_ab.y, dir_ab.x);
		float zig = (grieta_sin_zigzag > 0.5) ? 0.0 : (sin(along * 0.19) * 2.35 + sin(along * 0.53 + 1.4) * 0.95);
		vec2 closest = grieta_seg.xy + dir_ab * (t_seg * len_ab) + perp * zig;
		float d_g = length(v_world_pos.xz - closest);
		float taper = sin(t_seg * 3.14159265);
		float half_w = (grieta_sin_zigzag > 0.5) ? (grieta_ancho * (0.86 + 0.14 * taper)) : (grieta_ancho * (0.28 + 0.72 * taper));
		if (d_g < half_w) {
			discard;
		}
		if (d_g < half_w + 3.2) {
			borde_grieta_osc = 1.0 - smoothstep(half_w, half_w + 3.2, d_g);
		}
	}
	if (crater_info.z > 0.5) {
		vec2 dc = v_world_pos.xz - crater_info.xy;
		float ang = atan(dc.y, dc.x);
		float jag = sin(ang * 7.0) * 1.45 + cos(ang * 13.0 + 0.9) * 0.75;
		float r_c = crater_info.z + jag;
		float dist_c = length(dc);
		if (dist_c < r_c) {
			discard;
		}
		if (dist_c < r_c + 14.0) {
			borde_crater_calor = 1.0 - smoothstep(r_c, r_c + 14.0, dist_c);
		}
	}

	float u = v_uv.x; // 0..1 a lo ancho de la vía
	float v = v_uv.y; // metros a lo largo de la vía

	float suc_n = modo_movil ? 0.45 : noise2d(v_world_pos.xz * 0.45);
	float macro_wear = modo_movil ? 0.50 : noise2d(v_world_pos.xz * 0.075);
	vec3 ts_n = vec3(0.0, 0.0, 1.0);
	float norm_str = 0.0;

	if (tipo_via == 3) {
		// Intersección limpia: asfalto PBR escaneado sin líneas cruzadas
		vec2 auv = v_world_pos.xz * 0.25;
		vec4 asf = texture(tex_asfalto, auv);
		if (!modo_movil) ts_n = texture(normal_tex, auv).rgb * 2.0 - 1.0;
		vec3 asfalto = asf.rgb * mix(0.84, 1.12, macro_wear) * mix(0.88, 1.04, suc_n);
		ALBEDO = clamp(asfalto, 0.03, 1.0);
		ROUGHNESS = clamp(asf.a, 0.62, 0.96);
		norm_str = 1.05;
	} else if (tipo_via == 0) {
		// Vereda / pasaje de concreto PBR
		vec2 cuv = vec2(u * 1.4, v * 0.28);
		vec4 ac = texture(tex_acera, cuv);
		if (!modo_movil) ts_n = texture(norm_acera, cuv).rgb * 2.0 - 1.0;
		vec3 col = ac.rgb * mix(0.88, 1.04, macro_wear);
		float borde = step(u, 0.07) + step(0.93, u);
		float borde_suave = 1.0 - smoothstep(0.0, 0.14, min(u, 1.0 - u));
		float tierra_b = borde_suave * (0.30 + 0.35 * suc_n);
		col = mix(col, vec3(0.38, 0.38, 0.36), clamp(borde * 0.60, 0.0, 1.0));
		col = mix(col, vec3(0.26, 0.24, 0.20), tierra_b);
		ALBEDO = clamp(col, 0.04, 1.0);
		ROUGHNESS = mix(clamp(ac.a, 0.78, 0.96), 0.98, tierra_b);
		norm_str = 0.82;
	} else {
		float ancho_acera = (tipo_via == 2) ? 0.11 : 0.135;
		bool es_acera = (u < ancho_acera) || (u > 1.0 - ancho_acera);

		if (es_acera) {
			// Acera PBR de losas de concreto + brocal contrastado + AO junto a muros
			vec2 cuv = vec2(u * 3.8, v * 0.26);
			vec4 ac = texture(tex_acera, cuv);
			if (!modo_movil) ts_n = texture(norm_acera, cuv).rgb * 2.0 - 1.0;
			vec3 acera = ac.rgb * 0.96 * mix(0.88, 1.06, macro_wear);

			float dist_brocal = min(abs(u - ancho_acera), abs(u - (1.0 - ancho_acera)));
			float brocal = 1.0 - smoothstep(0.0, 0.018, dist_brocal);
			float dist_pared = min(u, 1.0 - u);
			float ao_pared = mix(0.50, 1.0, smoothstep(0.0, 0.052, dist_pared));
			float mugre_pared = (1.0 - smoothstep(0.0, 0.058 + suc_n * 0.025, dist_pared)) * (0.28 + 0.34 * suc_n);
			float polvo_brocal = (1.0 - smoothstep(0.0, 0.028, dist_brocal)) * (0.18 + 0.18 * suc_n);

			acera *= ao_pared;
			acera = mix(acera, vec3(0.25, 0.23, 0.20), mugre_pared);
			acera = mix(acera, vec3(0.26, 0.27, 0.29), clamp(brocal * 0.84 + polvo_brocal, 0.0, 0.90));
			ALBEDO = clamp(acera, 0.04, 1.0);
			ROUGHNESS = mix(clamp(ac.a, 0.78, 0.96), 0.98, mugre_pared);
			norm_str = 0.85;
		} else {
			// Calzada de asfalto PBR escaneado + huellas de rodadura + cunetas sombreadas + marcas viales con desgaste
			vec2 auv = v_world_pos.xz * 0.25;
			vec4 asf = texture(tex_asfalto, auv);
			if (!modo_movil) ts_n = texture(normal_tex, auv).rgb * 2.0 - 1.0;

			float tono_via = (tipo_via == 2) ? 0.86 : 1.02;
			vec3 asfalto = asf.rgb * tono_via * mix(0.85, 1.14, macro_wear);

			// Rodadura de cauchos en carriles
			float rodadura = exp(-pow((u - 0.33) * 13.0, 2.0)) + exp(-pow((u - 0.67) * 13.0, 2.0));
			asfalto *= (1.0 - rodadura * 0.13);

			// Cuneta sombreada con polvo pegada al brocal
			float dist_cuneta = min(u - ancho_acera, (1.0 - ancho_acera) - u);
			float cuneta = (1.0 - smoothstep(0.0, 0.088, dist_cuneta)) * (0.42 + 0.38 * suc_n);
			asfalto = mix(asfalto, vec3(0.075, 0.072, 0.065), cuneta);

			vec3 col = asfalto;
			float desgaste_pintura = clamp(0.76 + (asf.r - 0.15) * 1.4, 0.58, 0.96);

			// Paso peatonal (cebra) nítido en entradas a intersecciones (v_uv2.x > 0 indica distancia al cruce real)
			float dist_cruce = v_uv2.x;
			bool en_cebra = (dist_cruce > 2.2) && (dist_cruce < 5.1) && (u > ancho_acera + 0.045) && (u < 1.0 - ancho_acera - 0.045);
			float cebra_mask = 0.0;
			if (en_cebra) {
				float u_calz = (u - ancho_acera) / max(0.01, 1.0 - 2.0 * ancho_acera);
				float num_barras = (tipo_via == 2) ? 7.0 : 5.0;
				float fbarra = fract(u_calz * num_barras);
				cebra_mask = step(0.24, fbarra) * step(fbarra, 0.76);
				col = mix(col, vec3(0.88, 0.89, 0.87), cebra_mask * 0.84 * desgaste_pintura);
			}

			if (cebra_mask < 0.1 && (dist_cruce <= 0.0 || dist_cruce > 5.4)) {
				if (tipo_via == 2) {
					float trazo_blanco = step(fract(v / 7.2), 0.42);
					float centro_carril = step(abs(u - 0.50), 0.011) * trazo_blanco;
					float borde_izq = step(abs(u - (ancho_acera + 0.028)), 0.009);
					float borde_der = step(abs(u - (1.0 - ancho_acera - 0.028)), 0.009);

					col = mix(col, vec3(0.90, 0.72, 0.16), borde_izq * 0.82 * desgaste_pintura);
					col = mix(col, vec3(0.88, 0.89, 0.90), clamp(centro_carril + borde_der * 0.72, 0.0, 1.0) * 0.84 * desgaste_pintura);
				} else {
					float trazo = step(fract(v / 6.2), 0.40);
					float centro = step(abs(u - 0.5), 0.010) * trazo;
					col = mix(col, vec3(0.82, 0.83, 0.80), centro * 0.62 * desgaste_pintura);
				}
			}

			ALBEDO = clamp(col, 0.03, 1.0);
			ROUGHNESS = mix(clamp(asf.a, 0.62, 0.95), 0.97, cuneta);
			norm_str = 1.08;
		}
	}

	// Efecto de pavimento mojado y reflectivo cuando llueve en Maracay (se reduce si hay nieve)
	if (humedad_lluvia > 0.01 && nieve_cobertura < 0.85) {
		float hum_ef = humedad_lluvia * (1.0 - nieve_cobertura);
		float charco = modo_movil ? 0.55 : smoothstep(0.35, 0.78, noise2d(v_world_pos.xz * 0.28));
		ALBEDO *= mix(1.0, 0.64, hum_ef * (0.65 + 0.35 * charco));
		ROUGHNESS = mix(ROUGHNESS, mix(0.24, 0.08, charco), hum_ef);
		norm_str *= (1.0 - hum_ef * 0.65 * charco);
	}
	if (nieve_cobertura > 0.01) {
		float nev_n = modo_movil ? 0.5 : noise2d(v_world_pos.xz * 0.19);
		vec3 col_nieve = vec3(0.89, 0.93, 0.97) * mix(0.92, 1.04, nev_n);
		float m_nieve = clamp(nieve_cobertura * mix(0.76, 1.0, nev_n), 0.0, 0.95);
		ALBEDO = mix(ALBEDO, col_nieve, m_nieve);
		ROUGHNESS = mix(ROUGHNESS, 0.88, m_nieve);
		norm_str *= (1.0 - m_nieve * 0.68);
	}

	// Normal map PBR en espacio mundo (en móvil ahorra muestreo + base tangente por píxel en Mali-G52)
	if (!modo_movil) {
		vec3 wn = normalize(v_world_normal);
		vec3 tang = normalize(cross(vec3(0.0, 0.0, 1.0), wn));
		if (length(cross(vec3(0.0, 0.0, 1.0), wn)) < 0.001) {
			tang = vec3(1.0, 0.0, 0.0);
		}
		vec3 binorm = normalize(cross(wn, tang));
		vec3 wn_final = normalize(wn + (tang * ts_n.x + binorm * ts_n.y) * norm_str);
		NORMAL = normalize((VIEW_MATRIX * vec4(wn_final, 0.0)).xyz);
	}
	METALLIC = 0.0;
	if (borde_grieta_osc > 0.01) {
		ALBEDO = mix(ALBEDO, vec3(0.08, 0.06, 0.05), borde_grieta_osc * 0.85);
		ROUGHNESS = 0.96;
	}
	if (borde_crater_calor > 0.01) {
		ALBEDO = mix(ALBEDO, vec3(0.05, 0.04, 0.04), borde_crater_calor * 0.92);
		float brasa = smoothstep(0.58, 1.0, borde_crater_calor) * crater_info.w;
		EMISSION = vec3(1.0, 0.34, 0.05) * (brasa * 1.65);
	}
}
