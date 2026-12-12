#version 150 core
uniform mat4 uCurrentProjectionMatrix;
uniform mat4 uCurrentModelViewMatrix;
uniform vec2 uPoint;
uniform vec2 uSize;
uniform vec2 uCoordinates;
uniform vec2 uTransformRotate;
uniform vec2 uTransformPivot;
uniform vec2 uTransformScale;
uniform vec2 uTransformMat0;
uniform vec2 uTransformMat1;
uniform vec2 uTransformOffset;
out vec2 textureCoord;
vec4 viewPos = vec4(0,0,0,0);

// Godot-style draw transform: the exact accumulated CanvasItem affine
// (ancestor transforms composed as matrices, pivot/rotation/scale included),
// in pixel space. The legacy pivot/rotate/scale uniforms are kept (unused by
// xform) for programs that still set them. Identity affine leaves every
// existing draw untouched.
vec2 xform(vec2 p)
{
	return mat2(uTransformMat0, uTransformMat1) * p + uTransformOffset;
}

void main()
{
	if(gl_VertexID == 0)
	{
		viewPos = uCurrentModelViewMatrix * vec4(xform(uPoint), 0.0, 1.0);
		textureCoord = vec2(0,0);
	}
	else if (gl_VertexID == 1)
	{
		viewPos = uCurrentModelViewMatrix * vec4(xform(uPoint + vec2(uSize.x, 0.0)), 0.0, 1.0);
		textureCoord = vec2(uCoordinates.x,0);
	}
	else if (gl_VertexID == 2)
	{
		viewPos = uCurrentModelViewMatrix * vec4(xform(uPoint + uSize), 0.0, 1.0);
		textureCoord = uCoordinates;
	}
	else if (gl_VertexID == 3)
	{
		viewPos = uCurrentModelViewMatrix * vec4(xform(uPoint), 0.0, 1.0);
		textureCoord = vec2(0,0);
	}
	else if (gl_VertexID == 4)
	{
		viewPos = uCurrentModelViewMatrix * vec4(xform(uPoint + vec2(0.0, uSize.y)), 0.0, 1.0);
		textureCoord = vec2(0, uCoordinates.y);
	}
	else if (gl_VertexID == 5)
	{
		viewPos = uCurrentModelViewMatrix * vec4(xform(uPoint + uSize), 0.0, 1.0);
		textureCoord = uCoordinates;
	}

	gl_Position = uCurrentProjectionMatrix * viewPos;
}
