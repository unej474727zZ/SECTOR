shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;

// Shader ultra-ligero de embudo Tornado EF-4 para Maracay Destructible (1 draw call, GLES3 móvil + PC)
uniform sampler2D tex_ruido : filter_linear, repeat_enable;
uniform float tiempo = 0.0;
uniform float intensidad : hint_range(0.0, 1.0) = 1.0;
uniform float flash_relampago : hint_range(0.0, 1.0) = 0.0;
uniform float luz_dia : hint_range(0.0, 1.0) = 0.4;

varying float v_h;
varying vec2 v_uv;
varying float v_fresnel;

void vertex() {
	// CylinderMesh de altura 120m centrado en Y=0 -> h in [0..1]
	float h = clamp((VERTEX.y + 60.0) / 120.0, 0.0, 1.0);
	v_h = h;
	v_uv = UV;

	// Perfil de trompeta ciclónica: base estrecha y corona ancha fusionándose con la nube pared
	float perfil = mix(0.62, 1.48, pow(h, 1.45));
	VERTEX.x *= perfil;
	VERTEX.z *= perfil;

	// Balanceo orgánico del embudo con el tiempo
	float osc1 = sin(h * 4.4 - tiempo * 2.1);
	float osc2 = cos(h * 3.1 - tiempo * 1.65);
	float amp = (0.8 + h * 5.8) * intensidad;
	VERTEX.x += osc1 * amp;
	VERTEX.z += osc2 * amp * 0.78;

	vec3 view_dir = normalize(CAMERA_POSITION_WORLD - (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz);
	vec3 world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_fresnel = 1.0 - abs(dot(view_dir, world_n));
}

void fragment() {
	// Doble espiral de polvo/nubes girando a gran velocidad angular
	vec2 uv1 = vec2(v_uv.x * 3.0 - tiempo * 1.75 + v_h * 1.4, v_h * 2.2 - tiempo * 0.75);
	vec2 uv2 = vec2(v_uv.x * 5.0 - tiempo * 2.65 - v_h * 0.9, v_h * 3.6 - tiempo * 1.15);

	float n1 = texture(tex_ruido, uv1).r;
	float n2 = texture(tex_ruido, uv2).r;
	float remolino = n1 * 0.62 + n2 * 0.38;

	// Polvo terroso en la base, gris tormentoso oscuro en el cuerpo, toque verdoso/ciclónico en altura
	vec3 col_polvo = vec3(0.24, 0.21, 0.18);
	vec3 col_nucleo = vec3(0.11, 0.13, 0.16);
	vec3 col_borde = vec3(0.30, 0.35, 0.38);

	float brillo_dia = mix(0.42, 1.05, luz_dia);
	vec3 base_col = mix(col_nucleo, col_borde, smoothstep(0.32, 0.80, remolino));
	base_col = mix(col_polvo, base_col, smoothstep(0.04, 0.24, v_h));
	base_col *= brillo_dia;

	// Destello de relámpagos iluminando el interior del vórtice
	base_col = mix(base_col, vec3(0.76, 0.85, 1.0), flash_relampago * (0.35 + remolino * 0.45));

	float fade_abajo = smoothstep(0.0, 0.05, v_h);
	float fade_arriba = 1.0 - smoothstep(0.84, 1.0, v_h);
	float fade_borde = 1.0 - smoothstep(0.65, 0.98, v_fresnel);
	float densidad = smoothstep(0.20, 0.78, remolino + (1.0 - v_fresnel) * 0.34);

	ALBEDO = base_col;
	ALPHA = clamp(densidad * fade_abajo * fade_arriba * fade_borde * 0.90 * intensidad, 0.0, 0.92);
}
