shader_type canvas_item;

// Zero-blur crisp anime shader for The Engineer's articulated rig.
// NO UV warping -> 100% razor-sharp ink lines at every animation frame!
// FIXED Godot 4 COLOR handling: use varying v_modulate from vertex() instead of
// multiplying base_col * COLOR (which squared RGB^2 and darkened combat sprites!).
uniform float sharpness : hint_range(0.0, 0.5) = 0.20;
uniform float brightness : hint_range(0.8, 1.35) = 1.06;
uniform float torque_glow : hint_range(0.0, 1.0) = 0.0;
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
        // 1. Subtle 4-tap unsharp mask for razor-crisp anime lineart during scaling & rotation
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

        // Gentle combat stage illumination boost so anime colors pop cleanly in dark StS2 arenas
        base_col.rgb = clamp(base_col.rgb * brightness, 0.0, 1.0);

        // 2. High Torque subtle amethyst-gold shimmer sheen (ZERO blue)
        if (torque_glow > 0.02) {
            float wave = 0.5 + 0.5 * sin(TIME * 4.6 - UV.y * 8.0);
            base_col.rgb += vec3(0.94, 0.62, 1.0) * torque_glow * (0.04 + 0.07 * wave);
        }

        // 3. Warm rose-amber campfire rim flicker (smoothly extinguishes via HideFlameGlow)
        if (campfire_glow > 0.01) {
            float flick = 0.72 + 0.28 * sin(TIME * 5.4) * sin(TIME * 2.9 + 1.1);
            float warm_side = smoothstep(0.15, 0.90, UV.x);
            base_col.rgb += vec3(1.0, 0.56, 0.32) * campfire_glow * (0.10 + 0.14 * warm_side) * flick;
        }

        // 4. Cool twilight desaturation for Death collapsed pose
        if (desaturate > 0.005) {
            float g = dot(base_col.rgb, vec3(0.299, 0.587, 0.114));
            vec3 muted = vec3(g * 0.88, g * 0.82, g * 0.98);
            base_col.rgb = mix(base_col.rgb, muted, desaturate);
        }

        // 5. Snappy action / hit / smith flash
        if (flash_amount > 0.005) {
            base_col.rgb = mix(base_col.rgb, flash_color.rgb, clamp(flash_amount * 0.65, 0.0, 0.85));
        }
    }

    COLOR = base_col * v_modulate;
}
