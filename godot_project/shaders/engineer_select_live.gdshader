shader_type canvas_item;

// Live2D-style multi-zone procedural animation shader for The Engineer's
// 1920x1080 v4 Anime Character Select Splash Art (zero-blue amethyst/sakura/gold).
uniform sampler2D blink_tex : filter_linear_mipmap;
uniform float blink : hint_range(0.0, 1.0) = 0.0;
uniform float ear_twitch_l : hint_range(-1.0, 1.0) = 0.0;
uniform float ear_twitch_r : hint_range(-1.0, 1.0) = 0.0;
uniform float hover_glow : hint_range(0.0, 1.0) = 0.0;
uniform float reveal_flash : hint_range(0.0, 1.0) = 0.0;

float gauss2d(vec2 p, vec2 center, vec2 radius) {
    vec2 d = (p - center) / radius;
    return exp(-dot(d, d));
}

void fragment() {
    float t = TIME;
    vec2 uv = UV;
    vec2 offset = vec2(0.0);

    // Character lives on right half (x > 0.42); keep left UI backdrop rock steady.
    float char_mask = smoothstep(0.41, 0.50, uv.x);

    // Protect face sharpness (eyes/mouth/nose around 0.668, 0.258) from shear waves.
    float face_guard = 1.0 - 0.92 * gauss2d(uv, vec2(0.670, 0.258), vec2(0.068, 0.088));

    // 1. Smooth organic breathing & weightless upper-body poise (period ~3.6s)
    float breath = sin(t * 1.75);
    float breath2 = sin(t * 0.92 + 0.7);
    float upper_weight = smoothstep(0.84, 0.22, uv.y) * char_mask;
    // Gentle vertical rise + subtle chest expand
    offset.y -= breath * 0.0024 * upper_weight;
    offset.x -= breath2 * 0.0012 * upper_weight;

    float chest_mask = gauss2d(uv, vec2(0.665, 0.440), vec2(0.090, 0.110)) * face_guard;
    offset.x += (uv.x - 0.665) * breath * 0.016 * chest_mask;

    // 2. Ahoge (top hair curl at 0.658, 0.095) springy bob
    float ahoge_mask = gauss2d(uv, vec2(0.658, 0.095), vec2(0.028, 0.042));
    offset.x += sin(t * 2.65 - 0.5) * 0.0036 * ahoge_mask;
    offset.y += cos(t * 1.75) * 0.0018 * ahoge_mask;

    // 3. Cute localized Cat-Ear Twitches (strictly above goggles)
    float above_goggles = smoothstep(0.175, 0.130, uv.y);
    float ear_l_mask = gauss2d(uv, vec2(0.610, 0.128), vec2(0.036, 0.052)) * above_goggles;
    float ear_r_mask = gauss2d(uv, vec2(0.718, 0.094), vec2(0.036, 0.056)) * above_goggles;
    offset += vec2(-0.0055, 0.0042) * ear_twitch_l * ear_l_mask;
    offset += vec2(0.0055, 0.0042) * ear_twitch_r * ear_r_mask;

    // 4. Flowing long lavender-pink hair tendrils (left & right streams)
    float hair_l = gauss2d(uv, vec2(0.540, 0.540), vec2(0.075, 0.170)) * face_guard;
    float hair_r = gauss2d(uv, vec2(0.815, 0.505), vec2(0.075, 0.185)) * face_guard;
    float hair_wave_l = sin(t * 2.10 - uv.y * 13.0 + uv.x * 5.0);
    float hair_wave_r = sin(t * 2.10 - uv.y * 13.0 + uv.x * 5.0 + 1.3);
    offset.x += hair_wave_l * 0.0042 * hair_l + hair_wave_r * 0.0040 * hair_r;
    offset.y += cos(t * 1.90 - uv.y * 10.0) * 0.0015 * (hair_l + hair_r);

    // 5. Lush fluffy cat tail graceful S-curve swish (0.76..0.95, 0.56..0.85)
    float tail_tip = smoothstep(0.75, 0.93, uv.x) * gauss2d(uv, vec2(0.865, 0.705), vec2(0.110, 0.155));
    float tail_wave = sin(t * 1.55 - (uv.x - 0.74) * 10.5);
    offset.y += tail_wave * 0.0095 * tail_tip;
    offset.x += cos(t * 1.55 - (uv.x - 0.74) * 10.5) * 0.0038 * tail_tip;

    // 6. Starry pleated skirt hem & trailing starry ribbons breeze
    float skirt_mask = gauss2d(uv, vec2(0.640, 0.740), vec2(0.145, 0.130)) * smoothstep(0.58, 0.72, uv.y);
    offset.x += sin(t * 2.25 - uv.x * 14.0) * 0.0028 * skirt_mask;
    offset.y += cos(t * 2.05 - uv.y * 10.0) * 0.0014 * skirt_mask;

    // 7. Floating pink holographic gear levitation bob (0.560, 0.245)
    float gear_bob = gauss2d(uv, vec2(0.560, 0.245), vec2(0.055, 0.085));
    offset.y += sin(t * 2.35) * 0.0048 * gear_bob;

    vec2 sample_uv = clamp(uv + offset, vec2(0.001), vec2(0.999));
    vec4 base_col = texture(TEXTURE, sample_uv);

    // 8. Pixel-locked anime blinking eyes (tracks breathing & micro-sway cleanly!)
    if (blink > 0.005) {
        vec4 blink_col = texture(blink_tex, sample_uv);
        float ba = blink_col.a * smoothstep(0.0, 1.0, blink);
        base_col.rgb = mix(base_col.rgb, blink_col.rgb, ba);
    }

    // 9. Living starlight & holographic core luminescence (ZERO blue — sakura/violet/gold!)
    float core_pulse = 0.5 + 0.5 * sin(t * 2.9);
    float wrench_core = gauss2d(sample_uv, vec2(0.885, 0.176), vec2(0.048, 0.078));
    float gauntlet_glow = gauss2d(sample_uv, vec2(0.828, 0.452), vec2(0.048, 0.075));
    float gear_glow = gauss2d(sample_uv, vec2(0.560, 0.245), vec2(0.044, 0.070));
    float goggle_glint = gauss2d(sample_uv, vec2(0.665, 0.155), vec2(0.055, 0.045));

    float glint_wave = pow(max(0.0, sin(t * 1.45 + sample_uv.x * 9.0 - sample_uv.y * 6.0)), 6.0);
    vec3 star_tint = vec3(1.0, 0.78, 0.94);
    vec3 gold_tint = vec3(1.0, 0.88, 0.62);

    float boost = 1.0 + hover_glow * 1.35;
    base_col.rgb += star_tint * wrench_core * (0.12 + 0.16 * core_pulse) * boost;
    base_col.rgb += vec3(0.95, 0.65, 1.0) * gauntlet_glow * (0.07 + 0.09 * (1.0 - core_pulse)) * boost;
    base_col.rgb += vec3(1.0, 0.68, 0.92) * gear_glow * (0.06 + 0.08 * core_pulse);
    base_col.rgb += gold_tint * goggle_glint * glint_wave * 0.16;

    // 10. Dramatic entrance starlight reveal sweep
    if (reveal_flash > 0.001) {
        base_col.rgb += mix(star_tint, gold_tint, 0.4) * reveal_flash * 0.24 * (0.35 + 0.65 * char_mask);
    }

    COLOR = base_col * COLOR;
}
