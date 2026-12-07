using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PlanetIO
{
	public abstract partial class PlanetBody
	{
		private readonly NetworkVariable<double> _captureStarted = new(-1d);
		private PlanetBody _captor;
		private float _captureElapsed;
		private float _captureRecovery;

		public bool IsBeingCaptured => IsSpawned && _captureStarted.Value >= 0d;

		public float CaptureProgress => IsBeingCaptured
			? Mathf.Clamp01((float)(OrbitClock.Now - _captureStarted.Value) / CombatRules.CaptureSeconds)
			: 0f;

		protected virtual void ResolvePlanetContact(PlanetBody other)
		{
		}

		private void SweepPlanetContacts(float deltaTime)
		{
			if (_captureRecovery > 0f)
			{
				_captureRecovery -= deltaTime;

				return;
			}

			if (IsBeingCaptured)
			{
				if (!CanBeCapturedBy(_captor))
				{
					InterruptCaptureFrom(_captor);

					return;
				}

				_captureElapsed += deltaTime;
				if (_captureElapsed >= CombatRules.CaptureSeconds)
				{
					PlanetBody captor = _captor;
					InterruptCaptureFrom(captor);
					captor.ResolvePlanetContact(this);
				}

				return;
			}

			IReadOnlyList<PlanetBody> planets = Arena.All;
			for (int index = 0; index < planets.Count; index++)
			{
				PlanetBody candidate = planets[index];
				if (CanBeCapturedBy(candidate))
				{
					_captor = candidate;
					_captureStarted.Value = OrbitClock.Now;

					return;
				}
			}
		}

		private bool CanBeCapturedBy(PlanetBody candidate)
		{
			return candidate != null && candidate != this && candidate.IsSpawned && candidate.isActiveAndEnabled &&
				candidate.IsCombatActive && !IsHarmImmune && (this is Enemy || !candidate.IsHarmImmune) &&
				candidate.CanDevour(this) &&
				CombatRules.InContact(transform.position, BodyRadius, candidate.transform.position, candidate.BodyRadius);
		}

		private void InterruptCaptureFrom(PlanetBody captor)
		{
			if (!IsBeingCaptured || !ReferenceEquals(_captor, captor))
			{
				return;
			}

			ClearCapture();
			_captureRecovery = CombatRules.CaptureRecoverySeconds;
		}

		protected void ClearCapture()
		{
			_captor = null;
			_captureElapsed = 0f;
			_captureRecovery = 0f;
			if (IsServer && IsSpawned && _captureStarted.Value >= 0d)
			{
				_captureStarted.Value = -1d;
			}
		}
	}
}
