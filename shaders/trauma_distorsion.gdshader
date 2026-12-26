shader_type canvas_item;

// Efecto cinematográfico de conmoción/trauma (choque doble y volcadura por T-72)
// + viñeta sutil de cámara lenta + cierre/parpadeo de párpados al desmayarse.
// 100% compatible con Godot 4.7 gl_compatibility (PC Intel HD 4600 y Android Moto G15).
uniform sampler2D screen_tex : hint_screen_texture, filter_linear;
uniform float intensidad_trauma : hint_range(0.0, 1.0) = 0.0;
uniform float parpadeo_negro : hint_range(0.0, 1.0) = 0.0;
uniform float intensidad_slowmo : hint_range(0.0, 1.0) = 0.0;
uniform float tiempo_real = 0.0;

void fragment() {
	vec2 uv = SCREEN_UV;
	vec2 center = vec2(0.5, 0.5);
	vec2 delta = uv - center;
	float dist = length(delta);

	// 1. Ondulación de mareo y doble visión / aberración cromática durante conmoción
	float w = intensidad_trauma * 0.014;
	vec2 wobble = vec2(
		sin(uv.y * 16.0 + tiempo_real * 4.2) * w,
		cos(uv.x * 13.0 + tiempo_real * 3.1) * w * 0.65
	);
	vec2 base_uv = clamp(uv + wobble, vec2(0.002), vec2(0.998));

	float chroma = intensidad_trauma * (0.009 + 0.006 * sin(tiempo_real * 7.5)) * (0.35 + dist * 1.4);
	float blur_off = intensidad_trauma * 0.0055;

	vec3 c_r = texture(screen_tex, clamp(base_uv + vec2(chroma, 0.0), vec2(0.002), vec2(0.998))).rgb;
	vec3 c_g = texture(screen_tex, base_uv).rgb;
	vec3 c_b = texture(screen_tex, clamp(base_uv - vec2(chroma, 0.0), vec2(0.002), vec2(0.998))).rgb;
	vec3 col = vec3(c_r.r, c_g.g, c_b.b);

	// Desenfoque liviano de 4 muestras solo si hay trauma real
	if (intensidad_trauma > 0.02) {
		vec3 s1 = texture(screen_tex, clamp(base_uv + vec2(blur_off, blur_off * 0.6), vec2(0.002), vec2(0.998))).rgb;
		vec3 s2 = texture(screen_tex, clamp(base_uv + vec2(-blur_off, blur_off * 0.6), vec2(0.002), vec2(0.998))).rgb;
		vec3 s3 = texture(screen_tex, clamp(base_uv + vec2(blur_off, -blur_off * 0.6), vec2(0.002), vec2(0.998))).rgb;
		vec3 s4 = texture(screen_tex, clamp(base_uv + vec2(-blur_off, -blur_off * 0.6), vec2(0.002), vec2(0.998))).rgb;
		vec3 blurred = (s1 + s2 + s3 + s4) * 0.25;
		col = mix(col, blurred, clamp(intensidad_trauma * 0.65, 0.0, 0.65));
	}

	// 2. Viñeta cinematográfica de cámara lenta (fría/ámbar sutil)
	if (intensidad_slowmo > 0.01) {
		float luma = dot(col, vec3(0.299, 0.587, 0.114));
		vec3 desat = mix(col, vec3(luma) * vec3(0.92, 0.98, 1.06), intensidad_slowmo * 0.34);
		float vig_sm = smoothstep(0.32, 0.85, dist) * intensidad_slowmo * 0.42;
		col = mix(desat, vec3(0.03, 0.05, 0.09), vig_sm);
	}

	// 3. Viñeta roja/oscura pulsante de conmoción
	if (intensidad_trauma > 0.01) {
		float pulse = 0.72 + 0.28 * sin(tiempo_real * 6.2);
		float vig_t = smoothstep(0.18, 0.82, dist) * intensidad_trauma * pulse;
		col = mix(col, vec3(0.28, 0.03, 0.02), vig_t * 0.68);
	}

	// 4. Cierre suave de párpados / desmayo a negro
	if (parpadeo_negro > 0.005) {
		float y_dist = abs(uv.y - 0.5) * 2.0;
		float apertura = max(0.0, 1.0 - parpadeo_negro * 1.18);
		float mascara = smoothstep(apertura - 0.18, apertura + 0.08, y_dist);
		float negro_total = clamp(max(mascara, smoothstep(0.75, 1.0, parpadeo_negro)), 0.0, 1.0);
		col = mix(col, vec3(0.0), negro_total);
	}

	float alpha_final = clamp(max(max(intensidad_trauma * 0.98, parpadeo_negro), intensidad_slowmo * 0.75), 0.0, 1.0);
	COLOR = vec4(col, alpha_final);
}
