using Unity.Netcode;

namespace PlanetIO
{
	public sealed class NetworkWorldReadyState : NetworkBehaviour
	{
		private readonly NetworkVariable<bool> _isReady = new(
			false,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Server);

		private readonly NetworkVariable<int> _worldDay = new(
			0,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Server);

		public bool IsReady => _isReady.Value;
		public int WorldDay => _worldDay.Value;

		public void MarkReady(int worldDay)
		{
			if (!IsServer)
			{
				return;
			}

			_worldDay.Value = worldDay;
			_isReady.Value = true;
		}
	}
}
