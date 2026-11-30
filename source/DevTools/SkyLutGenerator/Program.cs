using System;
using LibRender2.Backgrounds;

namespace SkyLutGenerator
{
	internal static class Program
	{
		private static int Main(string[] args)
		{
			if (args.Length != 1)
			{
				Console.Error.WriteLine("Usage: SkyLutGenerator <output.bin>");
				return 2;
			}
			try
			{
				SkyScattering.Bake(args[0]);
				Console.WriteLine("Baked sky LUT: " + args[0]);
				return 0;
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine(ex);
				return 1;
			}
		}
	}
}
