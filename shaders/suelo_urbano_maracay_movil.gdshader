shader_type spatial;
render_mode diffuse_lambert, specular_disabled;

// Shader de terreno dedicado Mali-G52 / móvil: 1 lectura de textura por píxel, sin normal map ni anisotropic
uniform bool modo_movil = true;
uniform sampler2D tex_concreto : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_grama : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;

varying vec2 v_wp;
varying float v_verde;

void vertex() {
	v_wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
	v_verde = step(0.06, COLOR.g - COLOR.r);
}

void fragment() {
	if (v_verde > 0.5) {
		ALBEDO = clamp(texture(tex_grama, v_wp * 0.24).rgb * 0.96, 0.03, 1.0);
	} else {
		ALBEDO = clamp(texture(tex_concreto, v_wp * 0.18).rgb * vec3(0.54, 0.51, 0.47), 0.03, 1.0);
	}
	ROUGHNESS = 0.92;
	METALLIC = 0.0;
}
