shader_type canvas_item;
render_mode blend_add;

// Vanilla NIroncladVfx-inspired procedural sweeping crescent slash shader for The Engineer's Great-Wrench.
// Sweeps cleanly from top-left overhead (-127 deg) through front (0 deg) to bottom-front (+70 deg)
// with a blazing champagne-cream leading tip and shimmering sakura-amethyst dissolving tail (ZERO blue!).
uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform vec4 tint_color : source_color = vec4(1.0, 0.96, 1.0, 1.0);

varying vec4 v_modulate;

void vertex() {
	v_modulate = COLOR;
}

void fragment() {
	vec4 tex = texture(TEXTURE, UV);
	if (tex.a <= 0.005 || progress <= 0.001 || progress >= 0.999) {
		COLOR = vec4(0.0);
	} else {
		vec2 p = UV - vec2(0.40, 0.52);
		float ang = atan(p.y, p.x);
		float arc_t = (ang + 2.22) / 3.44;

		float head = mix(-0.04, 1.32, progress);
		float tail = mix(-0.52, 1.12, pow(progress, 1.42));

		float head_mask = 1.0 - smoothstep(head - 0.14, head + 0.02, arc_t);
		float tail_mask = smoothstep(tail - 0.24, tail + 0.10, arc_t);

		// Subtle energy shimmer along the dissolving tail
		float shimmer = 0.84 + 0.16 * sin(arc_t * 36.0 + length(p) * 44.0 - progress * 15.0);
		float sweep_mask = clamp(head_mask * tail_mask * shimmer, 0.0, 1.0);

		// Hot champagne-gold leading flare right behind the moving wrench edge
		float tip_glow = exp(-pow((arc_t - head + 0.07) * 9.5, 2.0)) * (1.0 - progress * 0.45);
		vec3 col = tex.rgb * tint_color.rgb + vec3(1.0, 0.94, 0.78) * tip_glow * 0.65;

		float env = smoothstep(0.0, 0.07, progress) * (1.0 - smoothstep(0.74, 1.0, progress));
		float final_a = clamp(tex.a * sweep_mask * env, 0.0, 1.0);
		COLOR = vec4(col, final_a) * v_modulate;
	}
}
