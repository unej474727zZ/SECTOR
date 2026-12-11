shader_type canvas_item;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear;
uniform float intensidad : hint_range(0.0, 1.0) = 0.0;
uniform float ganancia : hint_range(1.0, 4.5) = 2.65;
uniform float tiempo = 0.0;

float hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

void fragment() {
	if (intensidad <= 0.005) {
		discard;
	}

	vec2 uv = SCREEN_UV;
	vec3 orig = texture(screen_tex, uv).rgb;

	// Amplificación de luminancia tipo tubo intensificador de imagen Gen-3 (fósforo verde militar)
	float luma = dot(orig, vec3(0.299, 0.587, 0.114));
	float amp = pow(clamp(luma * ganancia + 0.055, 0.0, 1.0), 0.72);

	// Resaltar fuentes brillantes (láseres, explosiones, faros, siluetas) con bloom suave
	float highlight = smoothstep(0.62, 1.0, luma);

	// Grano fino animado y líneas de escaneo tácticas
	float grain = (hash12(floor(uv * vec2(420.0, 240.0)) + vec2(fract(tiempo * 17.3) * 100.0)) - 0.5) * 0.085;
	float scan = sin(uv.y * 540.0) * 0.024;
	float val = clamp(amp + grain + scan, 0.0, 1.0);

	// Paleta fósforo verde militar con picos verde-blanco
	vec3 nvg = vec3(val * 0.16, val * 1.06, val * 0.34) + vec3(0.45, 0.65, 0.45) * highlight * 0.52;

	// Viñeta binocular suave de gafas NVG
	vec2 c = (uv - vec2(0.5)) * vec2(1.18, 1.0);
	float r = length(c);
	float visor = 1.0 - smoothstep(0.48, 0.80, r);
	nvg *= mix(0.28, 1.0, visor);

	vec3 final_col = mix(orig, nvg, intensidad);
	COLOR = vec4(final_col, intensidad);
}
