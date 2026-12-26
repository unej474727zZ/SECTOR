shader_type sky;

uniform sampler2D camera_tex : source_color, filter_linear;
uniform float has_camera = 0.0;
uniform float vr_split = 0.0;
uniform float tiempo = 0.0;

void sky() {
	vec2 uv = SCREEN_UV;
	if (vr_split > 0.5) {
		// En modo VR Box passthrough cada ojo recibe el encuadre limpio de la camara trasera
		uv.x = fract(uv.x * 2.0);
	}
	if (has_camera > 0.5) {
		vec3 cam = texture(camera_tex, uv).rgb;
		COLOR = cam;
	} else {
		// Fallback tactico en PC sin camara Android: fondo visor AR con rejilla radar suave
		vec2 g = abs(fract(uv * vec2(16.0, 9.0) - 0.5) - 0.5) / 0.03;
		float line = 1.0 - clamp(min(g.x, g.y), 0.0, 1.0);
		float scan = 0.5 + 0.5 * sin(uv.y * 120.0 - tiempo * 3.0);
		vec3 baseCol = mix(vec3(0.03, 0.07, 0.11), vec3(0.06, 0.14, 0.19), uv.y);
		COLOR = baseCol + vec3(0.04, 0.24, 0.28) * line * 0.45 + vec3(0.01, 0.04, 0.05) * scan;
	}
}
