using System;
using UnityEngine;

namespace PlanetIO.Infrastructure.Networking
{
	internal sealed class SceneLoadProgress
	{
		private const float Loading = 0.04f;
		private const float Loaded = 0.94f;
		private const float TrackMax = 0.9f;

		private readonly Func<bool> _isStopped;
		private AsyncOperation _operation;

		public SceneLoadProgress(Func<bool> isStopped)
		{
			_isStopped = isStopped ?? throw new ArgumentNullException(nameof(isStopped));
		}

		public event Action<float> Changed;

		public float Value { get; private set; }

		public void Set(float progress)
		{
			Value = Mathf.Clamp01(progress);
			Changed?.Invoke(Value);
		}

		public void Begin(AsyncOperation operation)
		{
			_operation = operation;
			Set(Loading);
			_ = TrackAsync(operation);
		}

		public void MarkLoaded()
		{
			Set(Mathf.Max(Value, Loaded));
		}

		public void Complete()
		{
			Set(1f);
		}

		public AsyncOperation Detach()
		{
			AsyncOperation operation = _operation;
			_operation = null;

			return operation;
		}

		private async Awaitable TrackAsync(AsyncOperation operation)
		{
			if (operation == null)
			{
				return;
			}

			try
			{
				while (!operation.isDone && operation == _operation && !_isStopped())
				{
					float normalized = Mathf.Clamp01(operation.progress / TrackMax);
					Set(Mathf.Lerp(Loading, TrackMax, normalized));
					await Awaitable.NextFrameAsync();
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception exception)
			{
				RD.Foundation.UnityLogger.LogException(exception);
			}
		}
	}
}
