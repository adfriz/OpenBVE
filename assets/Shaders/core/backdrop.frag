#version 150 core
in vec2 vUv;
uniform sampler2D uSource;
uniform vec2 uDirection;
uniform bool uFlipV;
out vec4 fragColor;

// Two-pass 5-tap Gaussian; weights are normalised to sum to one.
void main()
{
	vec2 uv = vUv;
	if (uFlipV)
	{
		uv.y = 1.0 - uv.y;
	}
	vec4 color = texture(uSource, uv) * 0.227027;
	color += texture(uSource, uv + uDirection * 1.384615) * 0.316216;
	color += texture(uSource, uv - uDirection * 1.384615) * 0.316216;
	color += texture(uSource, uv + uDirection * 3.230769) * 0.070270;
	color += texture(uSource, uv - uDirection * 3.230769) * 0.070270;
	// The blurred scene is drawn as an opaque backdrop; scene alpha is not meaningful here
	// and a zero alpha would make the whole frosted layer invisible.
	fragColor = vec4(color.rgb, 1.0);
}
