shader_type spatial;
render_mode diffuse_lambert, specular_schlick_ggx;

uniform vec4 albedo_tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform bool es_destructible = false;
uniform float factor_noche : hint_range(0.0, 1.0) = 0.0;
uniform float nieve_cobertura : hint_range(0.0, 1.0) = 0.0;
uniform bool modo_movil = false;

// Pack PBR Maracay v1.36 (8 samplers, máx 2 lecturas por píxel -> 100% fluido en GL Compatibility / Intel HD 4600 / Moto G15)
uniform sampler2D tex_friso : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_teja : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D norm_teja : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_zinc : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D norm_zinc : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_platabanda : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D norm_platabanda : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;

varying vec3 v_world_pos;
varying vec3 v_world_normal;
varying vec3 v_cam_pos;
varying vec3 v_vcol;
varying float v_ao;
varying vec2 v_uv;
varying vec2 v_uv2;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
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

// Interior Mapping 3D (Parallax Ray-Box) ultra-ligero: 0 triángulos extra, 0 transparencia alfa.
// A más de 55m usa versión rápida sin ray-box para máximo rendimiento en móvil (Mali-G52) y PC.
vec3 interior_mapping_3d(vec2 wuv, vec3 world_pos, vec3 cam_pos, vec3 wall_n, float rnd, float noche, out vec3 emision_out) {
	vec3 diff_cam = world_pos - cam_pos;
	float dist_sq = dot(diff_cam, diff_cam);
	float max_parallax_sq = modo_movil ? 484.0 : 3025.0;
	if (dist_sq > max_parallax_sq) {
		vec3 base_v = mix(vec3(0.14, 0.21, 0.30), vec3(0.28, 0.38, 0.48), wuv.y) * mix(1.0, 0.35, noche);
		emision_out = vec3(0.0);
		if (noche > 0.15 && rnd > 0.34) {
			vec3 luz_c = (rnd > 0.66) ? vec3(1.0, 0.84, 0.48) : vec3(0.84, 0.92, 1.0);
			emision_out = luz_c * noche * 0.82;
			base_v = mix(base_v, luz_c * 0.75, noche * 0.65);
		}
		return base_v;
	}
	vec3 ray = diff_cam * inversesqrt(max(dist_sq, 0.0001));
	vec3 tang = normalize(cross(vec3(0.0, 1.0, 0.0), wall_n));
	float rx = dot(ray, tang);
	float ry = ray.y;
	float rz = max(0.10, dot(ray, -wall_n));

	float depth = 0.88;
	float t_back = depth / rz;
	float t_x = (rx > 0.002) ? ((1.0 - wuv.x) / rx) : ((rx < -0.002) ? (-wuv.x / rx) : 99.0);
	float t_y = (ry > 0.002) ? ((1.0 - wuv.y) / ry) : ((ry < -0.002) ? (-wuv.y / ry) : 99.0);
	float t_hit = min(t_back, min(t_x, t_y));

	vec2 hit_xy = wuv + vec2(rx, ry) * t_hit;
	float hit_z = clamp(rz * t_hit / depth, 0.0, 1.0);

	vec3 col_pared = (rnd < 0.33) ? vec3(0.56, 0.50, 0.42) :
					 (rnd < 0.66) ? vec3(0.52, 0.46, 0.44) :
									vec3(0.46, 0.52, 0.50);
	vec3 col_room;
	bool es_lampara = false;
	if (t_hit == t_y && ry > 0.0) {
		col_room = vec3(0.68, 0.66, 0.62) * (1.0 - hit_z * 0.28);
		float lamp = step(abs(hit_xy.x - 0.5), 0.16) * step(abs(hit_z - 0.52), 0.18);
		if (lamp > 0.5) {
			col_room = vec3(0.95, 0.90, 0.76);
			es_lampara = true;
		}
	} else if (t_hit == t_y) {
		float baldosas = 0.90 + 0.10 * step(0.5, fract(hit_xy.x * 4.0 + floor(hit_z * 4.0) * 0.5));
		col_room = vec3(0.36, 0.31, 0.26) * baldosas * (1.0 - hit_z * 0.35);
	} else if (t_hit == t_x) {
		col_room = col_pared * (0.82 - hit_z * 0.26);
	} else {
		col_room = col_pared * 0.64;
		float mueble = step(hit_xy.y, 0.34) * step(0.18, hit_xy.x) * step(hit_xy.x, 0.82);
		float cuadro = step(0.48, hit_xy.y) * step(hit_xy.y, 0.74) * step(0.34, hit_xy.x) * step(hit_xy.x, 0.66);
		col_room = mix(col_room, vec3(0.22, 0.16, 0.12), mueble * 0.62);
		col_room = mix(col_room, vec3(0.34, 0.28, 0.22), cuadro * 0.38);
	}

	float fresnel = pow(1.0 - clamp(dot(-ray, wall_n), 0.0, 1.0), 2.2);
	vec3 sky_refl = mix(vec3(0.12, 0.20, 0.30), vec3(0.36, 0.56, 0.74), wuv.y) * mix(1.0, 0.25, noche);
	vec3 vidrio = mix(col_room, sky_refl, clamp(0.24 + fresnel * 0.38, 0.22, 0.62));

	emision_out = vec3(0.0);
	if (noche > 0.15 && rnd > 0.34) {
		vec3 luz_c = (rnd > 0.66) ? vec3(1.0, 0.84, 0.48) : vec3(0.84, 0.92, 1.0);
		float boost = es_lampara ? 1.85 : (0.72 + (1.0 - hit_z) * 0.35);
		emision_out = col_room * luz_c * noche * 1.45 * boost;
		vidrio = mix(vidrio, col_room * luz_c, noche * 0.55);
	}
	return vidrio;
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_cam_pos = INV_VIEW_MATRIX[3].xyz;
	v_vcol = COLOR.rgb;
	v_ao = es_destructible ? 1.0 : clamp(COLOR.a, 0.32, 1.0);
	v_uv = UV;
	v_uv2 = UV2;
}

void fragment() {
	vec3 base_col = (es_destructible ? albedo_tint.rgb : v_vcol * albedo_tint.rgb);
	vec3 n = normalize(v_world_normal);

	// 1. TECHOS PBR MARACAY (PLANOS E INCLINADOS A 1 Y 2 AGUAS): TEJA CRIOLLA / ZINC OXIDADO / PLATABANDA
	if (n.y > 0.55) {
		// Si UV2.y >= 0.5, UV contiene coordenadas locales alineadas a la cumbrera/caída del techo y UV2.y = ángulo + 1.0
		bool tiene_rot_techo = (!es_destructible) && (v_uv2.y >= 0.5) && (v_uv2.y < 7.5);
		float seed = tiene_rot_techo ? v_uv2.x : hash21(floor(v_world_pos.xz * 0.08));
		vec2 rp = tiene_rot_techo ? v_uv : v_world_pos.xz;
		float ang = tiene_rot_techo ? (v_uv2.y - 1.0) : 0.0;

		// Detectar estilo de techo por color base: terracota (R dominante), zinc (claro azulado), platabanda (gris)
		bool es_teja = (base_col.r - base_col.b) > 0.14;
		bool es_zinc = (base_col.b >= base_col.r - 0.02) && (base_col.r > 0.52);

		float macro_var = modo_movil ? 0.5 : noise2d(v_world_pos.xz * 0.14 + vec2(seed * 9.3, seed * 4.7));
		vec2 seed_off = vec2(seed * 3.71, seed * 5.29);

		vec3 col;
		vec3 ts_n = vec3(0.0, 0.0, 1.0);
		float rough;
		float metal = 0.0;
		float norm_str = 0.0;

		if (es_teja) {
			vec2 ruv = rp * 0.30 + seed_off;
			vec4 t = texture(tex_teja, ruv);
			if (!modo_movil) ts_n = texture(norm_teja, ruv).rgb * 2.0 - 1.0;
			// Variación sutil cálida/envejecida entre casas vecinas para que cada techo sea único
			vec3 tinte_casa = mix(vec3(0.88, 0.80, 0.75), vec3(1.10, 1.02, 0.94), seed);
			col = t.rgb * tinte_casa * mix(0.86, 1.08, macro_var);
			rough = clamp(t.a, 0.76, 0.97);
			norm_str = 1.18;
		} else if (es_zinc) {
			vec2 ruv = rp * 0.27 + seed_off;
			vec4 t = texture(tex_zinc, ruv);
			if (!modo_movil) ts_n = texture(norm_zinc, ruv).rgb * 2.0 - 1.0;
			// Mezcla realista: unas casas tienen zinc plateado/blanco más limpio y otras más oxidado
			float es_oxido = clamp((t.r - t.b - 0.03) * 5.2, 0.0, 1.0);
			float lum_z = dot(t.rgb, vec3(0.299, 0.587, 0.114));
			vec3 zinc_limpio = mix(vec3(lum_z * 1.08, lum_z * 1.10, lum_z * 1.13), t.rgb, 0.28);
			float factor_ox = smoothstep(0.22, 0.78, seed);
			col = mix(zinc_limpio, t.rgb, factor_ox) * mix(0.88, 1.08, macro_var);
			float ox_ef = es_oxido * factor_ox;
			rough = mix(clamp(t.a * 0.88, 0.32, 0.75), 0.94, ox_ef);
			metal = mix(0.42, 0.03, ox_ef);
			norm_str = 1.12;
		} else {
			vec2 ruv = rp * 0.21 + seed_off;
			vec4 t = texture(tex_platabanda, ruv);
			if (!modo_movil) ts_n = texture(norm_platabanda, ruv).rgb * 2.0 - 1.0;
			// Mantener distinción entre platabanda clara (estilo 0) e impermeabilizado oscuro (estilo 3)
			float tono_plat = clamp(base_col.r * 1.85, 0.58, 1.06);
			col = t.rgb * tono_plat * mix(0.84, 1.08, macro_var);
			rough = clamp(t.a, 0.70, 0.97);
			norm_str = 0.95;
		}

		// AO horneado en bordes del techo contra parapetos y edificios más altos adyacentes
		col *= mix(0.56, 1.0, v_ao);

		if (nieve_cobertura > 0.01) {
			float nev_var = modo_movil ? 0.5 : noise2d(v_world_pos.xz * 0.22);
			vec3 col_nieve = vec3(0.91, 0.94, 0.98) * mix(0.92, 1.04, nev_var);
			float m_nieve = clamp(nieve_cobertura * mix(0.84, 1.0, nev_var), 0.0, 0.96);
			col = mix(col, col_nieve, m_nieve);
			rough = mix(rough, 0.86, m_nieve * 0.88);
			metal = mix(metal, 0.0, m_nieve);
		}

		// Base tangente ortonormal alineada al plano real del techo (omitida en móvil para ahorrar lectura + ALU)
		if (!modo_movil) {
			float ca = cos(ang);
			float sa = sin(ang);
			vec3 raw_t = vec3(ca, 0.0, sa);
			vec3 tang_r = normalize(raw_t - n * dot(n, raw_t));
			vec3 binorm_r = normalize(cross(n, tang_r));
			vec3 wn_techo = normalize(n + (tang_r * ts_n.x + binorm_r * ts_n.y) * norm_str);
			NORMAL = normalize((VIEW_MATRIX * vec4(wn_techo, 0.0)).xyz);
		}
		ALBEDO = clamp(col, 0.03, 1.0);
		ROUGHNESS = rough;
		METALLIC = metal;
	} else if (n.y < -0.55) {
		// 1B. CARA INFERIOR DE ALEROS (SOFITO SOMBREADO DE MADERA / CONCRETO)
		vec4 fr_s = texture(tex_friso, v_world_pos.xz * 0.45);
		ALBEDO = clamp(base_col * fr_s.rgb * 0.62 * mix(0.55, 1.0, v_ao), 0.03, 1.0);
		ROUGHNESS = 0.94;
		METALLIC = 0.0;
	} else {
		// 2. FACHADAS PBR MARACAYERAS (friso fotográfico tintable + normal real + vanos/ventanas 3D + AO horneado)
		float u = v_uv.x;
		float v_floor = max(0.0, v_uv.y);
		float fl = floor(v_floor);
		float fy = fract(v_floor);
		float seed = v_uv2.x;
		bool tiene_vanos_reales = (v_uv2.y < 0.0);
		float wall_len = max(2.0, abs(v_uv2.y));

		vec2 fuv = vec2(u * 0.34 + seed * 2.71, v_floor * 1.05);
		vec4 fr = texture(tex_friso, fuv);
		vec3 ts_n = modo_movil ? vec3(0.0, 0.0, 1.0) : (texture(normal_tex, fuv).rgb * 2.0 - 1.0);
		// Friso normalizado alrededor de 0.90 -> multiplicar por 1.10 preserva fidelidad de color + grano real
		vec3 col = base_col * (fr.rgb * 1.10);
		float rough = clamp(fr.a, 0.78, 0.97);
		float metal = 0.0;
		float norm_str = 0.86;
		vec3 emision_ventana = vec3(0.0);

		// Variación orgánica muy sutil de pintura envejecida por sol/humedad (omitida en móvil para ahorrar ALU)
		if (!modo_movil) {
			float desgaste = noise2d(vec2(u * 0.42 + seed * 13.7, v_floor * 1.35));
			col *= mix(0.92, 1.05, desgaste);
		}

		// Pilastras verticales en esquinas con bisel sombreado
		bool es_pilastra = (u < 0.30) || (u > wall_len - 0.30);
		if (es_pilastra) {
			col = mix(col, vec3(0.90, 0.89, 0.86) * fr.rgb * 1.08, 0.30);
			float borde_pil = smoothstep(0.23, 0.30, min(u, wall_len - u));
			col *= (1.0 - borde_pil * 0.12);
		}

		// Losa de entrepiso / cornisa nítida entre pisos + sombra de contacto debajo de la cornisa
		if (fy > 0.90) {
			col = mix(col, vec3(0.86, 0.85, 0.82) * fr.rgb * 1.08, 0.56);
		} else if (fy > 0.83) {
			col *= mix(0.76, 1.0, smoothstep(0.90, 0.83, fy));
		}

		// Zócalo protector sutil en planta baja (sin oscurecer demasiado para evitar efecto de hueco flotante)
		if (fl < 0.5 && fy < 0.14) {
			col *= 0.84;
		}

		// Módulos ordenados de ventanas (Interior Mapping 3D), puertas, balcones y santamarías
		float bay_w = 2.80;
		bool lejos_esquina = (!tiene_vanos_reales) && (u > 0.38) && (u < wall_len - 0.38);
		float bay_id = floor(u / bay_w);
		float bx = fract(u / bay_w);
		float win_rnd = hash21(vec2(bay_id + seed * 31.7, fl * 7.3 + seed * 13.1));

		if (lejos_esquina) {
			if (fl < 0.5) {
				bool es_comercio = (seed > 0.66) && (wall_len > 4.4);
				if (es_comercio) {
					if (bx > 0.08 && bx < 0.92 && fy >= 0.74 && fy <= 0.86) {
						vec3 col_toldo = (seed > 0.88) ? vec3(0.76, 0.18, 0.16) :
										 (seed > 0.77) ? vec3(0.14, 0.42, 0.70) :
														 vec3(0.16, 0.52, 0.34);
						float franja = 0.88 + 0.12 * step(0.5, fract(bx * 6.0));
						col = col_toldo * franja;
						rough = 0.75;
					} else if (bx > 0.12 && bx < 0.88 && fy > 0.02 && fy < 0.74) {
						float acanalado = 0.84 + 0.16 * sin(fy * 120.0);
						vec3 col_santa = (seed > 0.84) ? vec3(0.24, 0.35, 0.48) :
										 (seed > 0.75) ? vec3(0.28, 0.40, 0.33) :
														 vec3(0.48, 0.50, 0.53);
						col = col_santa * acanalado;
						rough = 0.50;
						metal = 0.40;
						norm_str = 0.45;
						if (bx < 0.15 || bx > 0.85 || fy > 0.70) {
							col = vec3(0.84, 0.83, 0.80) * fr.rgb * 1.06;
							metal = 0.0;
							rough = 0.88;
							norm_str = 0.72;
						}
					}
				} else {
					bool es_puerta = (mod(bay_id, 3.0) < 0.5);
					if (es_puerta && bx > 0.29 && bx < 0.71 && fy > 0.01 && fy < 0.72) {
						if (bx < 0.34 || bx > 0.66 || fy > 0.67) {
							col = vec3(0.92, 0.91, 0.88);
						} else {
							vec3 puerta_col = (seed < 0.34) ? vec3(0.35, 0.20, 0.12) : vec3(0.20, 0.26, 0.32);
							float panel_p = step(0.10, abs(bx - 0.50)) * 0.06;
							col = puerta_col + vec3(panel_p);
							rough = 0.58;
							norm_str = 0.25;
						}
					} else if (!es_puerta && bx > 0.20 && bx < 0.80 && fy > 0.30 && fy < 0.75) {
						if (bx < 0.25 || bx > 0.75 || fy < 0.35 || fy > 0.70) {
							col = vec3(0.93, 0.92, 0.89);
							rough = 0.82;
						} else {
							vec2 wuv = vec2((bx - 0.25) / 0.50, (fy - 0.35) / 0.35);
							vec3 em_int;
							vec3 vidrio = interior_mapping_3d(wuv, v_world_pos, v_cam_pos, n, win_rnd, factor_noche, em_int);
							emision_ventana = em_int;
							float reja_v = step(0.86, fract(bx * 18.0));
							float reja_h = step(0.90, fract(fy * 12.0));
							float reja = max(reja_v, reja_h);
							col = mix(vidrio, vec3(0.15, 0.16, 0.18), reja * 0.76);
							emision_ventana *= (1.0 - reja * 0.76);
							rough = mix(0.12, 0.64, reja);
							metal = mix(0.24, 0.45, reja);
							norm_str = 0.0;
						}
					}
				}
			} else {
				bool tiene_balcon = (seed > 0.48) && (mod(bay_id, 2.0) < 0.5);
				if (tiene_balcon && bx > 0.12 && bx < 0.88 && fy > 0.04 && fy < 0.82) {
					if (fy < 0.36) {
						float barrotes = step(0.75, fract(bx * 26.0));
						float pasamano = step(0.31, fy);
						float muro_balcon = step(fy, 0.13);
						vec3 fondo_balcon = vec3(0.10, 0.12, 0.15);
						vec3 baranda_col = vec3(0.89, 0.89, 0.87);
						col = mix(fondo_balcon, baranda_col, max(max(barrotes, pasamano), muro_balcon));
						rough = 0.72;
						norm_str = 0.22;
					} else {
						vec2 wuv = vec2((bx - 0.12) / 0.76, (fy - 0.36) / 0.46);
						vec3 em_int;
						vec3 vidrio = interior_mapping_3d(wuv, v_world_pos, v_cam_pos, n, win_rnd, factor_noche, em_int);
						float marco_mid = step(0.91, abs(fract(bx * 2.0) - 0.5) * 2.0);
						col = mix(vidrio, vec3(0.86, 0.87, 0.88), marco_mid);
						emision_ventana = em_int * (1.0 - marco_mid);
						rough = 0.12;
						metal = 0.26;
						norm_str = 0.0;
					}
				} else if (bx > 0.20 && bx < 0.80 && fy > 0.28 && fy < 0.76) {
					if (bx < 0.25 || bx > 0.75 || fy < 0.33 || fy > 0.71) {
						col = vec3(0.94, 0.93, 0.90);
						rough = 0.82;
					} else {
						vec2 wuv = vec2((bx - 0.25) / 0.50, (fy - 0.33) / 0.38);
						vec3 em_int;
						vec3 vidrio = interior_mapping_3d(wuv, v_world_pos, v_cam_pos, n, win_rnd, factor_noche, em_int);
						emision_ventana = em_int;
						float reja_v = step(0.88, fract(bx * 16.0));
						float reja_h = step(0.90, fract(fy * 12.0));
						float reja = max(reja_v, reja_h);
						col = mix(vidrio, vec3(0.17, 0.18, 0.20), reja * 0.70);
						emision_ventana *= (1.0 - reja * 0.70);
						rough = mix(0.12, 0.64, reja);
						metal = mix(0.24, 0.42, reja);
						norm_str = 0.0;
					}
				}
			}
		}

		// Suciedad orgánica suave + AO de contacto en base de paredes y chorreaduras bajo cornisas
		if (fl < 0.5 && norm_str > 0.1) {
			float ao_suelo = mix(0.78, 1.0, smoothstep(0.0, 0.24, fy));
			float att = mix(0.45, 1.0, step(0.60, norm_str));
			col *= mix(1.0, ao_suelo, att);
			if (!modo_movil) {
				float n_grime = noise2d(vec2(u * 0.85 + seed * 17.0, fy * 4.5));
				float sucio_base = (1.0 - smoothstep(0.03, 0.22 + n_grime * 0.14, fy)) * (0.18 + 0.22 * n_grime);
				col = mix(col, vec3(0.32, 0.30, 0.26), sucio_base * att);
				rough = mix(rough, 0.96, sucio_base * att);
			}
		}

		// AO vertical en esquinas de fachada, chorreo de lluvia y AO geométrico horneado de patios/callejones
		float ao_esq = mix(0.82, 1.0, smoothstep(0.0, 0.40, min(u, wall_len - u)));
		float chorreo = 0.0;
		if (!modo_movil) {
			float racha = noise2d(vec2(u * 2.4 + seed * 11.0, fl * 3.0));
			chorreo = smoothstep(0.74, 0.90, fy) * (1.0 - smoothstep(0.90, 0.94, fy)) * racha * 0.24;
		}
		if (norm_str > 0.1) {
			col *= ao_esq * (1.0 - chorreo) * mix(0.54, 1.0, v_ao);
		} else {
			col *= mix(0.75, 1.0, v_ao);
		}

		if (!modo_movil) {
			vec3 tang_w = normalize(cross(vec3(0.0, 1.0, 0.0), n));
			if (length(cross(vec3(0.0, 1.0, 0.0), n)) < 0.001) {
				tang_w = vec3(1.0, 0.0, 0.0);
			}
			vec3 binorm_w = vec3(0.0, 1.0, 0.0);
			vec3 wn_pared = normalize(n + (tang_w * ts_n.x + binorm_w * ts_n.y) * norm_str);
			NORMAL = normalize((VIEW_MATRIX * vec4(wn_pared, 0.0)).xyz);
		}
		ALBEDO = clamp(col, 0.03, 1.0);
		EMISSION = emision_ventana;
		ROUGHNESS = rough;
		METALLIC = metal;
	}
}
