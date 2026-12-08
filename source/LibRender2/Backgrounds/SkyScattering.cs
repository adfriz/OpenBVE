using System;
using System.IO;
using System.Text;

namespace LibRender2.Backgrounds
{
	/// <summary>
	/// Pure CPU side of the realistic sky: single-scattering integration plus the
	/// serialized LUT format. Deliberately free of GL and host dependencies so the
	/// exact same code can run in the build-time LUT generator and as a runtime
	/// fallback when the baked LUT is missing.
	/// </summary>
	internal static class SkyScattering
	{
		internal const int Width = 128;
		internal const int Height = 64;
		internal const int Slices = 18;
		internal const int Channels = 3;
		internal const int HeaderSize = 20;
		internal const int LutVersion = 5;
		internal const double MinElevation = -18.0 * Math.PI / 180.0;
		internal const double MaxElevation = 90.0 * Math.PI / 180.0;

		private const double EarthRadius = 6360e3;
		// Hillaire 2020 / Bruneton 2017: the atmosphere extends 100 km above the ground.
		private const double AtmosphereRadius = 6460e3;
		private const double RayleighScale = 8e3;
		private const double MieScale = 1.2e3;
		// Hillaire demo (1/km): mie_scattering = 0.003996, mie_extinction = 0.004440.
		// Extinction includes 10% absorption; using one coefficient for both overstates
		// the aureole and removes the wavelength-independent Mie absorption loss.
		private const double MieScattering = 3.996e-6;
		private const double MieExtinction = 4.44e-6;
		// Reference irradiance is normalised to one and applied by the host. This value
		// calibrates the bake to the scene's fixed exposure.
		private const double SunIntensity = 12.0;
		private const int ScatterSteps = 16;
		private const double HalfPi = Math.PI / 2.0;

		// Multiple-scattering transfer table, following Hillaire 2020 sections 5.3 and 5.4.
		// 32x32 is the resolution the paper ships: Psi_ms varies slowly because orders above
		// the second are assumed isotropic, so it only needs height and sun zenith.
		private const int MsResolution = 32;
		private const int MsDirectionsPerAxis = 8;      // 8 x 8 = 64 stratified directions
		private const int MsSteps = 20;
		private const double MsGroundAlbedo = 0.3;
		private const double MsHeightScale = 10e3;
		private const double MsHeightSpan = 0.99;

		private static readonly double[] RayleighCoefficients = { 5.8e-6, 13.5e-6, 33.1e-6 };
		private static readonly double[] OzoneCoefficients = { 0.65e-6, 1.881e-6, 0.085e-6 };
		// Gauss-Laguerre nodes/weights (scaled by exp(x)) used by Blender's Nishita implementation.
		private static readonly double[] QuadNodes =
		{
			0.006811185292, 0.03614807107, 0.09004346519, 0.1706680068,
			0.2818362161, 0.4303406404, 0.6296271457, 0.9145252695
		};
		private static readonly double[] QuadWeights =
		{
			0.01750893642, 0.04135477391, 0.06678839063, 0.09507698807,
			0.1283416365, 0.1707430204, 0.2327233347, 0.3562490486
		};

		private struct Vec3
		{
			internal double X;
			internal double Y;
			internal double Z;

			internal Vec3(double x, double y, double z)
			{
				X = x;
				Y = y;
				Z = z;
			}

			public static Vec3 operator +(Vec3 a, Vec3 b)
			{
				return new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
			}

			public static Vec3 operator *(Vec3 a, double s)
			{
				return new Vec3(a.X * s, a.Y * s, a.Z * s);
			}

			internal static double Dot(Vec3 a, Vec3 b)
			{
				return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
			}

			internal double NormSquared()
			{
				return X * X + Y * Y + Z * Z;
			}

			internal double Norm()
			{
				return Math.Sqrt(NormSquared());
			}
		}

		/// <summary>
		/// Elevation of a baked slice index, matching the runtime slice blend. Slices are uniform
		/// in sin(elevation) rather than in degrees, so twilight gets several times more samples
		/// than the noon end of the range where the sky barely changes.
		/// </summary>
		internal static double SliceElevation(int index)
		{
			double minSin = Math.Sin(MinElevation);
			double maxSin = Math.Sin(MaxElevation);
			return Math.Asin(minSin + (maxSin - minSin) * index / (Slices - 1));
		}

		/// <summary>
		/// Transmittance from the ground toward the sun, per channel. This is what reddens and
		/// dims the sun disc as it approaches the horizon: at 1 degree the path is roughly 38
		/// air masses, which removes almost all of the green and blue. Cheap enough to evaluate
		/// per frame (eight quadrature taps) instead of adding a transmittance LUT.
		/// </summary>
		internal static void GetSunTransmittance(double sunElevation, out double r, out double g, out double b)
		{
			r = g = b = 0.0;
			if (sunElevation <= 0.0)
			{
				// The sun is behind the planet; the disc is faded out by the shader anyway.
				return;
			}
			Vec3 sunDir = new Vec3(Math.Cos(sunElevation), Math.Sin(sunElevation), 0.0);
			Vec3 origin = new Vec3(0.0, EarthRadius + 100.0, 0.0);
			OpticalDepthToSun(origin, sunDir, out double odR, out double odM, out double odO);
			r = Math.Exp(-(odR * RayleighCoefficients[0] + odM * MieExtinction + odO * OzoneCoefficients[0]));
			g = Math.Exp(-(odR * RayleighCoefficients[1] + odM * MieExtinction + odO * OzoneCoefficients[1]));
			b = Math.Exp(-(odR * RayleighCoefficients[2] + odM * MieExtinction + odO * OzoneCoefficients[2]));
		}

		/// <summary>Second-order in-scattered luminance (L) and energy transfer (f) for one ray.</summary>
		private struct MsSample
		{
			internal double LR;
			internal double LG;
			internal double LB;
			internal double FR;
			internal double FG;
			internal double FB;
		}

		/// <summary>
		/// Builds the multiple-scattering transfer profile for one sun elevation: Psi_ms sampled
		/// at MsResolution heights. Evaluated once per baked slice, never at runtime.
		/// </summary>
		private static double[] BuildPsiProfile(double sunElevation)
		{
			double[] profile = new double[MsResolution * Channels];
			for (int y = 0; y < MsResolution; y++)
			{
				double height = HeightFromProfile((y + 0.5) / MsResolution);
				ComputePsiMs(height, sunElevation, out double r, out double g, out double b);
				profile[y * Channels] = r;
				profile[y * Channels + 1] = g;
				profile[y * Channels + 2] = b;
			}
			return profile;
		}

		/// <summary>
		/// Non-linear height mapping: half the texels sit below 7 km, where the density and the
		/// scattering actually are. Hillaire maps this axis linearly over 100 km, which spends
		/// most of a 32x32 table on air that contributes nothing to a ground-level view.
		/// </summary>
		private static double HeightFromProfile(double v)
		{
			return -MsHeightScale * Math.Log(1.0 - v * MsHeightSpan);
		}

		private static double ProfileFromHeight(double height)
		{
			return (1.0 - Math.Exp(-Math.Max(0.0, height) / MsHeightScale)) / MsHeightSpan;
		}

		private static void SamplePsiProfile(double[] profile, double height, out double r, out double g, out double b)
		{
			double v = ProfileFromHeight(height) * MsResolution - 0.5;
			int last = MsResolution - 1;
			if (v <= 0.0)
			{
				r = profile[0];
				g = profile[1];
				b = profile[2];
				return;
			}
			if (v >= last)
			{
				r = profile[last * Channels];
				g = profile[last * Channels + 1];
				b = profile[last * Channels + 2];
				return;
			}
			int index = (int)v;
			double f = v - index;
			int a = index * Channels;
			int c = a + Channels;
			r = profile[a] + (profile[c] - profile[a]) * f;
			g = profile[a + 1] + (profile[c + 1] - profile[a + 1]) * f;
			b = profile[a + 2] + (profile[c + 2] - profile[a + 2]) * f;
		}

		/// <summary>
		/// Hillaire 2020 equations 5 to 10. The second scattering order is integrated explicitly
		/// over 64 stratified directions with an isotropic phase function; every order above it
		/// is assumed to redistribute the same energy, so the infinite sum collapses into the
		/// geometric series 1 / (1 - f_ms). The result is a transfer function in 1/sr that depends
		/// only on height and sun zenith, which is why it fits in a 32x32 table and why the whole
		/// thing costs 0.07 ms instead of the 250 ms an iterative solve needs.
		/// </summary>
		private static void ComputePsiMs(double height, double sunElevation, out double r, out double g, out double b)
		{
			Vec3 origin = new Vec3(0.0, EarthRadius + height, 0.0);
			Vec3 sunDir = new Vec3(Math.Cos(sunElevation), Math.Sin(sunElevation), 0.0);
			double sumR = 0.0, sumG = 0.0, sumB = 0.0;
			double sumFR = 0.0, sumFG = 0.0, sumFB = 0.0;
			int n = MsDirectionsPerAxis;
			for (int j = 0; j < n; j++)
			{
				// Uniform sphere picking: cos(phi) linear in the stratified coordinate.
				double phi = Math.Acos(1.0 - 2.0 * (j + 0.5) / n);
				double sinPhi = Math.Sin(phi);
				double cosPhi = Math.Cos(phi);
				for (int i = 0; i < n; i++)
				{
					double theta = 2.0 * Math.PI * (i + 0.5) / n;
					Vec3 dir = new Vec3(Math.Cos(theta) * sinPhi, Math.Sin(theta) * sinPhi, cosPhi);
					MsSample sample = IntegrateMsRay(origin, dir, sunDir);
					sumR += sample.LR;
					sumG += sample.LG;
					sumB += sample.LB;
					sumFR += sample.FR;
					sumFG += sample.FG;
					sumFB += sample.FB;
				}
			}
			double inv = 1.0 / (n * n);
			r = sumR * inv / SeriesDenominator(sumFR * inv);
			g = sumG * inv / SeriesDenominator(sumFG * inv);
			b = sumB * inv / SeriesDenominator(sumFB * inv);
		}

		/// <summary>The geometric series only converges while f &lt; 1; clamp so a dense atmosphere cannot flip the sign.</summary>
		private static double SeriesDenominator(double f)
		{
			return 1.0 - Math.Min(0.95, Math.Max(0.0, f));
		}

		/// <summary>
		/// One ray of the second-order integral, at unit sun illuminance. Returns the in-scattered
		/// luminance (L_2nd) and the energy transfer factor (f_ms) the geometric series needs.
		/// </summary>
		private static MsSample IntegrateMsRay(Vec3 origin, Vec3 dir, Vec3 sunDir)
		{
			MsSample result = new MsSample();
			double tMax = AtmosphereDistance(origin, dir);
			if (tMax <= 0.0)
			{
				return result;
			}
			double ground = GroundDistance(origin, dir);
			bool hitsGround = ground > 0.0 && ground < tMax;
			if (hitsGround)
			{
				tMax = ground;
			}

			double dt = tMax / MsSteps;
			double tr = 1.0, tg = 1.0, tb = 1.0;
			const double isotropic = 1.0 / (4.0 * Math.PI);

			for (int s = 0; s < MsSteps; s++)
			{
				// Sample at 0.3 of the segment, matching the reference integrator.
				Vec3 p = origin + dir * (tMax * (s + 0.3) / MsSteps);
				double h = Math.Max(0.0, p.Norm() - EarthRadius);
				double densR = Math.Exp(-h / RayleighScale);
				double densM = Math.Exp(-h / MieScale);
				double densO = Math.Max(0.0, 1.0 - Math.Abs(h - 25000.0) / 15000.0);

				double scatterR = densR * RayleighCoefficients[0] + densM * MieScattering;
				double scatterG = densR * RayleighCoefficients[1] + densM * MieScattering;
				double scatterB = densR * RayleighCoefficients[2] + densM * MieScattering;
				double extR = densR * RayleighCoefficients[0] + densM * MieExtinction + densO * OzoneCoefficients[0];
				double extG = densR * RayleighCoefficients[1] + densM * MieExtinction + densO * OzoneCoefficients[1];
				double extB = densR * RayleighCoefficients[2] + densM * MieExtinction + densO * OzoneCoefficients[2];

				double sunR = 0.0, sunG = 0.0, sunB = 0.0;
				if (!HitsEarth(p, sunDir))
				{
					OpticalDepthToSun(p, sunDir, out double odR, out double odM, out double odO);
					sunR = Math.Exp(-(odR * RayleighCoefficients[0] + odM * MieExtinction + odO * OzoneCoefficients[0]));
					sunG = Math.Exp(-(odR * RayleighCoefficients[1] + odM * MieExtinction + odO * OzoneCoefficients[1]));
					sunB = Math.Exp(-(odR * RayleighCoefficients[2] + odM * MieExtinction + odO * OzoneCoefficients[2]));
				}

				result.LR += tr * SegmentIntegral(sunR * scatterR * isotropic, extR, dt);
				result.LG += tg * SegmentIntegral(sunG * scatterG * isotropic, extG, dt);
				result.LB += tb * SegmentIntegral(sunB * scatterB * isotropic, extB, dt);
				result.FR += tr * SegmentIntegral(scatterR, extR, dt);
				result.FG += tg * SegmentIntegral(scatterG, extG, dt);
				result.FB += tb * SegmentIntegral(scatterB, extB, dt);

				tr *= Math.Exp(-extR * dt);
				tg *= Math.Exp(-extG * dt);
				tb *= Math.Exp(-extB * dt);
			}

			if (hitsGround)
			{
				// Sunlight reflected off the planet is a real part of the lower sky, and it is the
				// reason the band just above the horizon is not black in Hillaire's model.
				Vec3 p = origin + dir * tMax;
				double length = p.Norm();
				Vec3 up = new Vec3(p.X / length, p.Y / length, p.Z / length);
				double nDotL = Vec3.Dot(up, sunDir);
				if (nDotL > 0.0)
				{
					OpticalDepthToSun(p, sunDir, out double odR, out double odM, out double odO);
					double bounceR = Math.Exp(-(odR * RayleighCoefficients[0] + odM * MieExtinction + odO * OzoneCoefficients[0]));
					double bounceG = Math.Exp(-(odR * RayleighCoefficients[1] + odM * MieExtinction + odO * OzoneCoefficients[1]));
					double bounceB = Math.Exp(-(odR * RayleighCoefficients[2] + odM * MieExtinction + odO * OzoneCoefficients[2]));
					double k = nDotL * MsGroundAlbedo / Math.PI;
					result.LR += tr * bounceR * k;
					result.LG += tg * bounceG * k;
					result.LB += tb * bounceB * k;
				}
			}

			return result;
		}

		/// <summary>
		/// Analytic integral of sigma_s * T over one segment, from the Frostbite energy-conserving
		/// form. Exact for a constant medium, which removes the bias a plain Euler step carries.
		/// </summary>
		private static double SegmentIntegral(double sigmaS, double sigmaT, double dt)
		{
			if (sigmaT <= 1e-12)
			{
				return sigmaS * dt;
			}
			return sigmaS * (1.0 - Math.Exp(-sigmaT * dt)) / sigmaT;
		}

		private static double GroundDistance(Vec3 origin, Vec3 dir)
		{
			double b = 2.0 * Vec3.Dot(origin, dir);
			double c = origin.NormSquared() - EarthRadius * EarthRadius;
			double discriminant = b * b - 4.0 * c;
			if (discriminant <= 0.0)
			{
				return -1.0;
			}
			double t = (-b - Math.Sqrt(discriminant)) / 2.0;
			return t > 0.0 ? t : -1.0;
		}

		// Ambient sky colour per slice, cached so a moving sun only costs one
		// cheap sampling pass when it crosses into the next baked slice.
		private static readonly float[] AmbientR = new float[Slices];
		private static readonly float[] AmbientG = new float[Slices];
		private static readonly float[] AmbientB = new float[Slices];
		private static readonly bool[] AmbientReady = new bool[Slices];
		/// <summary>
		/// Returns a Godot/UE-style sky-light colour: the average radiance of the upper
		/// hemisphere of the LUT slice(s), scaled into the 0-255 ambient colour range.
		/// </summary>
		internal static void GetSkyAmbient(int slice0, int slice1, float blend, out byte r, out byte g, out byte b,
			float scale, float tint, float shoulderStrength)
		{
			EnsureAmbient(slice0);
			EnsureAmbient(slice1);
			float red = AmbientR[slice0] + (AmbientR[slice1] - AmbientR[slice0]) * blend;
			float green = AmbientG[slice0] + (AmbientG[slice1] - AmbientG[slice0]) * blend;
			float blue = AmbientB[slice0] + (AmbientB[slice1] - AmbientB[slice0]) * blend;
			// AmbientScale was calibrated against the old single-scattering bake. Real multiple
			// scattering raises the noon sky by about 67%, which would wash the scene out if it
			// were scaled linearly. Compress only the high-sun end; golden hour keeps its level.
			double elevation = SliceElevation(slice0) +
				(SliceElevation(slice1) - SliceElevation(slice0)) * blend;
			float shoulder = (float)(1.0 / (1.0 + Math.Max(0.0, Math.Sin(elevation) - 0.35) * shoulderStrength));
			red *= shoulder;
			green *= shoulder;
			blue *= shoulder;
			// Sky light is blue, but daylight ambient is a cool tint on shadowed surfaces, not a
			// cast over lit ones. Multiple scattering makes the sky considerably bluer than the
			// old bake, so keep only a fifth of the hue: enough for blue shadows, not a blue cast.
			float luminance = 0.2126f * red + 0.7152f * green + 0.0722f * blue;
			red = luminance + (red - luminance) * tint;
			green = luminance + (green - luminance) * tint;
			blue = luminance + (blue - luminance) * tint;
			r = ToByte(red * scale);
			g = ToByte(green * scale);
			b = ToByte(blue * scale);
		}

		private static byte ToByte(float radiance)
		{
			int value = (int)Math.Round(radiance);
			return (byte)Math.Max(0, Math.Min(255, value));
		}

		private static void EnsureAmbient(int slice)
		{
			if (AmbientReady[slice])
			{
				return;
			}
			AmbientReady[slice] = true;
			double sunElevation = SliceElevation(slice);
			Vec3 sunDir = new Vec3(Math.Cos(sunElevation), Math.Sin(sunElevation), 0.0);
			Vec3 origin = new Vec3(0.0, EarthRadius + 100.0, 0.0);
			double[] psi = BuildPsiProfile(sunElevation);
			double sumR = 0.0, sumG = 0.0, sumB = 0.0;
			int samples = 0;
			for (int y = Height / 2; y < Height; y += 4)
			{
				double s = (y + 0.5) / Height * 2.0 - 1.0;
				double elevation = s * s * HalfPi;
				double ce = Math.Cos(elevation);
				double se = Math.Sin(elevation);
				for (int x = 0; x < Width; x += 8)
				{
					double azimuth = ((x + 0.5) / Width) * 2.0 * Math.PI - Math.PI;
					Vec3 dir = new Vec3(ce * Math.Cos(azimuth), se, ce * Math.Sin(azimuth));
					double[] radiance = InScatter(dir, sunDir, origin, psi);
					sumR += Math.Max(0.0, Math.Min(1000.0, radiance[0]));
					sumG += Math.Max(0.0, Math.Min(1000.0, radiance[1]));
					sumB += Math.Max(0.0, Math.Min(1000.0, radiance[2]));
					samples++;
				}
			}
			AmbientR[slice] = (float)(sumR / samples);
			AmbientG[slice] = (float)(sumG / samples);
			AmbientB[slice] = (float)(sumB / samples);
		}

		/// <summary>Generates the whole LUT: slices * height * width * RGB floats.</summary>
		internal static float[] BuildAll()
		{
			int pixels = Width * Height;
			float[] data = new float[Slices * pixels * Channels];
			for (int slice = 0; slice < Slices; slice++)
			{
				float[] one = BuildSlice(SliceElevation(slice));
				int dst = slice * pixels * Channels;
				for (int p = 0; p < pixels; p++)
				{
					data[dst + p * 3] = one[p * 4];
					data[dst + p * 3 + 1] = one[p * 4 + 1];
					data[dst + p * 3 + 2] = one[p * 4 + 2];
				}
			}
			return data;
		}

		/// <summary>Writes a little-endian SKYL file: 20-byte header followed by raw RGB floats.</summary>
		internal static void Bake(string path)
		{
			float[] data = BuildAll();
			using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write))
			using (BinaryWriter writer = new BinaryWriter(stream, Encoding.ASCII))
			{
				writer.Write(Encoding.ASCII.GetBytes("SKYL"));
				writer.Write(LutVersion);
				writer.Write(Width);
				writer.Write(Height);
				writer.Write(Slices);
				for (int i = 0; i < data.Length; i++) writer.Write(data[i]);
			}
		}

		/// <summary>Validates a 20-byte SKYL header and returns the float count in the payload.</summary>
		internal static bool ValidateHeader(byte[] header, out int count)
		{
			count = 0;
			if (header == null || header.Length < HeaderSize) return false;
			if (Encoding.ASCII.GetString(header, 0, 4) != "SKYL") return false;
			int version = BitConverter.ToInt32(header, 4);
			int width = BitConverter.ToInt32(header, 8);
			int height = BitConverter.ToInt32(header, 12);
			int slices = BitConverter.ToInt32(header, 16);
			if (version != LutVersion || width != Width || height != Height || slices != Slices) return false;
			count = slices * height * width * Channels;
			return true;
		}

		/// <summary>Validates and unpacks a whole SKYL file. Returns null on any mismatch.</summary>
		internal static float[] Deserialize(byte[] file)
		{
			if (!ValidateHeader(file, out int count)) return null;
			if (file.Length != HeaderSize + count * 4) return null;
			float[] data = new float[count];
			for (int i = 0; i < count; i++) data[i] = BitConverter.ToSingle(file, HeaderSize + i * 4);
			return data;
		}

		internal static float[] BuildSlice(double sunElevation)
		{
			float[] data = new float[Width * Height * 4];
			Vec3 sunDir = new Vec3(Math.Cos(sunElevation), Math.Sin(sunElevation), 0.0);
			Vec3 origin = new Vec3(0.0, EarthRadius + 100.0, 0.0);
			double[] psi = BuildPsiProfile(sunElevation);

			for (int y = 0; y < Height; y++)
			{
				double s = (y + 0.5) / Height * 2.0 - 1.0;
				double elevation = Math.Sign(s) * s * s * HalfPi;
				double ce = Math.Cos(elevation);
				double se = Math.Sin(elevation);
				for (int x = 0; x < Width; x++)
				{
					// Relative azimuth is used rather than the angle to the sun: for a fixed view
					// elevation only a narrow band of sun angles is reachable, so a gamma axis
					// would clamp most texels onto the same few directions. A square mapping on
					// azimuth keeps every texel reachable while spending most of them near the sun,
					// where the Mie aureole changes fastest (under one degree per texel there).
					double t = (x + 0.5) / Width * 2.0 - 1.0;
					double azimuth = Math.Sign(t) * t * t * Math.PI;
					Vec3 dir = new Vec3(ce * Math.Cos(azimuth), se, ce * Math.Sin(azimuth));
					double[] radiance = InScatter(dir, sunDir, origin, psi);
					int index = (y * Width + x) * 4;
					for (int c = 0; c < Channels; c++)
					{
						data[index + c] = (float)Math.Max(0.0, Math.Min(1000.0, radiance[c]));
					}
					data[index + 3] = 1.0f;
				}
			}

			return data;
		}

		private static double[] InScatter(Vec3 dir, Vec3 sunDir, Vec3 origin, double[] psi)
		{
			double[] result = { 0.0, 0.0, 0.0 };
			double rayLength = AtmosphereDistance(origin, dir);
			// Downward view rays leave the atmosphere on the far side of the planet unless
			// they are clipped at the ground, which baked a bright, warm band below the
			// horizon. Terrain occludes it in normal routes, but open water or a missing
			// ground plane showed it, and it contaminated the sky ambient average.
			double groundLength = GroundDistance(origin, dir);
			if (groundLength > 0.0) rayLength = Math.Min(rayLength, groundLength);
			if (rayLength <= 0.0) return result;

			// Non-uniform samples on the view ray. Density falls off exponentially, so equal
			// distances waste most of the steps in the empty upper atmosphere. Placing the
			// i'th sample at ((i+0.5)/N)^p of the ray concentrates them near the observer,
			// where the scattering actually happens. Sky++ uses an exponent of 1+8*(1-h/H)
			// with 64 march steps; with our 16 baked steps that would put almost every sample
			// in the first few metres, so the extra term is capped at 3 (p <= 4 at ground).
			// This runs only while baking the LUT, never per frame.
			double originHeight = Math.Max(0.0, origin.Norm() - EarthRadius);
			double heightFraction = Math.Min(1.0, originHeight / (AtmosphereRadius - EarthRadius));
			double distribution = 1.0 + 3.0 * (1.0 - heightFraction);

			double mu = Vec3.Dot(dir, sunDir);
			double phaseR = 3.0 / (16.0 * Math.PI) * (1.0 + mu * mu);
			double mieG = 0.8; // Bruneton 2017 demo default; tighter than the old 0.76.
			double g2 = mieG * mieG;
			double phaseM = 3.0 * (1.0 - g2) / (8.0 * Math.PI * (2.0 + g2)) *
				(1.0 + mu * mu) / Math.Pow(1.0 + g2 - 2.0 * mieG * mu, 1.5);

			double odR = 0.0, odM = 0.0, odO = 0.0;
			double previousT = 0.0;
			Vec3 p = origin;

			for (int i = 0; i < ScatterSteps; i++)
			{
				// Midpoint of the warped interval, so every one of the 16 samples carries
				// a real step rather than collapsing onto the camera at i = 0.
				double t = Math.Pow((i + 0.5) / ScatterSteps, distribution) * rayLength;
				double stepLength = t - previousT;
				previousT = t;
				p = origin + dir * t;

				double height = Math.Max(0.0, p.Norm() - EarthRadius);
				double densR = Math.Exp(-height / RayleighScale);
				double densM = Math.Exp(-height / MieScale);
				double densO = Math.Max(0.0, 1.0 - Math.Abs(height - 25000.0) / 15000.0);

				odR += stepLength * densR;
				odM += stepLength * densM;
				odO += stepLength * densO;

				if (!HitsEarth(p, sunDir))
				{
					OpticalDepthToSun(p, sunDir, out double sunR, out double sunM, out double sunO);
					SamplePsiProfile(psi, height, out double psiR, out double psiG, out double psiB);
					for (int c = 0; c < Channels; c++)
					{
						double viewTau = odR * RayleighCoefficients[c] +
							odM * MieExtinction + odO * OzoneCoefficients[c];
						double sunTau = sunR * RayleighCoefficients[c] +
							sunM * MieExtinction + sunO * OzoneCoefficients[c];
						double viewAttenuation = Math.Exp(-viewTau);
						double sunAttenuation = Math.Exp(-sunTau);
						double sigma = densR * RayleighCoefficients[c] + densM * MieScattering;
						double psiChannel = c == 0 ? psiR : (c == 1 ? psiG : psiB);
						// Hillaire's source term: single scattering is multiplied by view and sun
						// transmittance, while the isotropic multi-scattering term gets view
						// transmittance only. Psi_ms already carries the averaged sunlight
						// reaching each scatterer, so applying sun transmittance here again
						// removes a large part of the twilight and low-sun sky.
						double single = densR * RayleighCoefficients[c] * phaseR +
							densM * MieScattering * phaseM;
						double scatter = stepLength *
							(viewAttenuation * sunAttenuation * single + viewAttenuation * sigma * psiChannel);
						result[c] += scatter * SunIntensity;
					}
				}

			}

			return result;
		}

		private static void OpticalDepthToSun(Vec3 origin, Vec3 sunDir,
			out double opticalR, out double opticalM, out double opticalO)
		{
			opticalR = opticalM = opticalO = 0.0;
			double length = AtmosphereDistance(origin, sunDir);
			if (length <= 0.0) return;
			for (int i = 0; i < QuadNodes.Length; i++)
			{
				Vec3 p = origin + sunDir * (QuadNodes[i] * length);
				double height = Math.Max(0.0, p.Norm() - EarthRadius);
				double w = QuadWeights[i] * length;
				opticalR += w * Math.Exp(-height / RayleighScale);
				opticalM += w * Math.Exp(-height / MieScale);
				opticalO += w * Math.Max(0.0, 1.0 - Math.Abs(height - 25000.0) / 15000.0);
			}
		}

		private static double AtmosphereDistance(Vec3 origin, Vec3 dir)
		{
			double b = 2.0 * Vec3.Dot(origin, dir);
			double c = origin.NormSquared() - AtmosphereRadius * AtmosphereRadius;
			double discriminant = b * b - 4.0 * c;
			if (discriminant <= 0.0) return 0.0;
			return (-b + Math.Sqrt(discriminant)) / 2.0;
		}

		private static bool HitsEarth(Vec3 origin, Vec3 dir)
		{
			double b = 2.0 * Vec3.Dot(origin, dir);
			double c = origin.NormSquared() - EarthRadius * EarthRadius;
			double discriminant = b * b - 4.0 * c;
			if (discriminant <= 0.0) return false;
			double t = (-b - Math.Sqrt(discriminant)) / 2.0;
			return t > 0.0;
		}
	}
}
