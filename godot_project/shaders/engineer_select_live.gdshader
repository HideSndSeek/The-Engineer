shader_type canvas_item;

// Living Anime Character Select Shader for The Engineer (v5.1 - Flowing Hair + Elastic Pivot Cat Ears!)
// - True 2D pivot-rotated elastic cat-ear animation (cute idle wiggle + snappy spring flick, 0% goggle warp!)
// - Organic multi-harmonic traveling wind wave on long lavender hair, ahoge, skirt ribbon & fluffy cat tail
// - 100% rigid razor-sharp face, eyes, hands, corset & giant starlight wrench
// - Calm vanilla-StS2 Spine-style upper-body breathing loop (isolated from background brass gears!)
// - Pixel-exact UV-locked eye blink blended directly in shader space
// - Crisp emissive starlight shimmer strictly masked to wrench core, floating gear & gauntlet holo ring

uniform sampler2D flow_mask : filter_linear, repeat_disable;
uniform sampler2D blink_tex : filter_linear, repeat_disable;

uniform float wind_strength : hint_range(0.0, 2.0) = 1.18;
uniform float breath_strength : hint_range(0.0, 2.0) = 1.0;
uniform float blink_amount : hint_range(0.0, 1.0) = 0.0;
uniform float ear_twitch_l : hint_range(-1.5, 1.5) = 0.0;
uniform float ear_twitch_r : hint_range(-1.5, 1.5) = 0.0;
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

// Smooth aspect-correct 2D rotation around a pivot point in 2180x1200 UV space
vec2 rotate_uv_around(vec2 uv, vec2 pivot, float angle_rad) {
    const float aspect = 2180.0 / 1200.0;
    vec2 d = uv - pivot;
    d.x *= aspect;
    float c = cos(angle_rad);
    float s = sin(angle_rad);
    vec2 r = vec2(d.x * c - d.y * s, d.x * s + d.y * c);
    r.x /= aspect;
    return pivot + r;
}

void fragment() {
    float t = TIME;
    vec2 uv = UV;

    // 1. Calm vanilla-StS2 Spine-style upper-body breathing (4.3s smooth inhale/exhale)
    // Strictly isolated to Engineer's torso/head/shoulders (keeps background brass gears rock-solid!)
    float breath_cycle = sin(t * 1.46) * 0.5 + 0.5;
    float upper_x = smoothstep(0.47, 0.56, uv.x) * (1.0 - smoothstep(0.75, 0.84, uv.x));
    float upper_y = smoothstep(0.08, 0.19, uv.y) * (1.0 - smoothstep(0.58, 0.74, uv.y));
    float breath_mask = upper_x * upper_y;
    vec2 breath_disp = vec2(
        sin(t * 0.73) * 0.00045 * breath_mask * breath_strength,
        (breath_cycle - 0.5) * 0.0020 * breath_mask * breath_strength
    );

    // Base body-tracked UV (for crisp face & pixel-locked eye blink!)
    vec2 uv_body = clamp(uv + breath_disp, vec2(0.001), vec2(0.999));

    // 2. True 2D Pivot-Rotated Elastic Cat Ears ("猫耳也可以动"!)
    // Exact 2180x1200 UV coordinates (orig + pad(140, 120)):
    //   Left ear base pivot  ~(1218+140, 168+120) = (0.6229, 0.2400), ear center ~(0.606, 0.198)
    //   Right ear base pivot ~(1352+140, 146+120) = (0.6844, 0.2217), ear center ~(0.697, 0.168)
    //   Goggles sit below y > 0.215 (left) / y > 0.195 (right), so smoothstep keeps goggles 100% rigid!
    vec2 ear_l_pivot = vec2(0.6229, 0.2400);
    vec2 ear_r_pivot = vec2(0.6844, 0.2217);

    float ear_l_cone = gauss2d(uv_body, vec2(0.604, 0.198), vec2(0.024, 0.044))
                     * smoothstep(0.245, 0.195, uv_body.y)
                     * smoothstep(0.642, 0.614, uv_body.x);
    float ear_r_cone = gauss2d(uv_body, vec2(0.697, 0.168), vec2(0.026, 0.050))
                     * smoothstep(0.222, 0.168, uv_body.y)
                     * smoothstep(0.662, 0.688, uv_body.x);

    // Combine organic gentle ear wiggle + snappy spring-damper flick (up to ~12 degrees at tip!)
    float ang_l = ear_twitch_l * 0.21 * clamp(ear_l_cone * 1.45, 0.0, 1.0);
    float ang_r = ear_twitch_r * 0.22 * clamp(ear_r_cone * 1.45, 0.0, 1.0);

    vec2 uv_ear = uv_body;
    if (abs(ang_l) > 0.0005) {
        uv_ear = rotate_uv_around(uv_ear, ear_l_pivot, ang_l);
    }
    if (abs(ang_r) > 0.0005) {
        uv_ear = rotate_uv_around(uv_ear, ear_r_pivot, ang_r);
    }

    // 3. Sample silky Hair / Tail / Ribbon / Emissive flow weight mask
    vec4 fm = texture(flow_mask, uv_ear);
    float hair_w = fm.r;   // Long cascading lavender hair + ahoge
    float cloth_w = fm.g;  // Fluffy cat tail + trailing skirt ribbon
    float phase = fm.b;    // Root (0.0) -> Tip (1.0) traveling wave phase
    float em_w = fm.a;     // Wrench star core + floating gear + gauntlet holo ring

    // Gentle organic cosmic breeze with natural slow gust modulation
    float gust = 0.80 + 0.28 * sin(t * 0.65) + 0.14 * sin(t * 1.18 + 1.4);

    // Primary + secondary traveling harmonic wind waves along hair strands (root -> tip!)
    float hair_wave1 = sin(t * 2.35 - phase * 5.0 + uv.x * 4.5);
    float hair_wave2 = sin(t * 4.05 - phase * 7.8 + uv.y * 5.5) * 0.36;
    float hair_wave = (hair_wave1 + hair_wave2) * gust;

    // Quadratic tip easing keeps roots 100% locked while hair tips billow silkily in the wind!
    float hw = hair_w * (0.42 + 0.58 * hair_w) * wind_strength;
    vec2 hair_disp = vec2(
        (hair_wave * 0.0054 + 0.0014 * sin(t * 0.95) * gust) * hw,
        (cos(t * 2.10 - phase * 4.5) * 0.0038 - abs(hair_wave1) * 0.0011) * hw
    );

    // Sweeping cat-tail S-wave & fluttering skirt ribbon
    float tail_wave1 = sin(t * 1.85 - phase * 4.2);
    float tail_wave2 = sin(t * 3.25 - phase * 6.8) * 0.28;
    float cw = cloth_w * (0.42 + 0.58 * cloth_w) * wind_strength;
    vec2 cloth_disp = vec2(
        (tail_wave1 + tail_wave2) * 0.0048 * cw,
        cos(t * 1.85 - phase * 3.9) * 0.0058 * cw
    );

    vec2 final_uv = clamp(uv_ear - hair_disp - cloth_disp, vec2(0.001), vec2(0.999));
    vec4 col = texture(TEXTURE, final_uv);

    // 4. Pixel-exact in-shader Eye Blink (exact 2180x1200 rect of 200x135 blink)
    if (blink_amount > 0.005) {
        vec2 blink_origin = vec2(1335.0 / 2180.0, 330.0 / 1200.0);
        vec2 blink_size = vec2(200.0 / 2180.0, 135.0 / 1200.0);
        vec2 buv = (uv_body - blink_origin) / blink_size;
        if (buv.x >= 0.0 && buv.x <= 1.0 && buv.y >= 0.0 && buv.y <= 1.0) {
            vec4 bcol = texture(blink_tex, buv);
            float ba = clamp(bcol.a * blink_amount, 0.0, 1.0);
            col.rgb = mix(col.rgb, bcol.rgb, ba);
        }
    }

    // 5. Crisp living starlight luminescence ONLY on masked emissive elements (ZERO haze over blouse/face!)
    float pulse_a = 0.5 + 0.5 * sin(t * 2.65);
    float pulse_b = 0.5 + 0.5 * sin(t * 1.90 + 1.8);
    float shimmer = pow(max(0.0, sin(t * 1.55 + uv.x * 11.0 - uv.y * 7.0)), 7.0);
    float boost = 1.0 + hover_glow * 0.95;

    vec3 star_glow = mix(vec3(1.0, 0.76, 0.92), vec3(1.0, 0.89, 0.64), 0.35 + 0.35 * pulse_b);
    col.rgb += star_glow * em_w * (0.06 + 0.14 * pulse_a + 0.10 * shimmer) * boost;

    // Subtle goggle lens glint (clean warm specular sweep)
    float goggle_mask = gauss2d(uv_body, vec2(0.654, 0.232), vec2(0.042, 0.028));
    col.rgb += vec3(1.0, 0.90, 0.74) * goggle_mask * shimmer * 0.16;

    // Subtle clean entrance brightness settle
    if (reveal_flash > 0.001) {
        col.rgb += vec3(1.0, 0.86, 0.94) * reveal_flash * 0.10;
    }

    COLOR = vec4(clamp(col.rgb, 0.0, 1.0), col.a) * v_modulate;
}
