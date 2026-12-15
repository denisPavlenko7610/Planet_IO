using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace PlanetIO.Tests
{
	public sealed partial class GameFlowTests
	{
		[UnityTest, Timeout(45000)]
		public IEnumerator FoodTable_CreatesTwoThousandRecordsWithoutFoodNetworkObjectsOrColliders()
		{
			yield return StartMoonGame();
			Assert.That(AllFood().Count(food => !food.IsDropped && !food.IsCometTrail), Is.EqualTo(2000));
			Assert.That(NetworkManager.Singleton.SpawnManager.SpawnedObjects.Count, Is.LessThan(100));
			Assert.That(Object.FindObjectsByType<Collider2D>(FindObjectsInactive.Exclude)
				.Count(collider => collider.gameObject.layer == LayerMask.NameToLayer(GameLayers.Food)), Is.Zero);
			Player player = FindLocalPlayer();
			FoodRecord visible = AllFood().First(food => !food.IsDropped);
			visible.Position = (Vector2)player.transform.position + Vector2.up * 2f;
			yield return null;
			yield return null;
			SpriteRenderer[] views = Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Exclude)
				.Where(renderer => renderer.name == "FoodView").ToArray();
			Assert.That(views.Length, Is.GreaterThan(0));
			Assert.That(views.Length, Is.LessThan(2000), "Only the camera region should create active food views.");
			foreach (SpriteRenderer view in views)
			{
				Assert.That(view.GetComponent<NetworkObject>(), Is.Null);
				Assert.That(view.GetComponent<Collider2D>(), Is.Null);
			}

			CaptureFoodRendering();
		}

		[UnityTest, Timeout(45000)]
		public IEnumerator FoodTable_DropsPersistAndContinuingRemovesOnlyItsOwnLoot()
		{
			yield return StartMoonGame();
			FoodSpawner spawner = Object.FindFirstObjectByType<FoodSpawner>();
			{
				Vector2 point = new(168f, 108f);
				FoodRecord drop = spawner.SpawnBoostDrop(point, 0.05f, PendingPile.NoDropper);
				ulong dropId = drop.Id;
				ulong[] existing = AllFood().Select(food => food.Id).ToArray();
				ILootDrop reversible = spawner.SpawnLoot(point, 0.7f);
				ulong[] lootIds = AllFood().Where(food => food.IsDropped && !existing.Contains(food.Id))
					.Select(food => food.Id).ToArray();

				spawner.World.Advance(120f);
				typeof(FoodSpawner).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(spawner, null);
				Assert.That(spawner.World.Find(dropId), Is.SameAs(drop));
				Assert.That(lootIds.All(id => spawner.World.Find(id) != null), Is.True);

				reversible.Discard();
				Assert.That(spawner.World.Find(dropId), Is.SameAs(drop));
				Assert.That(lootIds, Is.Not.Empty);
				Assert.That(lootIds.All(id => spawner.World.Find(id) == null), Is.True);
			}
		}

		[UnityTest, Timeout(45000)]
		public IEnumerator FoodTable_DeferredBoostDropsKeepEachDropperAndTheTotalNutrition()
		{
			yield return StartMoonGame();
			FoodSpawner spawner = Object.FindFirstObjectByType<FoodSpawner>();
			FieldInfo dropCount = typeof(FoodSpawner).GetField("_boostDropCount", BindingFlags.Instance | BindingFlags.NonPublic);
			Vector2 point = new(150f, 95f);
			int realCount = (int)dropCount.GetValue(spawner);
			dropCount.SetValue(spawner, int.MaxValue);

			Assert.That(spawner.SpawnBoostDrop(point, 0.04f, 7UL), Is.Null);
			Assert.That(spawner.SpawnBoostDrop(point, 0.06f, 7UL), Is.Null);
			Assert.That(spawner.SpawnBoostDrop(point, 0.05f, 9UL), Is.Null);

			dropCount.SetValue(spawner, realCount);
			typeof(FoodSpawner).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(spawner, null);

			FoodRecord[] published = AllFood().Where(food => food.IsDropped && food.Position == point).ToArray();
			FoodRecord first = published.Single(food => food.DropperId == 7UL);
			FoodRecord second = published.Single(food => food.DropperId == 9UL);
			Assert.That(published.Length, Is.EqualTo(2));
			Assert.That(first.Nutrition, Is.EqualTo(0.1f).Within(1e-5f));
			Assert.That(second.Nutrition, Is.EqualTo(0.05f).Within(1e-5f));
			Assert.That(first.IsMagnetImmuneFor(7UL), Is.True);
			Assert.That(first.IsMagnetImmuneFor(9UL), Is.False);
			Assert.That(second.IsMagnetImmuneFor(9UL), Is.True);
		}

		[UnityTest, Timeout(45000)]
		public IEnumerator FoodTable_OverflowKeepsNutritionAndContinueOnlySubtractsItsContribution()
		{
			yield return StartMoonGame();
			FoodSpawner spawner = Object.FindFirstObjectByType<FoodSpawner>();
			Vector2 point = new(168f, 108f);
			for (int index = 0; index < 70; index++)
			{
				spawner.SpawnLoot(new Vector2(-165f, -100f), 2f);
			}

			int count = spawner.World.ActiveCount;
			Assert.That(count, Is.LessThan(FoodWorld.MaximumRecords));
			ILootDrop reversible = spawner.SpawnLoot(point, 0.5f);
			spawner.SpawnLoot(point, 1f);
			Assert.That(spawner.World.ActiveCount, Is.EqualTo(count));

			foreach (FoodRecord food in AllFood().Where(food => food.IsDropped).Take(3))
			{
				spawner.Respawn(food);
			}

			typeof(FoodSpawner).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(spawner, null);
			FoodRecord shared = AllFood().Single(food => food.IsDropped && food.Position == point);
			Assert.That(shared.Nutrition, Is.EqualTo(1.5f * FoodSpawner.LootMassFraction).Within(1e-5f));
			reversible.Discard();
			Assert.That(shared.Active, Is.True);
			Assert.That(shared.Nutrition, Is.EqualTo(FoodSpawner.LootMassFraction).Within(1e-5f));
		}

		private static void CaptureFoodRendering()
		{
			Camera camera = Camera.main;
			Assert.That(camera, Is.Not.Null);
			RenderTexture target = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
			Texture2D pixels = new Texture2D(960, 540, TextureFormat.RGB24, false);
			RenderTexture previous = RenderTexture.active;
			try
			{
				UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,
					new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target });
				RenderTexture.active = target;
				pixels.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
				pixels.Apply();
				System.IO.Directory.CreateDirectory("Logs");
				System.IO.File.WriteAllBytes("Logs/FoodData.Game.png", pixels.EncodeToPNG());
			}
			finally
			{
				RenderTexture.active = previous;
				Object.Destroy(pixels);
				target.Release();
				Object.Destroy(target);
			}
		}

		[UnityTest, Timeout(45000)]
		public IEnumerator FoodTable_MagnetMovesFoodButRespectsDropperImmunityAndPickup()
		{
			yield return StartMoonGame();
			Player player = PrepareMoonPlayer();
			FoodSpawner spawner = Object.FindFirstObjectByType<FoodSpawner>();
			FoodRecord food = AllFood().First(item => !item.IsDropped);
			food.Capacity = 0.1f;
			food.Position = (Vector2)player.transform.position + Vector2.right * (player.BodyRadius + 0.15f);
			{
				FoodRecord immune = spawner.SpawnBoostDrop(food.Position, 0.05f, player.NetworkObjectId);
				immune.SetDropper(player.NetworkObjectId, 5f);
				Vector2 before = food.Position, protectedBefore = immune.Position;
				typeof(Player).GetMethod("AttractFood", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(player, null);
				Assert.That(Vector2.Distance(food.Position, player.transform.position), Is.LessThan(Vector2.Distance(before, player.transform.position)));
				Assert.That(immune.Position, Is.EqualTo(protectedBefore));
				food.Position = player.transform.position;
				float mass = player.Capacity;
				ulong oldHandle = food.Id;
				RunFoodSweep(player);
				Assert.That(player.Capacity, Is.GreaterThan(mass));
				Assert.That(spawner.World.Find(oldHandle), Is.Null);
				Assert.That(AllFood().Count(item => !item.IsDropped && !item.IsCometTrail), Is.EqualTo(2000));
			}
		}
	}
}
