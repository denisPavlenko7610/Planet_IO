using System;

namespace PlanetIO
{
	internal sealed class SaveVersionException : Exception
	{
		public SaveVersionException(string slot, int version, int supported)
			: base($"Save slot '{slot}' has version {version}; this build reads version {supported}.")
		{
		}
	}
}
