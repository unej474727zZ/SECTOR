shader_type spatial;
render_mode cull_disabled, depth_draw_opaque, diffuse_lambert, specular_schlick_ggx;

// Shader PBR de Follaje Tropical Maracay v1.38 (brisa orgánica en GPU, Alpha Scissor con sombras reales, translucidez solar)
uniform sampler2D tex_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D tex_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_disable;
uniform float viento_amp : hint_range(0.0, 0.75) = 0.075;
uniform float viento_vel : hint_range(0.1, 8.0) = 1.55;
uniform bool modo_movil = false;

varying vec3 v_col;

void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float w_viento = clamp(UV2.x, 0.0, 1.2);
	if (w_viento > 0.001) {
		float fase = TIME * viento_vel + wp.x * 0.37 + wp.z * 0.29;
		if (modo_movil) {
			float b = sin(fase);
			VERTEX.x += b * viento_amp * w_viento;
			VERTEX.z += cos(fase * 0.88) * viento_amp * 0.75 * w_viento;
		} else {
			float bx = sin(fase) * 0.70 + sin(fase * 2.35 + wp.y * 0.75) * 0.30;
			float bz = cos(fase * 0.88 + 1.3) * 0.70 + cos(fase * 2.05) * 0.30;
			VERTEX.x += bx * viento_amp * w_viento;
			VERTEX.z += bz * viento_amp * w_viento;
			VERTEX.y += sin(fase * 1.65) * viento_amp * 0.26 * w_viento;
		}
	}
	v_col = COLOR.rgb;
}

void fragment() {
	vec4 tex = texture(tex_albedo, UV);
	ALPHA = tex.a;
	ALPHA_SCISSOR_THRESHOLD = 0.44;

	// Tinte por especie (Samán, Mango, Apamate rosado, Araguaney amarillo, Palmera) × AO horneado en copa
	vec3 col = clamp(tex.rgb * v_col * 1.18, 0.02, 1.0);
	ALBEDO = col;
	ROUGHNESS = 0.68;
	METALLIC = 0.0;
	if (!modo_movil) {
		NORMAL_MAP = texture(tex_normal, UV).rgb;
		NORMAL_MAP_DEPTH = 0.78;
		// Translucidez solar sutil en hojas tropicales
		BACKLIGHT = col * vec3(0.32, 0.40, 0.16);
	}
}
