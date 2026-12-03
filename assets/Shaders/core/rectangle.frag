#version 150 core
in vec2 textureCoord;
uniform vec2 uAlphaTest;
uniform bool uRectangleHasColour;
uniform vec4 uColor;
uniform vec2 uSize;
uniform float uRadius;
uniform vec4 uCorners;
uniform sampler2D uTexture;
// Sub-rect of the texture to sample. Defaults to the full texture (0,0)-(1,1).
uniform vec2 uTextureOffset;
uniform vec2 uTextureScale;

// Style extensions, all disabled by default so ordinary rectangle draws are unchanged.
uniform vec4 uGradientColor;
uniform vec2 uGradientDir;
uniform vec4 uBorderColor;
uniform vec2 uBorder;          // x = width in px, y = enabled
uniform vec4 uShadow;          // xy = offset px, z = softness px, w = intensity
uniform vec4 uShadowColor;
uniform float uShadowInset;    // px padding between the quad edge and the shadowed rect
uniform bool uShadowMode;      // draw the soft shadow silhouette instead of the fill
out vec4 fragColor;

// Signed distance to a rounded rectangle centred in the quad.
float roundedRectDist(vec2 localPos, vec2 halfSize, float radius)
{
	vec2 q = abs(localPos) - halfSize + vec2(radius);
	return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
}

void main(void)
{
	vec2 localPos = textureCoord * uSize;
	vec2 halfSize = uSize * 0.5;

	if(uShadowMode)
	{
		// The quad is expanded symmetrically around the translated rect; the inset
		// recovers the original rect's bounds inside it.
		vec2 shadowHalf = max(halfSize - vec2(uShadowInset), vec2(0.0));
		float shadowRadius = min(uRadius, min(shadowHalf.x, shadowHalf.y));
		float shadowDist = roundedRectDist(localPos - halfSize, shadowHalf, shadowRadius);
		float softness = max(uShadow.z, 1.0);
		float shadowAlpha = (1.0 - smoothstep(0.0, softness, shadowDist)) * uShadow.w * uColor.a;
		fragColor = vec4(uShadowColor.rgb, shadowAlpha);
		return;
	}

	vec4 textureColour = texture(uTexture, uTextureOffset + textureCoord * uTextureScale);
	vec4 finalColor = textureColour * uColor;

	if(length(uGradientDir) > 0.001)
	{
		float t = clamp(dot(textureCoord, uGradientDir), 0.0, 1.0);
		finalColor.rgb = mix(finalColor.rgb, uGradientColor.rgb, t);
	}

	float dist;
	if(uRadius > 0.5)
	{
		vec2 side = step(halfSize, localPos);
		float mask = mix(mix(uCorners.x, uCorners.y, side.x), mix(uCorners.w, uCorners.z, side.x), side.y);
		float r = min(uRadius * mask, min(uSize.x, uSize.y) * 0.5);
		vec2 q = abs(localPos - halfSize) - halfSize + vec2(r);
		dist = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
	}
	else
	{
		vec2 q = abs(localPos - halfSize) - halfSize;
		dist = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0);
	}

	if(uBorder.y > 0.5 && uBorder.x > 0.0 && dist > -uBorder.x)
	{
		finalColor = vec4(uBorderColor.rgb, uBorderColor.a * finalColor.a);
	}

	// Feather the outer edge of rounded fills.
	if(uRadius > 0.5)
	{
		if(dist > 1.0)
		{
			discard;
		}
		finalColor.a *= clamp(1.0 - dist, 0.0, 1.0);
	}

	/*
	 * NOTES:
	 * Unused alpha functions must not be added to the shader
	 * This has a nasty affect on framerates
	 *
	 * A switch case block is also ~30% slower than the else-if
	 *
	 * Numbers used are those from the GL.AlphaFunction enum to allow
	 * for direct casts
	 */
	if(uAlphaTest.x == 513) // Less
	{
		if(finalColor.a > uAlphaTest.y)
		{
			discard;
		}
	}
	else if(uAlphaTest.x == 514) // Equal
	{
		if(!(abs(finalColor.a - 1.0) < 0.00001))
		{
			discard;
		}
	}
	else if(uAlphaTest.x == 516) // Greater
	{
		if(finalColor.a <= uAlphaTest.y)
		{
			discard;
		}
	}

	fragColor = finalColor;
}
