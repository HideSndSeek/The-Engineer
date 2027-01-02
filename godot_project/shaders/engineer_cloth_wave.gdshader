shader_type canvas_item;

// Vanilla-Spine-inspired root-pinned silk wave shader for The Engineer's soft secondary parts
// (Tail, BackHairL, BackHairR, RibbonL, RibbonR).
// - Strictly 0.0 px displacement at `pin_uv` -> ZERO seam detachment from head/hip/waist!
// - Smooth quadratic S-curve bend toward the free tip inside the 20px transparent border -> ZERO clipping!
// - Shares identical lighting/torque/campfire/flash/desaturate shading with engineer_combat_live.gdshader.
uniform vec2 pin_uv = vec2(0.5, 0.15);
uniform vec2 wave_axis = vec2(1.0, 0.0);
uniform float wave_amp : hint_range(0.0, 0.06) = 0.020;
uniform float wave_freq : hint_range(0.5, 6.0) = 2.4;
uniform float wave_phase : hint_range(0.0, 6.283) = 0.0;
uniform float bend_impulse : hint_range(-0.055, 0.055) = 0.0;

uniform float brightness : hint_range(0.8, 1.35) = 0.97;
uniform float torque_glow : hint_range(0.0, 1.0) = 0.0;
uniform float form_glow : hint_range(0.0, 1.0) = 0.0;
uniform float campfire_glow : hint_range(0.0, 1.0) = 0.0;
uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec4 flash_color : source_color = vec4(1.0, 0.88, 0.96, 1.0);
uniform float desaturate : hint_range(0.0, 1.0) = 0.0;

varying vec4 v_modulate;

void vertex() {
	v_modulate = COLOR;
}

void fragment() {
	vec2 delta = UV - pin_uv;
	float dist = clamp(length(delta), 0.0, 1.0);
	// Strictly pinned at attachment root (w == 0 for dist <= 0.08), smooth quadratic curve to free tip!
	float w = smoothstep(0.08, 0.92, dist);
	float ripple = sin(TIME * wave_freq - dist * 5.0 + wave_phase) * wave_amp;
	float bend = (w * w) * (ripple + bend_impulse);

	vec2 axis_n = normalize(wave_axis + vec2(0.0001, 0.0));
	vec2 warped_uv = UV + axis_n * bend;

	vec4 base_col = vec4(0.0);
	if (warped_uv.x >= 0.0 && warped_uv.x <= 1.0 && warped_uv.y >= 0.0 && warped_uv.y <= 1.0) {
		base_col = texture(TEXTURE, warped_uv);
	}

	if (base_col.a > 0.01) {
		base_col.rgb = clamp(base_col.rgb * brightness, 0.0, 1.0);

		if (torque_glow > 0.02) {
			float wave = 0.5 + 0.5 * sin(TIME * 4.6 - warped_uv.y * 8.0);
			base_col.rgb += vec3(0.94, 0.62, 1.0) * torque_glow * (0.035 + 0.065 * wave);
		}

		if (form_glow > 0.01) {
			float fwave = 0.5 + 0.5 * sin(TIME * 3.8 + warped_uv.y * 7.5);
			float top_rim = smoothstep(0.85, 0.12, warped_uv.y);
			base_col.rgb += vec3(1.0, 0.84, 0.48) * form_glow * (0.04 + 0.08 * fwave * top_rim);
		}

		if (campfire_glow > 0.01) {
			float flick = 0.76
				+ 0.12 * sin(TIME * 5.2)
				+ 0.07 * sin(TIME * 8.7 + 1.4)
				+ 0.05 * sin(TIME * 13.3 + 2.6);
			float warm_side = smoothstep(0.18, 0.92, warped_uv.x);
			float lower_bounce = smoothstep(0.15, 0.95, warped_uv.y);
			vec3 fire_tint = mix(vec3(1.0, 0.52, 0.26), vec3(1.0, 0.72, 0.38), warm_side);
			base_col.rgb += fire_tint * campfire_glow * (0.06 + 0.15 * warm_side + 0.05 * lower_bounce) * flick;
		}

		if (desaturate > 0.005) {
			float g = dot(base_col.rgb, vec3(0.299, 0.587, 0.114));
			vec3 muted = vec3(g * 0.90, g * 0.80, g * 0.94);
			base_col.rgb = mix(base_col.rgb, muted, desaturate);
		}

		if (flash_amount > 0.005) {
			base_col.rgb = mix(base_col.rgb, flash_color.rgb, clamp(flash_amount * 0.65, 0.0, 0.85));
		}
	}

	COLOR = base_col * v_modulate;
}
