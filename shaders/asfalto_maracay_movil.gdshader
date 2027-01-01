shader_type spatial;
render_mode diffuse_lambert, specular_disabled;

// Shader vial dedicado Mali-G52 / móvil: solo 2 samplers albedo (sin normal maps, sin anisotropic, sin noise2d, sin exp/pow)
uniform int tipo_via = 1;
uniform float humedad_lluvia : hint_range(0.0, 1.0) = 0.0;
uniform float nieve_cobertura : hint_range(0.0, 1.0) = 0.0;
uniform bool modo_movil = true;
uniform float grieta_activa = 0.0;
uniform vec4 grieta_seg = vec4(0.0);
uniform float grieta_ancho = 0.0;
uniform float grieta_sin_zigzag = 0.0;
uniform vec4 crater_info = vec4(0.0);

uniform sampler2D tex_asfalto : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_acera : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;

varying vec3 v_world_pos;
varying vec2 v_uv;
varying vec2 v_uv2;

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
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
		if (d_g < half_w + 3.0) {
			borde_grieta_osc = 1.0 - smoothstep(half_w, half_w + 3.0, d_g);
		}
	}
	if (crater_info.z > 0.5) {
		vec2 dc = v_world_pos.xz - crater_info.xy;
		float ang = atan(dc.y, dc.x);
		float r_c = crater_info.z + sin(ang * 7.0) * 1.45;
		float dist_c = length(dc);
		if (dist_c < r_c) {
			discard;
		}
		if (dist_c < r_c + 13.0) {
			borde_crater_calor = 1.0 - smoothstep(r_c, r_c + 13.0, dist_c);
		}
	}

	float u = v_uv.x;
	float v = v_uv.y;
	vec3 col;

	if (tipo_via == 3) {
		col = texture(tex_asfalto, v_world_pos.xz * 0.25).rgb;
	} else if (tipo_via == 0) {
		col = texture(tex_acera, vec2(u * 1.4, v * 0.28)).rgb;
		float borde = step(u, 0.07) + step(0.93, u);
		col = mix(col, vec3(0.36, 0.36, 0.34), clamp(borde * 0.55, 0.0, 1.0));
	} else {
		float ancho_acera = (tipo_via == 2) ? 0.11 : 0.135;
		if (u < ancho_acera || u > 1.0 - ancho_acera) {
			vec3 acera = texture(tex_acera, vec2(u * 3.8, v * 0.26)).rgb * 0.96;
			float dist_brocal = min(abs(u - ancho_acera), abs(u - (1.0 - ancho_acera)));
			float brocal = 1.0 - smoothstep(0.0, 0.020, dist_brocal);
			float ao_pared = mix(0.55, 1.0, smoothstep(0.0, 0.052, min(u, 1.0 - u)));
			col = mix(acera * ao_pared, vec3(0.26, 0.27, 0.29), brocal * 0.82);
		} else {
			vec3 asfalto = texture(tex_asfalto, v_world_pos.xz * 0.25).rgb * ((tipo_via == 2) ? 0.86 : 1.02);
			// Huellas rápidas sin exp/pow
			float d1 = abs(u - 0.33);
			float d2 = abs(u - 0.67);
			float rod = max(0.0, 1.0 - d1 * 12.0) + max(0.0, 1.0 - d2 * 12.0);
			asfalto *= (1.0 - rod * 0.11);

			float dist_cuneta = min(u - ancho_acera, (1.0 - ancho_acera) - u);
			float cuneta = (1.0 - smoothstep(0.0, 0.085, dist_cuneta)) * 0.52;
			col = mix(asfalto, vec3(0.075, 0.072, 0.065), cuneta);

			float dist_cruce = v_uv2.x;
			float cebra_mask = 0.0;
			if (dist_cruce > 2.2 && dist_cruce < 5.1 && u > ancho_acera + 0.045 && u < 1.0 - ancho_acera - 0.045) {
				float u_calz = (u - ancho_acera) / max(0.01, 1.0 - 2.0 * ancho_acera);
				float fbarra = fract(u_calz * ((tipo_via == 2) ? 7.0 : 5.0));
				cebra_mask = step(0.24, fbarra) * step(fbarra, 0.76);
				col = mix(col, vec3(0.86, 0.87, 0.85), cebra_mask * 0.78);
			} else if (dist_cruce <= 0.0 || dist_cruce > 5.4) {
				if (tipo_via == 2) {
					float trazo_b = step(fract(v * 0.13888), 0.42);
					float centro = step(abs(u - 0.50), 0.011) * trazo_b;
					float b_izq = step(abs(u - (ancho_acera + 0.028)), 0.009);
					float b_der = step(abs(u - (1.0 - ancho_acera - 0.028)), 0.009);
					col = mix(col, vec3(0.90, 0.72, 0.16), b_izq * 0.75);
					col = mix(col, vec3(0.88, 0.89, 0.90), clamp(centro + b_der * 0.70, 0.0, 1.0) * 0.78);
				} else {
					float centro = step(abs(u - 0.50), 0.010) * step(fract(v * 0.16129), 0.40);
					col = mix(col, vec3(0.82, 0.83, 0.80), centro * 0.58);
				}
			}
		}
	}

	if (humedad_lluvia > 0.01 && nieve_cobertura < 0.85) {
		col *= mix(1.0, 0.68, humedad_lluvia * (1.0 - nieve_cobertura) * 0.82);
	}
	if (nieve_cobertura > 0.01) {
		col = mix(col, vec3(0.89, 0.93, 0.97), clamp(nieve_cobertura * 0.92, 0.0, 0.95));
	}
	if (borde_grieta_osc > 0.01) {
		col = mix(col, vec3(0.08, 0.06, 0.05), borde_grieta_osc * 0.85);
	}
	if (borde_crater_calor > 0.01) {
		col = mix(col, vec3(0.05, 0.04, 0.04), borde_crater_calor * 0.92);
		float brasa = smoothstep(0.60, 1.0, borde_crater_calor) * crater_info.w;
		EMISSION = vec3(1.0, 0.34, 0.05) * (brasa * 1.5);
	}
	ALBEDO = clamp(col, 0.03, 1.0);
	ROUGHNESS = 0.88;
	METALLIC = 0.0;
}
