shader_type canvas_item;

// Live2D-style ground-anchored procedural animation shader for The Engineer's
// 768x768 combat, rest site, and merchant standing sprite.
uniform sampler2D blink_tex : filter_linear_mipmap;
uniform float blink : hint_range(0.0, 1.0) = 0.0;
uniform float ear_twitch_l : hint_range(-1.0, 1.0) = 0.0;
uniform float ear_twitch_r : hint_range(-1.0, 1.0) = 0.0;
uniform float torque_glow : hint_range(0.0, 1.0) = 0.0;
uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec4 flash_color : source_color = vec4(1.0, 0.86, 0.95, 1.0);
uniform float campfire_glow : hint_range(0.0, 1.0) = 0.0;
uniform float motion_boost : hint_range(0.0, 2.0) = 1.0;

float gauss2d(vec2 p, vec2 center, vec2 radius) {
    vec2 d = (p - center) / radius;
    return exp(-dot(d, d));
}

void fragment() {
    float t = TIME;
    vec2 uv = UV;
    vec2 offset = vec2(0.0);

    // Anchor both boots solid to the floor (y > 0.84 stays 100% locked!)
    float ground_pin = smoothstep(0.86, 0.50, uv.y) * motion_boost;
    // Keep face razor sharp
    float face_guard = 1.0 - 0.92 * gauss2d(uv, vec2(0.505, 0.205), vec2(0.090, 0.080));

    // 1. Energetic combat idle breathing & poise bounce (period ~2.6s)
    float breath = sin(t * 2.40);
    float sway = sin(t * 1.20 + 0.4);
    offset.y -= breath * 0.0052 * ground_pin;
    offset.x -= sway * 0.0032 * ground_pin * smoothstep(0.75, 0.20, uv.y);

    // Subtle chest expansion on inhale
    float chest_mask = gauss2d(uv, vec2(0.50, 0.36), vec2(0.12, 0.10)) * face_guard * motion_boost;
    offset.x += (uv.x - 0.50) * breath * 0.018 * chest_mask;

    // 2. Ahoge (top hair curl at 0.50, 0.065) springy bounce
    float ahoge_mask = gauss2d(uv, vec2(0.505, 0.065), vec2(0.042, 0.042)) * motion_boost;
    offset.x += sin(t * 3.1 - 0.6) * 0.0065 * ahoge_mask;
    offset.y += cos(t * 2.4) * 0.0035 * ahoge_mask;

    // 3. Cute Cat-Ear Twitches (strictly above goggles)
    float above_goggles = smoothstep(0.135, 0.095, uv.y) * motion_boost;
    float ear_l_mask = gauss2d(uv, vec2(0.435, 0.082), vec2(0.055, 0.055)) * above_goggles;
    float ear_r_mask = gauss2d(uv, vec2(0.575, 0.100), vec2(0.055, 0.055)) * above_goggles;
    offset += vec2(-0.009, 0.007) * ear_twitch_l * ear_l_mask;
    offset += vec2(0.009, 0.007) * ear_twitch_r * ear_r_mask;

    // 4. Fluffy Cat Tail S-curve swish (viewer's left: x in [0.06, 0.34], y in [0.43, 0.68])
    float tail_tip = smoothstep(0.35, 0.10, uv.x) * gauss2d(uv, vec2(0.185, 0.560), vec2(0.140, 0.130)) * motion_boost;
    float tail_wave = sin(t * 2.15 - (0.35 - uv.x) * 11.0);
    offset.y += tail_wave * 0.0155 * tail_tip;
    offset.x += cos(t * 2.15 - (0.35 - uv.x) * 11.0) * 0.0055 * tail_tip;

    // 5. Flowing lavender-pink hair tendrils (left & right)
    float hair_l = gauss2d(uv, vec2(0.285, 0.390), vec2(0.110, 0.135)) * face_guard * motion_boost;
    float hair_r = gauss2d(uv, vec2(0.640, 0.440), vec2(0.085, 0.115)) * face_guard * motion_boost;
    offset.x += sin(t * 2.55 - uv.y * 12.0) * 0.0068 * hair_l;
    offset.x += sin(t * 2.55 - uv.y * 12.0 + 1.2) * 0.0055 * hair_r;
    offset.y += cos(t * 2.40 - uv.y * 9.0) * 0.0028 * (hair_l + hair_r);

    // 6. Starry skirt ribbons flutter
    float ribbon_l = gauss2d(uv, vec2(0.295, 0.685), vec2(0.080, 0.085)) * motion_boost;
    float ribbon_r = gauss2d(uv, vec2(0.665, 0.645), vec2(0.075, 0.080)) * motion_boost;
    offset.x += sin(t * 2.65 - uv.y * 14.0) * 0.0060 * (ribbon_l + ribbon_r);

    // 7. Great-Wrench star-core head poise bob (0.835, 0.185)
    float wrench_head = gauss2d(uv, vec2(0.820, 0.195), vec2(0.135, 0.135)) * motion_boost;
    offset.y -= sin(t * 2.40 - 0.35) * 0.0065 * wrench_head;

    vec2 sample_uv = uv + offset;
    vec4 base_col = vec4(0.0);
    if (sample_uv.x >= 0.0 && sample_uv.x <= 1.0 && sample_uv.y >= 0.0 && sample_uv.y <= 1.0) {
        base_col = texture(TEXTURE, sample_uv);
        // 8. Pixel-locked anime eye blink overlay
        if (blink > 0.005 && base_col.a > 0.05) {
            vec4 blink_col = texture(blink_tex, sample_uv);
            float ba = blink_col.a * smoothstep(0.0, 1.0, blink);
            base_col.rgb = mix(base_col.rgb, blink_col.rgb, ba);
        }
    }

    if (base_col.a > 0.02) {
        // 9. Pulsing ✦ Great-Wrench star-core & Torque power charge glow!
        float pulse = 0.5 + 0.5 * sin(t * (3.2 + torque_glow * 4.5));
        float star_core = gauss2d(sample_uv, vec2(0.836, 0.184), vec2(0.068, 0.072));
        vec3 core_tint = mix(vec3(1.0, 0.76, 0.94), vec3(1.0, 0.90, 0.56), 0.35 + 0.45 * torque_glow);
        base_col.rgb += core_tint * star_core * (0.14 + 0.18 * pulse + 0.48 * torque_glow);

        // High Torque subtle amethyst-gold rim sheen across character
        if (torque_glow > 0.02) {
            float rim_wave = 0.5 + 0.5 * sin(t * 5.0 - sample_uv.y * 12.0);
            base_col.rgb += vec3(0.92, 0.58, 1.0) * torque_glow * (0.06 + 0.09 * rim_wave);
        }

        // 10. Optional warm rose-amber campfire flicker at Rest Site
        if (campfire_glow > 0.01) {
            float flick = 0.65 + 0.35 * sin(t * 5.7) * sin(t * 3.1 + 1.2);
            float warm_side = smoothstep(0.20, 0.85, sample_uv.x) * smoothstep(0.10, 0.85, sample_uv.y);
            base_col.rgb += vec3(1.0, 0.58, 0.36) * campfire_glow * warm_side * flick * 0.22;
        }

        // 11. Action hit / cast flash
        if (flash_amount > 0.005) {
            base_col.rgb = mix(base_col.rgb, flash_color.rgb, clamp(flash_amount * 0.65, 0.0, 0.85));
        }
    }

    COLOR = base_col * COLOR;
}
