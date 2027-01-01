shader_type spatial;
render_mode diffuse_lambert, specular_disabled;

uniform vec4 albedo_tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform bool es_destructible = false;
uniform float factor_noche : hint_range(0.0, 1.0) = 0.0;
uniform float nieve_cobertura : hint_range(0.0, 1.0) = 0.0;
uniform bool modo_movil = true;

// Shader dedicado Mali-G52 / móvil: 4 samplers albedo (sin normal maps, sin anisotropic, sin noise2d, sin ray-box)
uniform sampler2D tex_friso : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_teja : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_zinc : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_platabanda : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;

varying vec3 v_world_pos;
varying vec3 v_world_normal;
varying vec3 v_vcol;
varying float v_ao;
varying vec2 v_uv;
varying vec2 v_uv2;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_vcol = COLOR.rgb;
	v_ao = es_destructible ? 1.0 : clamp(COLOR.a, 0.34, 1.0);
	v_uv = UV;
	v_uv2 = UV2;
}

void fragment() {
	vec3 base_col = es_destructible ? albedo_tint.rgb : (v_vcol * albedo_tint.rgb);
	float ny = v_world_normal.y;

	if (ny > 0.55) {
		bool tiene_rot = (!es_destructible) && (v_uv2.y >= 0.5) && (v_uv2.y < 7.5);
		float seed = tiene_rot ? v_uv2.x : hash21(floor(v_world_pos.xz * 0.08));
		vec2 rp = tiene_rot ? v_uv : v_world_pos.xz;
		vec2 seed_off = vec2(seed * 3.71, seed * 5.29);

		bool es_teja = (base_col.r - base_col.b) > 0.14;
		bool es_zinc = (base_col.b >= base_col.r - 0.02) && (base_col.r > 0.52);

		vec3 col;
		if (es_teja) {
			vec3 t = texture(tex_teja, rp * 0.30 + seed_off).rgb;
			col = t * mix(vec3(0.88, 0.80, 0.75), vec3(1.10, 1.02, 0.94), seed);
		} else if (es_zinc) {
			vec3 t = texture(tex_zinc, rp * 0.27 + seed_off).rgb;
			float lum_z = dot(t, vec3(0.299, 0.587, 0.114));
			vec3 zinc_limpio = mix(vec3(lum_z * 1.08, lum_z * 1.10, lum_z * 1.13), t, 0.28);
			col = mix(zinc_limpio, t, smoothstep(0.22, 0.78, seed));
		} else {
			vec3 t = texture(tex_platabanda, rp * 0.21 + seed_off).rgb;
			col = t * clamp(base_col.r * 1.85, 0.58, 1.06);
		}
		vec3 col_techo = col * mix(0.56, 1.0, v_ao);
		if (nieve_cobertura > 0.01) {
			float nev_v = hash21(floor(v_world_pos.xz * 0.35));
			col_techo = mix(col_techo, vec3(0.91, 0.94, 0.98) * mix(0.93, 1.02, nev_v), clamp(nieve_cobertura * 0.95, 0.0, 0.96));
		}
		ALBEDO = clamp(col_techo, 0.03, 1.0);
		ROUGHNESS = 0.88;
		METALLIC = 0.0;
	} else if (ny < -0.55) {
		vec3 fr_s = texture(tex_friso, v_world_pos.xz * 0.45).rgb;
		ALBEDO = clamp(base_col * fr_s * 0.62 * mix(0.55, 1.0, v_ao), 0.03, 1.0);
		ROUGHNESS = 0.94;
		METALLIC = 0.0;
	} else {
		float u = v_uv.x;
		float v_floor = max(0.0, v_uv.y);
		float fl = floor(v_floor);
		float fy = fract(v_floor);
		float seed = v_uv2.x;
		bool tiene_vanos = (v_uv2.y < 0.0);
		float wall_len = max(2.0, abs(v_uv2.y));

		vec3 fr = texture(tex_friso, vec2(u * 0.34 + seed * 2.71, v_floor * 1.05)).rgb;
		vec3 col = base_col * (fr * 1.10);
		vec3 emision_ventana = vec3(0.0);
		bool es_vidrio = false;

		if (u < 0.30 || u > wall_len - 0.30) {
			col = mix(col, vec3(0.90, 0.89, 0.86) * fr * 1.08, 0.30);
		}
		if (fy > 0.90) {
			col = mix(col, vec3(0.86, 0.85, 0.82) * fr * 1.08, 0.56);
		} else if (fy > 0.83) {
			col *= 0.86;
		}
		if (fl < 0.5 && fy < 0.14) {
			col *= 0.84;
		}

		if (!tiene_vanos && u > 0.38 && u < wall_len - 0.38) {
			float bay_id = floor(u * 0.3571428);
			float bx = fract(u * 0.3571428);
			float win_rnd = hash21(vec2(bay_id + seed * 31.7, fl * 7.3 + seed * 13.1));

			if (fl < 0.5 && seed > 0.66 && wall_len > 4.4) {
				if (bx > 0.08 && bx < 0.92 && fy >= 0.74 && fy <= 0.86) {
					vec3 col_toldo = (seed > 0.88) ? vec3(0.76, 0.18, 0.16) :
									 (seed > 0.77) ? vec3(0.14, 0.42, 0.70) :
													 vec3(0.16, 0.52, 0.34);
					col = col_toldo * (0.88 + 0.12 * step(0.5, fract(bx * 6.0)));
				} else if (bx > 0.14 && bx < 0.86 && fy > 0.02 && fy < 0.70) {
					col = ((seed > 0.84) ? vec3(0.24, 0.35, 0.48) : vec3(0.46, 0.48, 0.51)) * (0.86 + 0.14 * step(0.5, fract(fy * 18.0)));
				}
			} else if (fl < 0.5 && mod(bay_id, 3.0) < 0.5 && bx > 0.29 && bx < 0.71 && fy > 0.01 && fy < 0.72) {
				if (bx < 0.34 || bx > 0.66 || fy > 0.67) {
					col = vec3(0.92, 0.91, 0.88);
				} else {
					col = (seed < 0.34) ? vec3(0.35, 0.20, 0.12) : vec3(0.20, 0.26, 0.32);
				}
			} else if (bx > 0.20 && bx < 0.80 && fy > 0.29 && fy < 0.75) {
				if (bx < 0.25 || bx > 0.75 || fy < 0.34 || fy > 0.70) {
					col = vec3(0.93, 0.92, 0.89);
				} else {
					es_vidrio = true;
					vec3 base_v = mix(vec3(0.14, 0.22, 0.32), vec3(0.30, 0.42, 0.54), (fy - 0.34) * 2.77) * mix(1.0, 0.35, factor_noche);
					if (factor_noche > 0.15 && win_rnd > 0.34) {
						vec3 luz_c = (win_rnd > 0.66) ? vec3(1.0, 0.84, 0.48) : vec3(0.84, 0.92, 1.0);
						emision_ventana = luz_c * factor_noche * 0.82;
						base_v = mix(base_v, luz_c * 0.75, factor_noche * 0.65);
					}
					float reja = max(step(0.87, fract(bx * 16.0)), step(0.90, fract(fy * 12.0)));
					col = mix(base_v, vec3(0.16, 0.17, 0.19), reja * 0.72);
					emision_ventana *= (1.0 - reja * 0.72);
				}
			}
		}

		col *= mix(es_vidrio ? 0.75 : 0.54, 1.0, v_ao);
		ALBEDO = clamp(col, 0.03, 1.0);
		EMISSION = emision_ventana;
		ROUGHNESS = 0.88;
		METALLIC = 0.0;
	}
}
