using System.IO;
using NUnit.Framework;
using PlanetIO.Bootstrap;
using UnityEditor;
using UnityEngine;

namespace PlanetIO.Tests
{
	public sealed class GameAssetCatalogTests
	{
		private const string CatalogPath = "Assets/_Project/Settings/Catalogs/GameAssets.asset";
		private const string RuntimeFolder = "Assets/_Project/Runtime";

		[Test]
		public void GameAssets_ReferencesEveryCatalog()
		{
			GameAssetCatalog catalog = AssetDatabase.LoadAssetAtPath<GameAssetCatalog>(CatalogPath);

			Assert.That(catalog != null, Is.True, CatalogPath);
			Assert.DoesNotThrow(catalog.Validate);
		}

		[Test]
		public void ActorPrefabCatalog_HoldsPlayerEnemyAndCometPrefabs()
		{
			ActorPrefabCatalog actors = AssetDatabase.LoadAssetAtPath<GameAssetCatalog>(CatalogPath).Actors;

			Assert.That(actors.Player != null, Is.True, "Player prefab");
			Assert.That(actors.Enemies.Count, Is.GreaterThan(0), "Enemy prefabs");
			Assert.That(actors.Comets.Count, Is.GreaterThan(0), "Comet prefabs");
			Assert.That(actors.Enemies, Has.None.Null);
			Assert.That(actors.Comets, Has.None.Null);
		}

		[Test]
		public void VfxAndFoodCatalogs_HaveNoEmptySlots()
		{
			GameAssetCatalog catalog = AssetDatabase.LoadAssetAtPath<GameAssetCatalog>(CatalogPath);

			Assert.That(catalog.Vfx.Eat != null, Is.True, "Eat effect");
			Assert.That(catalog.Vfx.Death != null, Is.True, "Death effect");
			Assert.That(catalog.Vfx.Impact != null, Is.True, "Impact effect");
			Assert.That(catalog.Food.Sprite != null, Is.True, "Food sprite");
			Assert.That(catalog.Food.Material != null, Is.True, "Food material");
		}

		[Test]
		public void Scenes_DoNotHoldDirectPrefabReferencesForCatalogAssets()
		{
			string game = File.ReadAllText("Assets/_Project/Scenes/Game.unity");

			StringAssert.DoesNotContain("_playerPrefab:", game);
			StringAssert.DoesNotContain("_prefabs:", game);
			StringAssert.DoesNotContain("_eatPrefab:", game);
		}

		[Test]
		public void RuntimeScripts_DoNotSerializePrefabFieldsOutsideCatalogs()
		{
			string[] files = Directory.GetFiles(RuntimeFolder, "*.cs", SearchOption.AllDirectories);
			System.Text.RegularExpressions.Regex pattern = new(
				@"\[SerializeField[^\]]*\][^;=]*\b(GameObject|NetworkObject|ParticleSystem|List<(Enemy|Comet|GameObject)>)\s+_\w*[Pp]refab");

			foreach (string file in files)
			{
				if (file.Contains("Catalog"))
				{
					continue;
				}

				Assert.That(pattern.IsMatch(File.ReadAllText(file)), Is.False, file);
			}
		}
	}
}
