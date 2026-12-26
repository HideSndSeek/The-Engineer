shader_type canvas_item;

// Zero-blur crisp 1080p Character Select shader for The Engineer (v4 zero-blue palette).
// ZERO UV warping -> her face, hair, outfit, and gears remain 100% razor sharp!
// Ear/ahoge flicks and eye blinks/smiles are driven by crisp articulated overlay sprites.
uniform float sharpness : hint_range(0.0, 0.4) = 0.16;
uniform float hover_glow : hint_range(0.0, 1.0) = 0.0;
uniform float reveal_flash : hint_range(0.0, 1.0) = 0.0;

varying vec4 v_modulate;

void vertex() {
    v_modulate = COLOR;
}

float gauss2d(vec2 p, vec2 center, vec2 radius) {
    vec2 d = (p - center) / radius;
    return exp(-dot(d, d));
}

void fragment() {
    float t = TIME;
    vec2 uv = UV;
    vec4 base_col = texture(TEXTURE, uv);

    // 1. Subtle 4-tap unsharp clarity so smooth parallax & reveal zoom never soften ink lines
    if (sharpness > 0.001) {
        vec2 px = TEXTURE_PIXEL_SIZE;
        vec3 avg = (
            texture(TEXTURE, uv + vec2(px.x, 0.0)).rgb +
            texture(TEXTURE, uv - vec2(px.x, 0.0)).rgb +
            texture(TEXTURE, uv + vec2(0.0, px.y)).rgb +
            texture(TEXTURE, uv - vec2(0.0, px.y)).rgb
        ) * 0.25;
        base_col.rgb = clamp(base_col.rgb + (base_col.rgb - avg) * sharpness, 0.0, 1.0);
    }

    // 2. Living starlight & holographic core luminescence (strict zero-blue amethyst/sakura/gold)
    float char_mask = smoothstep(0.41, 0.50, uv.x);
    float core_pulse = 0.5 + 0.5 * sin(t * 2.9);
    float wrench_core = gauss2d(uv, vec2(0.885, 0.176), vec2(0.048, 0.078));
    float gauntlet_glow = gauss2d(uv, vec2(0.828, 0.452), vec2(0.048, 0.075));
    float gear_glow = gauss2d(uv, vec2(0.560, 0.245), vec2(0.044, 0.070));
    float goggle_glint = gauss2d(uv, vec2(0.665, 0.155), vec2(0.055, 0.045));

    float glint_wave = pow(max(0.0, sin(t * 1.45 + uv.x * 9.0 - uv.y * 6.0)), 6.0);
    vec3 star_tint = vec3(1.0, 0.78, 0.94);
    vec3 gold_tint = vec3(1.0, 0.88, 0.62);

    float boost = 1.0 + hover_glow * 1.35;
    base_col.rgb += star_tint * wrench_core * (0.12 + 0.16 * core_pulse) * boost;
    base_col.rgb += vec3(0.95, 0.65, 1.0) * gauntlet_glow * (0.07 + 0.09 * (1.0 - core_pulse)) * boost;
    base_col.rgb += vec3(1.0, 0.68, 0.92) * gear_glow * (0.06 + 0.08 * core_pulse);
    base_col.rgb += gold_tint * goggle_glint * glint_wave * 0.18;

    // 3. Dramatic entrance starlight reveal bloom
    if (reveal_flash > 0.001) {
        base_col.rgb += mix(star_tint, gold_tint, 0.4) * reveal_flash * 0.22 * (0.35 + 0.65 * char_mask);
    }

    COLOR = base_col * v_modulate;
}
