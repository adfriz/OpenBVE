using System;
using System.Collections.Generic;
using LibRender2.Shaders;
using OpenBveApi.Graphics;
using OpenBveApi.Math;

namespace LibRender2.Lightings
{
	/// <summary>Uploads the frame's dynamic lights to the shared light UBO.</summary>
	public sealed class SceneLightManager
	{
		/// <summary>256 mat4s fill the 16 KB UBO guaranteed by GL 4.1.</summary>
		public const int MaxLights = 256;

		private readonly BaseRenderer renderer;
		private readonly List<SceneLight> lights = new List<SceneLight>();
		private readonly float[] packed = new float[MaxLights * 16];
		private readonly SceneLight[] viewSpace = new SceneLight[MaxLights];

		/// <summary>The lights in view space after the most recent upload</summary>
		public SceneLight[] ViewSpaceLights
		{
			get { return viewSpace; }
		}

		/// <summary>Number of lights in the most recent upload</summary>
		public int ActiveCount { get; private set; }

		internal SceneLightManager(BaseRenderer renderer)
		{
			this.renderer = renderer;
		}

		/// <summary>The lights submitted for the current frame</summary>
		public IList<SceneLight> Lights
		{
			get { return lights; }
		}

		/// <summary>Removes all dynamic lights</summary>
		public void Clear()
		{
			lights.Clear();
		}

		/// <summary>Adds a dynamic light</summary>
		public void Add(SceneLight light)
		{
			if (light.Enabled)
			{
				lights.Add(light);
			}
		}

		/// <summary>Packs the nearest lights into the UBO, in view space.</summary>
		internal void Upload(Shader shader, PersistentUniformBuffer buffer, float exposure)
		{
			Vector3 camera = renderer.Camera.AbsolutePosition;
			SceneLight[] chosen = lights.ToArray();
			double[] distance = new double[chosen.Length];
			for (int i = 0; i < chosen.Length; i++)
			{
				double dx = chosen[i].Position.X - camera.X;
				double dy = chosen[i].Position.Y - camera.Y;
				double dz = chosen[i].Position.Z - camera.Z;
				distance[i] = dx * dx + dy * dy + dz * dz;
			}
			Array.Sort(distance, chosen);
			int count = Math.Min(chosen.Length, MaxLights);

			for (int i = 0; i < count; i++)
			{
				SceneLight light = chosen[i];
				Vector3 position = new Vector3(light.Position);
				position.X -= camera.X;
				position.Y -= camera.Y;
				position.Z -= camera.Z;
				position.Transform(renderer.CurrentViewMatrix);
				Vector3 direction = new Vector3(light.Direction);
				direction.Transform(renderer.CurrentViewMatrix);
				light.Position = position;
				light.Direction = direction;
				viewSpace[i] = light;
				float[] values = light.ToShaderFloats(exposure);
				Array.Copy(values, 0, packed, i * 16, 16);
			}
			if (count < MaxLights)
			{
				Array.Clear(packed, count * 16, (MaxLights - count) * 16);
			}
			buffer.Upload(packed);
			shader.SetSceneLightCount(count);
			ActiveCount = count;
		}
	}
}
