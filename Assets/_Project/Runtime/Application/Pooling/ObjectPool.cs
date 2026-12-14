using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using VContainer;
using VContainer.Unity;
using Random = UnityEngine.Random;

namespace PlanetIO
{
	public abstract class ObjectPool<T> : MonoBehaviour where T : MonoBehaviour
	{
		[SerializeField, Min(1)] private int _capacity = 30;

		private readonly List<T> _created = new();
		private IObjectResolver _objectResolver;
		private ActorPrefabCatalog _actors;
		private IObjectPool<T> _pool;

		public int Capacity => Mathf.Max(_capacity, MinimumCapacity);
		public IReadOnlyList<T> Created => _created;

		protected virtual int MinimumCapacity => 1;
		protected virtual int MaximumPoolSize => Capacity;

		protected abstract IReadOnlyList<T> SelectPrefabs(ActorPrefabCatalog actors);

		[Inject]
		public void Construct(IObjectResolver objectResolver, ActorPrefabCatalog actors)
		{
			_objectResolver = objectResolver
				?? throw new ArgumentNullException(nameof(objectResolver));
			_actors = actors
				?? throw new ArgumentNullException(nameof(actors));
		}

		public void Initialize()
		{
			_pool ??= new UnityEngine.Pool.ObjectPool<T>(
				CreatePooledObject,
				null,
				DeactivatePooledObject,
				DestroyPooledObject,
#if UNITY_EDITOR
				true,
#else
				false,
#endif
				Capacity,
				MaximumPoolSize);
		}

		public T GetInactive()
		{
			EnsureInitialized();

			return _pool.Get();
		}

		public void Release(T pooledObject)
		{
			EnsureInitialized();

			if (pooledObject == null)
			{
				return;
			}

			_pool.Release(pooledObject);
		}

		private void EnsureInitialized()
		{
			if (_pool == null)
			{
				throw new InvalidOperationException($"{GetType().Name} must be initialized before use.");
			}
		}

		protected virtual T CreatePooledObject()
		{
			IReadOnlyList<T> prefabs = _actors != null ? SelectPrefabs(_actors) : null;
			if (prefabs == null || prefabs.Count == 0)
			{
				throw new InvalidOperationException(
					$"{GetType().Name} requires at least one prefab in {nameof(ActorPrefabCatalog)}.");
			}

			int prefabIndex = Random.Range(0, prefabs.Count);
			T prefab = prefabs[prefabIndex];
			if (prefab == null)
			{
				throw new InvalidOperationException(
					$"{GetType().Name} contains a missing prefab reference.");
			}

			T pooledObject = _objectResolver.Instantiate(prefab, transform);
			pooledObject.gameObject.SetActive(false);
			_created.Add(pooledObject);

			return pooledObject;
		}

		protected virtual void DeactivatePooledObject(T pooledObject)
		{
			pooledObject.gameObject.SetActive(false);
		}

		protected virtual void DestroyPooledObject(T pooledObject)
		{
			_created.Remove(pooledObject);

			if (pooledObject != null)
			{
				Destroy(pooledObject.gameObject);
			}
		}

		private void OnDestroy()
		{
			_pool?.Clear();
			_created.Clear();
		}

#if UNITY_EDITOR
		protected virtual void OnValidate()
		{
			_capacity = Mathf.Max(MinimumCapacity, _capacity);
		}
#endif
	}
}
