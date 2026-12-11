shader_type canvas_item;

uniform float intensidad : hint_range(0.0, 1.0) = 0.0;
uniform float tiempo = 0.0;

void fragment() {
	if (intensidad <= 0.005) {
		discard;
	}

	vec2 uv = UV;
	vec2 centrado = uv * 2.0 - vec2(1.0);
	float dist_borde = length(centrado);

	// Viñeta holográfica azul táctica en bordes
	float vineta = smoothstep(0.58, 1.28, dist_borde);

	// Scanlines horizontales muy sutiles + barrido lento de satélite
	float scan = sin(uv.y * 360.0 + tiempo * 2.2) * 0.5 + 0.5;
	float barrido = smoothstep(0.04, 0.0, abs(fract(uv.y - tiempo * 0.14) - 0.5));

	// Cuadrícula sutil en bordes (centro despejado para ver La Coromoto nítida)
	vec2 grid_uv = abs(fract(uv * vec2(22.0, 13.0) - 0.5) - 0.5);
	float grid = (1.0 - smoothstep(0.0, 0.018, min(grid_uv.x, grid_uv.y))) * vineta;

	vec3 col = vec3(0.10, 0.62, 0.96);
	float alpha = (0.06 + vineta * 0.28 + scan * 0.025 + barrido * 0.06 + grid * 0.14) * intensidad;
	COLOR = vec4(col, clamp(alpha, 0.0, 0.52));
}
