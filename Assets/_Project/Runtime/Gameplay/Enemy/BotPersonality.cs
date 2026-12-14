namespace PlanetIO
{
	public enum BotPersonality : byte
	{
		Cautious,
		Balanced,
		Hunter
	}

	public readonly struct BotTuning
	{
		private readonly float _easyHuntRatio;
		private readonly float _mediumHuntRatio;
		private readonly float _hardHuntRatio;

		public BotTuning(
			float awareness,
			float threatRatio,
			float speed,
			float easyHuntRatio,
			float mediumHuntRatio,
			float hardHuntRatio)
		{
			Awareness = awareness;
			ThreatRatio = threatRatio;
			Speed = speed;
			_easyHuntRatio = easyHuntRatio;
			_mediumHuntRatio = mediumHuntRatio;
			_hardHuntRatio = hardHuntRatio;
		}

		public float Awareness { get; }
		public float ThreatRatio { get; }
		public float Speed { get; }

		public float HuntRatio(BotDifficulty difficulty) => difficulty switch
		{
			BotDifficulty.Easy => _easyHuntRatio,
			BotDifficulty.Hard => _hardHuntRatio,
			_ => _mediumHuntRatio
		};

		public static BotPersonality PersonalityFor(ulong seed) => (BotPersonality)((seed * 2654435761UL >> 16) % 3);

		public static BotTuning For(BotPersonality personality) => personality switch
		{
			BotPersonality.Cautious => new BotTuning(0.8f, 1f, 0.95f, 1.67f, 1.51f, 1.41f),
			BotPersonality.Hunter => new BotTuning(1.35f, 1.2f, 1.08f, 1.3f, 1.2f, 1.2f),
			_ => new BotTuning(1f, 1.05f, 1f, 1.24f, 1.2f, 1.2f)
		};
	}
}
