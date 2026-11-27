// Shared AO helpers. Included after the consumer's #version line.

const float PI = 3.14159265359;
const float PHI = 1.61803398875; // golden ratio for step jitter

// Hilbert-curve index + R2 quasirandom pair (Intel XeGTAO shape, MIT):
// better-distributed (less harsh) pixel noise than white-noise hashing.
uint HilbertIndex(uint posX, uint posY)
{
	uint index = 0u;
	for (uint curLevel = 32u; curLevel > 0u; curLevel /= 2u)
	{
		uint regionX = ((posX & curLevel) != 0u) ? 1u : 0u;
		uint regionY = ((posY & curLevel) != 0u) ? 1u : 0u;
		index += curLevel * curLevel * ((3u * regionX) ^ regionY);
		if (regionY == 0u)
		{
			if (regionX == 1u)
			{
				posX = 63u - posX;
				posY = 63u - posY;
			}
			uint temp = posX;
			posX = posY;
			posY = temp;
		}
	}
	return index;
}

vec2 R2Noise(uint hilbertIndex)
{
	return fract(vec2(0.5) + float(hilbertIndex) * vec2(0.7548776662, 0.5698402910));
}

// Polynomial acos/sqrt approximations from XeGTAO (MIT), toggled by uFastMath.
float FastSqrt(float x)
{
	return uintBitsToFloat(0x1fbd1df5u + (floatBitsToUint(max(x, 0.0)) >> 1u));
}

float FastACos(float x)
{
	float a = abs(x);
	float res = -0.156583 * a + 1.57079632679;
	res *= sqrt(max(1.0 - a, 0.0));
	return x >= 0.0 ? res : PI - res;
}

float AcosFast(float x, bool fast)
{
	return fast ? FastACos(x) : acos(x);
}

// Rotation taking `from` to `to` (Moller & Hughes). Used for XeGTAO Algorithm 2
// bent normals, where the slice-space result must be rotated onto the view ray.
mat3 RotFromToMatrix(vec3 from, vec3 to)
{
	float e = dot(from, to);
	float f = abs(e);
	if (f > 1.0 - 0.0003)
	{
		return mat3(1.0);
	}
	vec3 v = cross(from, to);
	float h = 1.0 / (1.0 + e);
	float hvx = h * v.x;
	float hvz = h * v.z;
	float hvxy = hvx * v.y;
	float hvxz = hvx * v.z;
	float hvyz = hvz * v.y;
	// GLSL constructors are column-major; XeGTAO's HLSL rows become our columns.
	return mat3(
		e + hvx * v.x, hvxy + v.z, hvxz - v.y,
		hvxy - v.z, e + h * v.y * v.y, hvyz + v.x,
		hvxz + v.y, hvyz - v.x, e + hvz * v.z);
}

// Depth edges from linear view-Z taps: 1 = smooth, 0 = hard edge.
// Packed 2 bits per direction (LRTB) into R8 for the denoise pass.
vec4 ComputeEdges(float centerZ, float leftZ, float rightZ, float topZ, float bottomZ)
{
	vec4 e = vec4(leftZ, rightZ, topZ, bottomZ) - centerZ;
	float slopeLR = (e.y - e.x) * 0.5;
	float slopeTB = (e.w - e.z) * 0.5;
	vec4 eAdj = e + vec4(slopeLR, -slopeLR, slopeTB, -slopeTB);
	e = min(abs(e), abs(eAdj));
	return clamp(vec4(1.25 - e / max(centerZ * 0.011, 1e-6)), 0.0, 1.0);
}

float PackEdges(vec4 e)
{
	vec4 q = floor(clamp(e, 0.0, 1.0) * 2.9 + 0.5);
	return dot(q, vec4(64.0, 16.0, 4.0, 1.0) / 255.0);
}

vec4 UnpackEdges(float packedVal)
{
	uint p = uint(packedVal * 255.5);
	vec4 e;
	e.x = float((p >> 6u) & 0x03u) / 3.0;
	e.y = float((p >> 4u) & 0x03u) / 3.0;
	e.z = float((p >> 2u) & 0x03u) / 3.0;
	e.w = float(p & 0x03u) / 3.0;
	return clamp(e, 0.0, 1.0);
}

vec3 ViewPosFromLinear(vec2 uv, float viewZ, mat4 invProj)
{
	// Reconstruct the view-space position from a positive -z distance.
	// Ray direction = unprojected far-plane point (origin at 0), scaled so -z == viewZ.
	vec4 clip = vec4(uv * 2.0 - 1.0, 1.0, 1.0);
	vec4 d4 = invProj * clip;
	vec3 dir = d4.xyz / max(abs(d4.w), 1e-6);
	float dz = max(-dir.z, 1e-6);
	float t = viewZ / dz;
	return dir * t;
}

vec3 DecodeNormal(vec3 enc)
{
	// ao_depth encodes view-space normals 0..1; degenerate texels face the viewer.
	vec3 n = enc * 2.0 - vec3(1.0);
	float len = length(n);
	if (len < 1e-4)
	{
		return vec3(0.0, 0.0, 1.0);
	}
	return n / len;
}

float ComputeRadiusPix(float radiusM, mat4 proj, vec2 res, float viewZ)
{
	// World radius -> pixel radius: r_px = R * (proj11*H/2) / viewZ, clamped.
	float proj11 = abs(proj[1][1]) > 1e-6 ? abs(proj[1][1]) : 1.0;
	float projScale = proj11 * 0.5 * max(res.y, 1.0);
	float radiusPix = radiusM * projScale / max(viewZ, 1e-3);
	radiusPix = min(radiusPix, min(res.x, res.y) * 0.5);
	return max(radiusPix, 1.0);
}

float LinearizeDepth01(float d, float near, float far)
{
	// Precise SAO paper S2.1 formula for OpenGL perspective projection:
	// NDC z = 2*d-1, viewZ = (near*far) / (far - d*(far-near)) (positive).
	// d=0 -> near, d=1 -> far.
	float denom = far - d * (far - near);
	denom = max(denom, 1e-6);
	return (near * far) / denom;
}

bool IsSkyDepth01(float d)
{
	// Raw depth buffer value at the far plane: downstream AO treats it as AO=1.
	return d >= 0.99999;
}

bool IsSkyLinear(float viewZ, float far)
{
	// Linearized view-Z at the far plane: never occluded, never an occluder.
	return viewZ >= far * 0.999;
}
