using System;
using LibRender2.Shaders;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2.Lightings
{
	/// <summary>GPU froxel light assignment for GL 4.3+; 4.1 keeps the CPU grid.</summary>
	public sealed class FroxelCompute : IDisposable
	{
		private readonly ComputeShader shader;
		private readonly PersistentUniformBuffer grid;
		private readonly PersistentUniformBuffer indices;
		private bool disposed;

		internal FroxelCompute(GlCapabilities capabilities)
		{
			shader = null;
			grid = null;
			indices = null;
			if (capabilities == null || !capabilities.SupportsComputeShaders || !capabilities.SupportsShaderStorageBuffers)
			{
				return;
			}
			try
			{
				shader = new ComputeShader("froxel_light_assignment");
				grid = new PersistentUniformBuffer(capabilities,
					(FroxelLightGrid.FroxelCount + 1) * sizeof(uint), BufferTargetARB.ShaderStorageBuffer, false);
				indices = new PersistentUniformBuffer(capabilities,
					FroxelLightGrid.MaxLightIndices * sizeof(uint), BufferTargetARB.ShaderStorageBuffer, false);
			}
			catch
			{
				shader?.Dispose();
				grid?.Dispose();
				indices?.Dispose();
				shader = null;
				grid = null;
				indices = null;
			}
		}

		/// <summary>Whether the compute path is usable on this context</summary>
		public bool Enabled
		{
			get { return shader != null && grid != null && indices != null; }
		}

		/// <summary>Runs the assignment kernel for the current frame</summary>
		public void Dispatch(int lightCount, float firstSlice, float lastSlice, float tanX, float tanY)
		{
			if (!Enabled)
			{
				return;
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			uint zero = 0;
			grid.BindRaw();
			gl.BufferSubData(BufferTargetARB.ShaderStorageBuffer,
				(IntPtr)(FroxelLightGrid.FroxelCount * sizeof(uint)), (UIntPtr)sizeof(uint), ref zero);
			grid.Bind(4);
			indices.Bind(5);

			shader.Activate();
			shader.SetInt("uLightCount", lightCount);
			shader.SetVector2("uDepthRange", firstSlice, lastSlice);
			shader.SetVector2("uTanFov", tanX, tanY);
			shader.Dispatch((FroxelLightGrid.FroxelCount + 63) / 64, 1, 1);
			ComputeShader.Deactivate();
			gl.MemoryBarrier(MemoryBarrierMask.ShaderStorageBarrierBit);
		}

		public void Dispose()
		{
			if (!disposed)
			{
				shader?.Dispose();
				grid?.Dispose();
				indices?.Dispose();
				disposed = true;
				GC.SuppressFinalize(this);
			}
		}
	}
}
