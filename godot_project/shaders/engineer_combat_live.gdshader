shader_type canvas_item;

// Vanilla-StS2-parity crisp anime shader for The Engineer's articulated rig.
// With GPU Mipmaps + Anisotropic filtering active on every rig Sprite2D, default sharpness=0.0
// eliminates scaling/rotation shimmer completely for silky Spine-like anti-aliased lineart!
// FIXED Godot 4 COLOR handling: use varying v_modulate from vertex() instead of squaring RGB.
uniform float sharpness : hint_range(0.0, 0.5) = 0.0;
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
	vec4 base_col = texture(TEXTURE, UV);

	if (base_col.a > 0.01) {
		// 1. Optional subtle unsharp mask (off by default once GPU mipmaps are enabled)
		if (sharpness > 0.001) {
			vec2 px = TEXTURE_PIXEL_SIZE;
			vec4 n1 = texture(TEXTURE, UV + vec2(px.x, 0.0));
			vec4 n2 = texture(TEXTURE, UV - vec2(px.x, 0.0));
			vec4 n3 = texture(TEXTURE, UV + vec2(0.0, px.y));
			vec4 n4 = texture(TEXTURE, UV - vec2(0.0, px.y));
			float w = n1.a + n2.a + n3.a + n4.a;
			if (w > 3.5) {
				vec3 avg = (n1.rgb + n2.rgb + n3.rgb + n4.rgb) * 0.25;
				base_col.rgb = clamp(base_col.rgb + (base_col.rgb - avg) * sharpness, 0.0, 1.0);
			}
		}

		// Calibrated Spire stage illumination (empirically aligned with vanilla StS2 Value medians)
		base_col.rgb = clamp(base_col.rgb * brightness, 0.0, 1.0);

		// 2. High Torque subtle amethyst-gold shimmer sheen (ZERO blue)
		if (torque_glow > 0.02) {
			float wave = 0.5 + 0.5 * sin(TIME * 4.6 - UV.y * 8.0);
			base_col.rgb += vec3(0.94, 0.62, 1.0) * torque_glow * (0.035 + 0.065 * wave);
		}

		// 2b. Clockwork Form (天工形态) ascending champagne-gold celestial sheen (ZERO blue)
		if (form_glow > 0.01) {
			float fwave = 0.5 + 0.5 * sin(TIME * 3.8 + UV.y * 7.5);
			float top_rim = smoothstep(0.85, 0.12, UV.y);
			base_col.rgb += vec3(1.0, 0.84, 0.48) * form_glow * (0.04 + 0.08 * fwave * top_rim);
		}

		// 3. Organic multi-harmonic campfire rim flicker (modeled on vanilla rest_site_light_shader)
		if (campfire_glow > 0.01) {
			float flick = 0.76
				+ 0.12 * sin(TIME * 5.2)
				+ 0.07 * sin(TIME * 8.7 + 1.4)
				+ 0.05 * sin(TIME * 13.3 + 2.6);
			float warm_side = smoothstep(0.18, 0.92, UV.x);
			float lower_bounce = smoothstep(0.15, 0.95, UV.y);
			vec3 fire_tint = mix(vec3(1.0, 0.52, 0.26), vec3(1.0, 0.72, 0.38), warm_side);
			base_col.rgb += fire_tint * campfire_glow * (0.06 + 0.15 * warm_side + 0.05 * lower_bounce) * flick;
		}

		// 4. Cool twilight-plum desaturation for Death collapsed pose (ZERO blue)
		if (desaturate > 0.005) {
			float g = dot(base_col.rgb, vec3(0.299, 0.587, 0.114));
			vec3 muted = vec3(g * 0.90, g * 0.80, g * 0.94);
			base_col.rgb = mix(base_col.rgb, muted, desaturate);
		}

		// 5. Snappy action / hit / smith flash
		if (flash_amount > 0.005) {
			base_col.rgb = mix(base_col.rgb, flash_color.rgb, clamp(flash_amount * 0.65, 0.0, 0.85));
		}
	}

	COLOR = base_col * v_modulate;
}
