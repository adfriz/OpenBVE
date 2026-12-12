#version 150 core
uniform mat4 uCurrentProjectionMatrix;
uniform mat4 uCurrentModelViewMatrix;
uniform vec2 uPoint;
uniform vec2 uSize;
uniform vec2 uCoordinates;
uniform vec2 uTransformRotate;
uniform vec2 uTransformPivot;
uniform vec2 uTransformScale;
out vec2 textureCoord;
vec4 viewPos = vec4(0,0,0,0);

// Godot-style draw transform: scale then rotate around the pivot, in pixel space.
// Identity defaults (cos=1, sin=0, scale=1) leave every existing draw untouched.
vec2 xform(vec2 p)
{
	vec2 d = (p - uTransformPivot) * uTransformScale;
	mat2 r = mat2(uTransformRotate.x, uTransformRotate.y, -uTransformRotate.y, uTransformRotate.x);
	return uTransformPivot + r * d;
}

void main()
{
	if(gl_VertexID == 0)
	{
		viewPos = uCurrentModelViewMatrix * vec4(vec3(xform(uPoint)), 1.0);
		textureCoord = vec2(0,0);
	}
	else if (gl_VertexID == 1)
	{
		viewPos = uCurrentModelViewMatrix * vec4(vec3(xform(uPoint + vec2(uSize.x, 0.0))), 1.0);
		textureCoord = vec2(uCoordinates.x,0);
	}
	else if (gl_VertexID == 2)
	{
		viewPos = uCurrentModelViewMatrix * vec4(vec3(xform(uPoint + uSize)), 1.0);
		textureCoord = uCoordinates;
	}
	else if (gl_VertexID == 3)
	{
		viewPos = uCurrentModelViewMatrix * vec4(vec3(xform(uPoint)), 1.0);
		textureCoord = vec2(0,0);
	}
	else if (gl_VertexID == 4)
	{
		viewPos = uCurrentModelViewMatrix * vec4(vec3(xform(uPoint + vec2(0.0, uSize.y))), 1.0);
		textureCoord = vec2(0, uCoordinates.y);
	}
	else if (gl_VertexID == 5)
	{
		viewPos = uCurrentModelViewMatrix * vec4(vec3(xform(uPoint + uSize)), 1.0);
		textureCoord = uCoordinates;
	}

	gl_Position = uCurrentProjectionMatrix * viewPos;
}
