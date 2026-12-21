using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using OpenBveApi.Interface;

namespace OpenBveApi.Hosts
{
	public abstract partial class HostInterface
	{
#if NET10_0_OR_GREATER
		private static bool pluginResolvingRegistered;

		/// <summary>
		/// Unifies the engine assemblies onto the copies already loaded by the .NET 10 host.
		/// Net48-built plugins reference the net48 OpenBveApi (same name/version, 1.5.5.0):
		/// without this, the default load context would happily load a second copy sitting
		/// next to the plugin and every shared type would be a different identity
		/// (<c>InvalidCastException</c> on the first plugin interface call). Returning the
		/// host's loaded assembly keeps one identity for the whole process.
		/// </summary>
		internal static void RegisterPluginAssemblyResolving()
		{
			if (pluginResolvingRegistered)
			{
				return;
			}
			pluginResolvingRegistered = true;
			System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (context, name) =>
			{
				switch (name.Name)
				{
					case "OpenBveApi":
					case "LibRender2":
					case "SoundManager":
					case "RouteManager2":
					case "TrainManager":
						foreach (Assembly loaded in System.Runtime.Loader.AssemblyLoadContext.Default.Assemblies)
						{
							if (loaded.GetName().Name == name.Name)
							{
								return loaded;
							}
						}
						return null;
					default:
						// Third-party dependencies of the net48 plugins (NAudio, AssimpParser,
						// Bve5_Parsing, ...) are copied next to the host exe, but are not in the
						// host's deps.json, so the default load context cannot find them on its own.
						string candidate = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll");
						if (File.Exists(candidate))
						{
							try
							{
								return context.LoadFromAssemblyPath(candidate);
							}
							catch
							{
								return null;
							}
						}
						return null;
				}
			};
		}
#endif

		/// <summary>Loads all non-runtime plugins.</summary>
		/// <returns>Whether loading all plugins was successful.</returns>
		public bool LoadPlugins(FileSystem.FileSystem fileSystem, BaseOptions CurrentOptions, out string errorMessage, object trainManagerReference = null, object rendererReference = null)
		{
#if NET10_0_OR_GREATER
			RegisterPluginAssemblyResolving();
#endif
			if (Plugins != null && Plugins.Length != 0)
			{
				// plugins already loaded
				errorMessage = string.Empty;
				return true;
			}
			string folder = fileSystem.GetDataFolder("Plugins");
			string[] files = {};
			try
			{
				files = Directory.GetFiles(folder);
			}
			catch
			{
				// ignored
			}

			List<ContentLoadingPlugin> list = new List<ContentLoadingPlugin>();
			StringBuilder builder = new StringBuilder();
			foreach (string file in files)
			{
				if (file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						ContentLoadingPlugin plugin = new ContentLoadingPlugin(file);
						Assembly assembly;
						Type[] types;
						try
						{
							assembly = Assembly.LoadFile(file);
							types = assembly.GetTypes();
						}
						catch (Exception ex)
						{
							if (ex is ReflectionTypeLoadException)
							{
								/*
								 * This is actually a .Net assembly, it just failed to load a reference
								 * Probably built against a newer API version.
								 */

								builder.Append("Plugin ").Append(System.IO.Path.GetFileName(file)).AppendLine(" failed to load. \n \n Please check that you are using the most recent version of OpenBVE.");

							}
							else
							{
								builder.Append("Plugin ").Append(System.IO.Path.GetFileName(file)).AppendLine(" is not a .Net assembly.");
							}

							continue;
						}
						bool iruntime = false;
						foreach (Type type in types)
						{
							if (type.FullName == null)
							{
								continue;
							}
							if (type.IsSubclassOf(typeof(Textures.TextureInterface)))
							{
								plugin.Texture = (Textures.TextureInterface) assembly.CreateInstance(type.FullName);
							}
							if (type.IsSubclassOf(typeof(Sounds.SoundInterface)))
							{
								plugin.Sound = (Sounds.SoundInterface) assembly.CreateInstance(type.FullName);
							}

							if (type.IsSubclassOf(typeof(Objects.ObjectInterface)))
							{
								plugin.Object = (Objects.ObjectInterface) assembly.CreateInstance(type.FullName);
							}

							if (type.IsSubclassOf(typeof(Routes.RouteInterface)))
							{
								plugin.Route = (Routes.RouteInterface) assembly.CreateInstance(type.FullName);
							}

							if (type.IsSubclassOf(typeof(Trains.TrainInterface)))
							{
								plugin.Train = (Trains.TrainInterface) assembly.CreateInstance(type.FullName);
							}

							if (typeof(Runtime.IRuntime).IsAssignableFrom(type))
							{
								iruntime = true;
							}
						}

						if (plugin.Texture != null | plugin.Sound != null | plugin.Object != null | plugin.Route != null | plugin.Train != null)
						{
							plugin.Load(this, fileSystem, CurrentOptions, trainManagerReference, rendererReference);
							list.Add(plugin);
						}
						else if (!iruntime)
						{
							builder.Append("Plugin ").Append(System.IO.Path.GetFileName(file)).AppendLine(" does not implement compatible interfaces.");
							builder.AppendLine();
						}
					}
					catch (Exception ex)
					{
						builder.Append("Could not load plugin ").Append(System.IO.Path.GetFileName(file)).AppendLine(":").AppendLine(ex.Message);
						builder.AppendLine();
					}
				}
			}
			Plugins = list.ToArray();
			if (Plugins.Length == 0)
			{
				errorMessage = "No available content loading plugins were found." + Environment.NewLine + " Please re-download OpenBVE.";
				return false;
			}
			errorMessage = builder.ToString().Trim(new char[] { });
			if (errorMessage.Length != 0)
			{
				AddMessage(MessageType.Error, false, errorMessage);
			}
			return true;
		}

		private bool currentlyUnloading;

		/// <summary>Unloads all non-runtime plugins.</summary>
		public bool UnloadPlugins(out string errorMessage)
		{
			while (currentlyUnloading)
			{
				// if the unload function has been called from another thread (preview vs. game start?) we don't want to have two at once
				Thread.Sleep(100);
			}
			currentlyUnloading = true;
			StringBuilder builder = new StringBuilder();
			if (Plugins != null)
			{
				foreach (ContentLoadingPlugin plugin in Plugins)
				{
					try
					{
						plugin.Unload();
					}
					catch (Exception ex)
					{
						builder.Append("Could not unload plugin ").Append(plugin.Title).AppendLine(":").AppendLine(ex.Message);
						builder.AppendLine();
					}
				}
				Plugins = null;
			}
			errorMessage = builder.ToString().Trim(new char[] { });
			currentlyUnloading = false;
			return errorMessage.Length == 0;
		}
	}
}
