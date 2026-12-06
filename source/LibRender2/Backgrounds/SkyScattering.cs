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
		internal const int Slices = 24;
		internal const int Channels = 3;
		internal const int HeaderSize = 20;
		internal const int LutVersion = 2;
		internal const double MinElevation = -18.0 * Math.PI / 180.0;
		internal const double MaxElevation = 90.0 * Math.PI / 180.0;

		private const double EarthRadius = 6360e3;
		private const double AtmosphereRadius = 6420e3;
		private const double RayleighScale = 8e3;
		private const double MieScale = 1.2e3;
		private const double MieCoefficient = 21e-6;
		private const double SunIntensity = 20.0;
		private const int ScatterSteps = 16;
		private const double HalfPi = Math.PI / 2.0;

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

		/// <summary>Elevation of a baked slice index, matching the runtime slice blend.</summary>
		internal static double SliceElevation(int index)
		{
			return MinElevation + (MaxElevation - MinElevation) * index / (Slices - 1);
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
			r = Math.Exp(-(odR * RayleighCoefficients[0] + odM * MieCoefficient + odO * OzoneCoefficients[0]));
			g = Math.Exp(-(odR * RayleighCoefficients[1] + odM * MieCoefficient + odO * OzoneCoefficients[1]));
			b = Math.Exp(-(odR * RayleighCoefficients[2] + odM * MieCoefficient + odO * OzoneCoefficients[2]));
		}

		/// <summary>
		/// Cheap stand-in for the multiple-scattering term Hillaire bakes into its own LUT.
		/// Light that bounced before reaching the ray is isotropic and roughly proportional to
		/// the energy already in the ray, so lifting each sample toward white by a fraction of
		/// its own luminance reproduces what multiple scattering does to the image: it fills the
		/// dark band just above the horizon and pulls the saturated sunset red toward pale
		/// orange. The fraction grows as the sun drops, because the single-scattering path
		/// through the atmosphere gets longer.
		/// </summary>
		private static double MultipleScatteringFill(double sunElevation)
		{
			double sinElevation = Math.Max(0.0, Math.Sin(sunElevation));
			return 0.08 + 0.22 * (1.0 - sinElevation);
		}

		private static void AddMultipleScattering(double[] radiance, double fill)
		{
			if (fill <= 0.0)
			{
				return;
			}
			double luminance = 0.2126 * radiance[0] + 0.7152 * radiance[1] + 0.0722 * radiance[2];
			double lift = luminance * fill;
			radiance[0] += lift;
			radiance[1] += lift;
			radiance[2] += lift;
		}

		// Ambient sky colour per slice, cached so a moving sun only costs one
		// cheap sampling pass when it crosses into the next baked slice.
		private static readonly float[] AmbientR = new float[Slices];
		private static readonly float[] AmbientG = new float[Slices];
		private static readonly float[] AmbientB = new float[Slices];
		private static readonly bool[] AmbientReady = new bool[Slices];
		private const float AmbientScale = 260.0f;

		/// <summary>
		/// Returns a Godot/UE-style sky-light colour: the average radiance of the upper
		/// hemisphere of the LUT slice(s), scaled into the 0-255 ambient colour range.
		/// </summary>
		internal static void GetSkyAmbient(int slice0, int slice1, float blend, out byte r, out byte g, out byte b)
		{
			EnsureAmbient(slice0);
			EnsureAmbient(slice1);
			float red = AmbientR[slice0] + (AmbientR[slice1] - AmbientR[slice0]) * blend;
			float green = AmbientG[slice0] + (AmbientG[slice1] - AmbientG[slice0]) * blend;
			float blue = AmbientB[slice0] + (AmbientB[slice1] - AmbientB[slice0]) * blend;
			// Sky light is blue, but daylight ambient is a cool tint on shadowed surfaces, not a
			// cast over lit ones. Pull a quarter of the way to luminance; the remaining hue is
			// what makes shadows read as blue without turning the whole scene cold.
			float luminance = 0.2126f * red + 0.7152f * green + 0.0722f * blue;
			red = luminance + (red - luminance) * 0.75f;
			green = luminance + (green - luminance) * 0.75f;
			blue = luminance + (blue - luminance) * 0.75f;
			r = ToByte(red);
			g = ToByte(green);
			b = ToByte(blue);
		}

		private static byte ToByte(float radiance)
		{
			int value = (int)Math.Round(radiance * AmbientScale);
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
			double msFill = MultipleScatteringFill(sunElevation);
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
					double[] radiance = InScatter(dir, sunDir, origin);
					AddMultipleScattering(radiance, msFill);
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
			double msFill = MultipleScatteringFill(sunElevation);

			for (int y = 0; y < Height; y++)
			{
				double s = (y + 0.5) / Height * 2.0 - 1.0;
				double elevation = Math.Sign(s) * s * s * HalfPi;
				double ce = Math.Cos(elevation);
				double se = Math.Sin(elevation);
				for (int x = 0; x < Width; x++)
				{
					double azimuth = ((x + 0.5) / Width) * 2.0 * Math.PI - Math.PI;
					Vec3 dir = new Vec3(ce * Math.Cos(azimuth), se, ce * Math.Sin(azimuth));
					double[] radiance = InScatter(dir, sunDir, origin);
					AddMultipleScattering(radiance, msFill);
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

		private static double[] InScatter(Vec3 dir, Vec3 sunDir, Vec3 origin)
		{
			double[] result = { 0.0, 0.0, 0.0 };
			double rayLength = AtmosphereDistance(origin, dir);
			if (rayLength <= 0.0) return result;

			double segmentLength = rayLength / ScatterSteps;
			Vec3 segment = dir * segmentLength;
			double mu = Vec3.Dot(dir, sunDir);
			double phaseR = 3.0 / (16.0 * Math.PI) * (1.0 + mu * mu);
			double g2 = 0.76 * 0.76;
			double phaseM = 3.0 * (1.0 - g2) / (8.0 * Math.PI * (2.0 + g2)) *
				(1.0 + mu * mu) / Math.Pow(1.0 + g2 - 2.0 * 0.76 * mu, 1.5);

			double odR = 0.0, odM = 0.0, odO = 0.0;
			Vec3 p = origin + segment * 0.5;

			for (int i = 0; i < ScatterSteps; i++)
			{
				double height = Math.Max(0.0, p.Norm() - EarthRadius);
				double densR = Math.Exp(-height / RayleighScale);
				double densM = Math.Exp(-height / MieScale);
				double densO = Math.Max(0.0, 1.0 - Math.Abs(height - 25000.0) / 15000.0);

				odR += segmentLength * densR;
				odM += segmentLength * densM;
				odO += segmentLength * densO;

				if (!HitsEarth(p, sunDir))
				{
					OpticalDepthToSun(p, sunDir, out double sunR, out double sunM, out double sunO);
					for (int c = 0; c < Channels; c++)
					{
						double tau = (odR + sunR) * RayleighCoefficients[c] +
							(odM + sunM) * MieCoefficient + (odO + sunO) * OzoneCoefficients[c];
						double attenuation = Math.Exp(-tau);
						double scatter = segmentLength *
							(densR * RayleighCoefficients[c] * phaseR + densM * MieCoefficient * phaseM);
						result[c] += attenuation * scatter * SunIntensity;
					}
				}

				p += segment;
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
