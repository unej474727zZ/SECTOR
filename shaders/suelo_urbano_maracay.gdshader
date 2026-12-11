shader_type spatial;
render_mode diffuse_lambert, specular_schlick_ggx;

// Pack PBR Terreno y Patios v1.36
uniform bool modo_movil = false;
uniform sampler2D tex_concreto : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_grama : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;

varying vec3 v_world_pos;
varying vec3 v_world_normal;
varying vec3 v_vcol;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 31.41);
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
	v_vcol = COLOR.rgb;
}

void fragment() {
	vec2 wp = v_world_pos.xz;
	// Detectar área verde / campo Fetraragua / parques / jardines (canal G dominante)
	float es_verde = smoothstep(0.03, 0.12, v_vcol.g - v_vcol.r);

	if (modo_movil) {
		// Ruta rápida Mali-G52: 1 sola textura por píxel (en vez de 4 + 2x noise2d + normal map)
		if (es_verde > 0.5) {
			vec4 gr1 = texture(tex_grama, wp * 0.24);
			ALBEDO = clamp(gr1.rgb * 0.96, 0.03, 1.0);
			ROUGHNESS = clamp(gr1.a, 0.84, 0.98);
		} else {
			vec4 conc = texture(tex_concreto, wp * 0.18);
			ALBEDO = clamp(conc.rgb * vec3(0.54, 0.51, 0.47), 0.03, 1.0);
			ROUGHNESS = clamp(conc.a, 0.84, 0.96);
		}
		METALLIC = 0.0;
	} else {
		float mancha_n = noise2d(wp * 0.14);
		float tierra_n = noise2d(wp * 0.055 + vec2(13.1, 7.4));

		// 1. Suelo urbano y patios internos de manzana: concreto PBR + toque cálido terroso criollo
		vec4 conc = texture(tex_concreto, wp * 0.18);
		vec3 concreto_urbano = conc.rgb * vec3(0.56, 0.53, 0.49) * mix(0.84, 1.08, mancha_n);
		// Zonas sutiles de tierra/arcilla en patios traseros
		vec3 tierra_patio = vec3(0.36, 0.25, 0.18) * mix(0.82, 1.12, mancha_n);
		concreto_urbano = mix(concreto_urbano, tierra_patio, smoothstep(0.56, 0.82, tierra_n) * 0.42);

		// 2. Grama tropical PBR con doble muestreo rotado (cero repetición visible desde dron o satélite)
		vec2 guv1 = wp * 0.28;
		vec2 guv2 = vec2(wp.x * 0.12 - wp.y * 0.09, wp.x * 0.09 + wp.y * 0.12);
		vec4 gr1 = texture(tex_grama, guv1);
		vec4 gr2 = texture(tex_grama, guv2);
		vec3 grama = mix(gr1.rgb, gr2.rgb, 0.36) * mix(0.80, 1.16, mancha_n);

		vec3 ts_n = texture(normal_tex, wp * 0.26).rgb * 2.0 - 1.0;
		vec3 wn = normalize(v_world_normal);
		vec3 tang = normalize(vec3(1.0, 0.0, 0.0) - wn * wn.x);
		vec3 binorm = normalize(cross(wn, tang));
		float norm_str = mix(0.75, 0.88, es_verde);
		vec3 wn_final = normalize(wn + (tang * ts_n.x + binorm * ts_n.y) * norm_str);
		NORMAL = normalize((VIEW_MATRIX * vec4(wn_final, 0.0)).xyz);

		ALBEDO = clamp(mix(concreto_urbano, grama, es_verde), 0.03, 1.0);
		ROUGHNESS = mix(clamp(conc.a, 0.82, 0.96), clamp(gr1.a, 0.84, 0.98), es_verde);
		METALLIC = 0.0;
	}
}
