shader_type spatial;
render_mode diffuse_lambert, specular_disabled;

// Shader de terreno dedicado Mali-G52 / móvil: 1 lectura de textura por píxel, sin normal map ni anisotropic
uniform bool modo_movil = true;
uniform float nieve_cobertura : hint_range(0.0, 1.0) = 0.0;
uniform float grieta_activa = 0.0;
uniform vec4 grieta_seg = vec4(0.0);
uniform float grieta_ancho = 0.0;
uniform float grieta_sin_zigzag = 0.0;
uniform vec4 crater_info = vec4(0.0);
uniform sampler2D tex_concreto : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_grama : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;

varying vec2 v_wp;
varying float v_verde;

void vertex() {
	v_wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
	v_verde = step(0.06, COLOR.g - COLOR.r);
}

void fragment() {
	float borde_grieta_osc = 0.0;
	float borde_crater_calor = 0.0;
	if (grieta_activa > 0.5 && grieta_ancho > 0.12) {
		vec2 ab = grieta_seg.zw - grieta_seg.xy;
		float len_ab = max(length(ab), 0.01);
		vec2 dir_ab = ab / len_ab;
		vec2 rel = v_wp - grieta_seg.xy;
		float along = dot(rel, dir_ab);
		float t_seg = clamp(along / len_ab, 0.0, 1.0);
		vec2 perp = vec2(-dir_ab.y, dir_ab.x);
		float zig = (grieta_sin_zigzag > 0.5) ? 0.0 : (sin(along * 0.19) * 2.35 + sin(along * 0.53 + 1.4) * 0.95);
		vec2 closest = grieta_seg.xy + dir_ab * (t_seg * len_ab) + perp * zig;
		float d_g = length(v_wp - closest);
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
		vec2 dc = v_wp - crater_info.xy;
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

	vec3 col;
	if (v_verde > 0.5) {
		col = clamp(texture(tex_grama, v_wp * 0.24).rgb * 0.96, 0.03, 1.0);
	} else {
		col = clamp(texture(tex_concreto, v_wp * 0.18).rgb * vec3(0.54, 0.51, 0.47), 0.03, 1.0);
	}
	if (nieve_cobertura > 0.01) {
		col = mix(col, vec3(0.91, 0.95, 0.99), clamp(nieve_cobertura * 0.95, 0.0, 0.96));
	}
	if (borde_grieta_osc > 0.01) {
		col = mix(col, vec3(0.09, 0.06, 0.04), borde_grieta_osc * 0.86);
	}
	if (borde_crater_calor > 0.01) {
		col = mix(col, vec3(0.05, 0.04, 0.03), borde_crater_calor * 0.92);
		float brasa = smoothstep(0.60, 1.0, borde_crater_calor) * crater_info.w;
		EMISSION = vec3(1.0, 0.34, 0.05) * (brasa * 1.5);
	}
	ALBEDO = col;
	ROUGHNESS = 0.92;
	METALLIC = 0.0;
}
