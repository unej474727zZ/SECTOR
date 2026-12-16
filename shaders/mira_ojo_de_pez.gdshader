shader_type canvas_item;

uniform sampler2D tex_mira : filter_linear;
uniform float fuerza_ojo_pez : hint_range(0.0, 0.75) = 0.36;
uniform float aberracion : hint_range(0.0, 0.025) = 0.010;
uniform float opacidad : hint_range(0.0, 1.0) = 1.0;
uniform float nvg_activo : hint_range(0.0, 1.0) = 0.0;
uniform vec2 desfase_ojo = vec2(0.0, 0.0);

void fragment() {
	if (opacidad <= 0.005) {
		discard;
	}

	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);

	// Todo fuera del tubo óptico queda 100% transparente para conservar el fondo real en visión normal 1x
	if (r > 1.0) {
		discard;
	}

	const float R_VIDRIO = 0.895;
	const float R_BORDE_EXT = 0.968;

	// Sombra exterior suave del tubo de la mira sobre el mundo normal 1x
	if (r > R_BORDE_EXT) {
		float sh = (1.0 - smoothstep(R_BORDE_EXT, 1.0, r)) * 0.58 * opacidad;
		COLOR = vec4(0.01, 0.015, 0.02, sh);
	}
	// Tubo metálico anodizado real de la mira (aro exterior con bisel y reflejo metálico sutil)
	else if (r > R_VIDRIO) {
		float t = (r - R_VIDRIO) / (R_BORDE_EXT - R_VIDRIO);
		float bisel = sin(t * 3.14159265);
		float luz_sup = clamp(-p.y * 0.5 + 0.5, 0.0, 1.0);
		vec3 metal_base = vec3(0.035, 0.040, 0.048);
		vec3 metal_luz = vec3(0.16, 0.18, 0.21) * bisel * (0.35 + 0.65 * luz_sup);
		float anillo_fino = smoothstep(0.08, 0.14, t) * (1.0 - smoothstep(0.14, 0.22, t));
		vec3 col_aro = metal_base + metal_luz + vec3(0.09, 0.11, 0.13) * anillo_fino;
		float aa_ext = 1.0 - smoothstep(R_BORDE_EXT - 0.010, R_BORDE_EXT, r);
		COLOR = vec4(col_aro, opacidad * mix(0.92, 1.0, aa_ext));
	}
	// Lente óptica convexa "Ojo de Pez" con curvatura esférica real, dispersión cromática y relieve ocular
	else {
		vec2 pn = p / R_VIDRIO;
		float rn = length(pn);
		float rn2 = rn * rn;

		// Proyección ojo de pez (barrel convexo): centro aumentado y nítido, bordes curvados hacia el cristal
		float k = fuerza_ojo_pez;
		vec2 pn_fisheye = pn * (1.0 + k * rn2) / (1.0 + k);
		vec2 uv_base = vec2(0.5) + pn_fisheye * 0.5;

		// Aberración cromática óptica real en los bordes curvos del vidrio
		vec2 ca_vec = pn * (aberracion * rn2);
		vec2 uv_r = clamp(uv_base + ca_vec, vec2(0.002), vec2(0.998));
		vec2 uv_g = clamp(uv_base, vec2(0.002), vec2(0.998));
		vec2 uv_b = clamp(uv_base - ca_vec, vec2(0.002), vec2(0.998));

		vec3 col;
		col.r = texture(tex_mira, uv_r).r;
		col.g = texture(tex_mira, uv_g).g;
		col.b = texture(tex_mira, uv_b).b;

		// Si la visión nocturna (NVG) está activa, adaptar el vidrio de la mira a fósforo verde táctico
		if (nvg_activo > 0.01) {
			float lum = dot(col, vec3(0.299, 0.587, 0.114));
			vec3 nvg_col = vec3(lum * 0.28, clamp(lum * 1.48 + 0.04, 0.0, 1.0), lum * 0.34);
			col = mix(col, nvg_col, nvg_activo * 0.85);
		}

		// Tratamiento antirreflejo sutil en cristal + ligera curvatura lumínica convexa en el centro
		col *= mix(1.06, 0.90, rn2);
		col = mix(col, col * vec3(0.96, 1.02, 1.03), 0.25);

		// Sombra de relieve ocular (eye-relief scope shadow) con sutil paralaje dinámico al mover/disparar
		float r_ojo = length(pn + desfase_ojo);
		float sombra_ocular = 1.0 - smoothstep(0.66, 1.02, r_ojo) * 0.78;
		float borde_interno = 1.0 - smoothstep(0.91, 1.0, rn);
		col *= sombra_ocular * mix(0.20, 1.0, borde_interno);

		// Reflejo especular curvo sutil en el cuadrante superior izquierdo del cristal convexo
		float glint_arc = smoothstep(0.76, 0.86, rn) * (1.0 - smoothstep(0.86, 0.94, rn));
		float glint_dir = smoothstep(0.28, 0.82, dot(normalize(pn + vec2(0.0001)), normalize(vec2(-0.62, -0.78))));
		col += vec3(0.45, 0.62, 0.72) * glint_arc * glint_dir * 0.24;

		// Suavizado anti-aliasing limpio en la unión vidrio-metal
		float aa_vidrio = 1.0 - smoothstep(R_VIDRIO - 0.012, R_VIDRIO, r);
		vec3 col_final = mix(vec3(0.035, 0.040, 0.048), col, aa_vidrio);

		COLOR = vec4(col_final, opacidad);
	}
}
