shader_type spatial;
render_mode diffuse_lambert, specular_schlick_ggx;

uniform vec3 color_ladrillo : source_color = vec3(1.0, 0.94, 0.90);
uniform float hollin = 0.22;
uniform sampler2D tex_ladrillo : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;

varying vec3 v_world_pos;
varying vec3 v_world_normal;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.23);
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
}

void fragment() {
	vec3 wn = normalize(v_world_normal);
	vec3 an = abs(wn);

	// Proyección triplanar liviana para ladrillo / bloque de arcilla PBR (1 tile = 1.6m x 1.6m)
	vec2 p;
	vec3 tang;
	vec3 binorm;
	if (an.y > 0.65) {
		p = v_world_pos.xz;
		tang = vec3(1.0, 0.0, 0.0);
		binorm = vec3(0.0, 0.0, 1.0);
	} else if (an.x > an.z) {
		p = v_world_pos.zy;
		tang = vec3(0.0, 0.0, 1.0);
		binorm = vec3(0.0, 1.0, 0.0);
	} else {
		p = v_world_pos.xy;
		tang = vec3(1.0, 0.0, 0.0);
		binorm = vec3(0.0, 1.0, 0.0);
	}

	vec2 uv_b = p * 0.625;
	vec4 lad = texture(tex_ladrillo, uv_b);
	vec3 ts_n = texture(normal_tex, uv_b).rgb * 2.0 - 1.0;

	float chamuscado = smoothstep(0.45, 0.88, noise2d(p * 1.4)) * hollin;
	vec3 col = lad.rgb * color_ladrillo * (1.0 - chamuscado * 0.75);

	vec3 wn_final = normalize(wn + (tang * ts_n.x + binorm * ts_n.y) * 1.15);
	NORMAL = normalize((VIEW_MATRIX * vec4(wn_final, 0.0)).xyz);

	ALBEDO = clamp(col, 0.03, 1.0);
	ROUGHNESS = clamp(lad.a, 0.84, 0.98);
	METALLIC = 0.0;
}
